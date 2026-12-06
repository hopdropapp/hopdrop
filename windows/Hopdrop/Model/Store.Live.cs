using System.Text.Json;
using Hopdrop.Core;
using Hopdrop.UI;

namespace Hopdrop.Model;

/// <summary>Mirrors the Rust core into the window.</summary>
public sealed partial class Store
{
    /// <summary>Seats for live devices: the near ring first, then the far one.</summary>
    private static readonly (Ring Ring, double Angle)[] LiveSlots =
        CrowdLayout.NearSlots.Select(a => (Ring.Near, a)).Concat(CrowdLayout.FarSlots.Select(a => (Ring.Far, a))).ToArray();

    /// <summary>Copies peers, transfers and requests from the core.</summary>
    public void Sync()
    {
        if (Demo) return;

        // Devices: everyone found on the network in a stable order, then paired
        // devices that aren't here, on the far ring: the core finds those through
        // the DHT when something goes to them.
        var next = new Dictionary<string, Device>();
        for (int i = 0; i < Model.Peers.Count; i++)
        {
            var peer = Model.Peers[i];
            var slot = LiveSlots[i % LiveSlots.Length];
            next[peer.Id] = new Device
            {
                Id = peer.Id, Name = peer.Name, Icon = IconOf(peer.Kind), Ring = slot.Ring, Angle = slot.Angle,
                Kind = peer.LocalSend ? L.F("LocalSend · %@", LabelOf(peer.Kind)) : LabelOf(peer.Kind),
                Reach = Reach.Lan, Paired = peer.Paired, LocalSend = peer.LocalSend,
            };
        }
        var away = Model.PairedDevices.Where(p => !next.ContainsKey(p.Id)).ToList();
        for (int i = 0; i < away.Count; i++)
        {
            var peer = away[i];
            next[peer.Id] = new Device
            {
                Id = peer.Id, Name = peer.Name, Icon = IconOf(peer.Kind), Ring = Ring.Far,
                Angle = CrowdLayout.FarSlots[(i + 3) % CrowdLayout.FarSlots.Length],
                Kind = L.F("Far away · %@", LabelOf(peer.Kind)), Reach = Reach.Direct, Paired = true,
            };
        }
        // Keep devices that are mid-transfer on the ring after they vanish.
        foreach (var f in Flights.Where(f => !f.Done && !next.ContainsKey(f.DeviceId)))
            if (Devices.TryGetValue(f.DeviceId, out var d)) next[d.Id] = d with { Reach = Reach.Offline };
        Devices = next;
        RingIds = Model.Peers.Select(p => p.Id).Concat(away.Select(p => p.Id))
            .Concat(next.Keys.Where(id => Model.Peers.All(p => p.Id != id) && away.All(p => p.Id != id)).Order()).ToList();
        Crowded = RingIds.Count > 10;

        // Flights.
        var updated = new List<Flight>();
        foreach (var t in Enumerable.Reverse(Model.Transfers))
        {
            // Cleared from the dock: done and recorded, so nothing more to do with it.
            if (_cleared.Contains(t.Id)) continue;
            var f = Flights.FirstOrDefault(x => x.Id == t.Id) ?? new Flight
            {
                Id = t.Id, DeviceId = t.PeerId, Outgoing = t.Direction == Direction.Outgoing, Title = t.Title,
                Meta = t.Total > 0 ? Format.Bytes((long)t.Total) : "", Progress = 0, Reach = Reach.Lan,
            };
            // Once landed it stays full: a note has no bytes, so the core keeps reporting 0.
            f.Progress = f.Done && f.Failure is null ? 100 : t.Fraction * 100;
            f.Rate = t.Rate;
            f.Reach = t.Route switch { Route.Relay => Reach.Relay, Route.Direct => Reach.Direct, _ => Reach.Lan };
            f.Asking = t.Direction == Direction.Outgoing && !t.Started && t.Outcome is null ? 1 : 0;
            if (t.Total > 0) f.Meta = f.Batch?.Meta ?? Format.Bytes((long)t.Total);
            if (t.Outcome is { } outcome && !f.Done)
            {
                f.Done = true;
                switch (outcome.Kind)
                {
                    case "completed":
                        f.Progress = 100;
                        if (!f.Outgoing)
                            f.Batch = (f.Batch ?? new Batch { Id = f.Id, Name = f.Title }) with { Paths = outcome.Saved ?? [] };
                        Record(f);
                        Sound.Play(f.Outgoing ? Cue.Land : Cue.Received);
                        Say(f.Outgoing ? L.F("%@ landed on %@", f.Title, NameOf(f.DeviceId)) : L.F("%@ arrived from %@", f.Title, NameOf(f.DeviceId)));
                        break;
                    case "declined":
                        f.Failure = "Declined";
                        Unmark(f);
                        Sound.Play(Cue.Fail);
                        Say(L.F("%@ declined %@", NameOf(f.DeviceId), f.Title));
                        break;
                    case "cancelled":
                        f.Failure = "Cancelled";
                        break;
                    default:
                        f.Failure = outcome.Message ?? "Failed";
                        Unmark(f);
                        Sound.Play(Cue.Fail);
                        Say(L.F("%@ failed: %@", f.Title, outcome.Message));
                        break;
                }
            }
            updated.Add(f);
        }
        // Cancelled ones leave; the core keeps the rest.
        Flights = updated.Where(f => f.Failure != "Cancelled").TakeLast(8).ToList();

        // Your own devices don't need to ask, if you said so.
        foreach (var mine in Model.Offers.Where(o => o.From.Paired && Settings.AutoAcceptPaired).ToList())
            AutoAccept(mine);

        // Requests.
        if (Model.Offers.FirstOrDefault() is { } offer)
        {
            if (Knock?.Id != offer.TransferId)
            {
                var items = offer.Files.Take(5).Select(f => new Knock.Item(f.Path, Format.Bytes((long)f.Size))).ToList();
                // Notes show what they say, so you know what you're accepting.
                foreach (var t in offer.Texts.Take(3))
                    items.Add(new Knock.Item("“" + (t.Length > 60 ? t[..60].ReplaceLineEndings(" ") + L.T("…") : t.ReplaceLineEndings(" ")) + "”", L.T("text")));
                var count = offer.Files.Count + offer.Texts.Count;
                var what = offer.Files.Count == 0
                    ? (offer.Texts.Count == 1 ? L.T("a note") : L.F("%lld notes", offer.Texts.Count))
                    : L.F("%lld items · %@", count, Format.Bytes((long)offer.TotalBytes));
                Knock = new Knock
                {
                    Id = offer.TransferId, DeviceName = offer.From.Name, Icon = IconOf(offer.From.Kind), Items = items,
                    Summary = what,
                    // Only worth checking with someone not paired yet.
                    SafetyNumber = offer.From.Paired ? null : offer.SafetyNumber, Texts = offer.Texts,
                };
                KeepVisitor = true;
                Lane = Lane.Incoming;
                Sound.Play(Cue.Knock);
                IncomingArrived?.Invoke(Knock);
            }
        }
        else if (Knock is not null)
        {
            Knock = null;
        }

        SyncPairing();

        // The invite card opened before the core was up: ask for the code now.
        if (Model.Running && LiveInvite is null && !InviteBusy && ShownLane is Lane.Invite or Lane.Me
            && (DateTime.Now - _inviteFailedAt).TotalSeconds > 30) RefreshInvite();

        // Texts that arrived.
        foreach (var text in Model.ReceivedTexts.Where(t => History.All(h => h.Id != t.Id.ToString())).ToList())
        {
            History = new[]
            {
                new HistoryEntry
                {
                    Id = text.Id.ToString(), IsText = true, Title = $"“{(text.Text.Length > 24 ? text.Text[..24] + "…" : text.Text)}”",
                    Text = text.Text, DeviceName = text.From, Detail = L.T("text"), How = L.T("LAN"), Date = DateTime.Now,
                },
            }.Concat(History).ToList();
            Say(L.F("Text from %@. Click it in History to copy.", text.From));
        }
    }

    /// <summary>Takes something from one of your own devices without asking, into the default folder.</summary>
    private void AutoAccept(Core.IncomingOffer offer)
    {
        var folder = Settings.DefaultFolder;
        Directory.CreateDirectory(folder.Path);
        Model.Answer(offer, true, folder.Path);
        if (offer.Files.Count > 0)
            NoteFolder(offer.TransferId, offer, folder, offer.Files.Count == 1 ? offer.Files[0].Path : L.F("%lld files", offer.Files.Count));
        Sound.Play(Cue.Accept);
        Say(L.F("Receiving from %@ into %@", offer.From.Name, folder.Label));
    }

    /// <summary>Records where an incoming transfer is saved, on its flight (adding the flight if the sync hasn't).</summary>
    private void NoteFolder(string id, Core.IncomingOffer offer, SavedFolder folder, string title)
    {
        var f = Flights.FirstOrDefault(x => x.Id == id);
        if (f is null)
        {
            f = new Flight { Id = id, DeviceId = offer.From.Id, Outgoing = false, Title = title, Meta = Format.Bytes((long)offer.TotalBytes), Reach = Reach.Lan };
            Flights.Add(f);
        }
        f.Folder = folder.Label;
    }

    /// <summary>It didn't get there: the batch no longer counts it as sent, so it can be tried again.</summary>
    private void Unmark(Flight f)
    {
        if (!f.Outgoing || f.Batch is not { } b) return;
        Batch Drop(Batch x) => x.Id == b.Id && x.SentTo.Contains(f.DeviceId) ? x with { SentTo = x.SentTo.Where(d => d != f.DeviceId).ToList() } : x;
        if (Pocket is not null) Pocket = Drop(Pocket);
        Shelf = Shelf.Select(Drop).ToList();
    }

    /// <summary>Raised when someone new knocks, for a notification while the window is hidden.</summary>
    public event Action<Knock>? IncomingArrived;

    /// <summary>Starts a real transfer. Returns its id.</summary>
    private string? LiveSend(Batch b, Device d)
    {
        var peer = Model.Peers.FirstOrDefault(p => p.Id == d.Id) ?? Model.PairedDevices.FirstOrDefault(p => p.Id == d.Id);
        if (peer is null)
        {
            Say(L.F("%@ isn’t reachable right now", d.Name));
            return null;
        }
        var id = b.IsText
            ? Model.Send([], [b.Text ?? ""], peer, b.Name)
            : Model.Send(b.Paths, [], peer, b.Name);
        if (id is null)
        {
            Say(b.Paths.Count == 0 && !b.IsText ? L.F("%@ has no files on this PC to send", b.Name) : L.F("Couldn’t start sending to %@", d.Name));
            return null;
        }
        // Model.Send tells the store at once, so Sync may already have made this flight from
        // the core's transfer, without the batch: give it the batch rather than add a second
        // one. Without it the card couldn't be dragged on and History lost what was sent.
        if (Flights.FirstOrDefault(x => x.Id == id) is { } made)
        {
            made.Batch = b;
            made.Meta = b.Meta;
        }
        else
        {
            Flights.Add(new Flight { Id = id, DeviceId = d.Id, Outgoing = true, Title = b.Name, Meta = b.Meta, Batch = b, Progress = 0, Reach = d.Reach, Asking = 1 });
        }
        return id;
    }

    private void LiveAnswer(Knock k, bool accept, SavedFolder? folder)
    {
        var offer = Model.Offers.FirstOrDefault(o => o.TransferId == k.Id);
        if (offer is null) return;
        if (accept && folder is not null) Directory.CreateDirectory(folder.Path);
        Model.Answer(offer, accept, folder?.Path);
        if (accept && folder is not null)
        {
            var files = k.Items.Where(i => i.Detail != L.T("text")).ToList();
            if (files.Count > 0)
            {
                // Answering already synced the core's new transfer into Flights.
                NoteFolder(k.Id, offer, folder, files.Count == 1 ? files[0].Name : L.F("%lld files", offer.Files.Count));
                OpenDetail(k.Id);
            }
        }
    }

    /// <summary>Saves the network settings and hands them to the core, restarting it if it must.</summary>
    public void ApplyNetwork()
    {
        Settings.Save();
        if (Demo) return;
        var next = Settings.Core;
        Log.Write($"settings → core: visibility {next.Visibility}, local only {next.LocalOnly}, LocalSend {next.LocalSend}");
        _ = Model.UpdateAsync(next).ContinueWith(t =>
        {
            if (t.Exception is { } e) Log.Write($"applying settings failed: {e.InnerException ?? e}");
        }, TaskScheduler.Default);
    }

    // ---- invites, codes and pairing ----

    /// <summary>Devices this PC is paired with, nearby or not, for Settings.</summary>
    public List<Device> PairedList => Demo
        ? RingIds.Select(id => Devices.GetValueOrDefault(id)).Where(d => d is { Paired: true }).Cast<Device>().ToList()
        : Model.PairedDevices.Select(p => Devices.GetValueOrDefault(p.Id) ?? new Device
        {
            Id = p.Id, Name = p.Name, Icon = IconOf(p.Kind), Ring = Ring.Far, Kind = LabelOf(p.Kind), Reach = Reach.Direct, Paired = true,
        }).ToList();

    public string? SafetyNumberFor(string deviceId) => Demo ? "482 913" : Model.SafetyNumber(deviceId);

    private void ForgetDevice(string id)
    {
        if (Demo)
        {
            if (Devices.TryGetValue(id, out var d)) Devices[id] = d with { Paired = false };
        }
        else Model.Forget(id);
    }

    private DateTime _inviteFailedAt = DateTime.MinValue;

    /// <summary>Makes an invite unless the open one still has a while to go.</summary>
    public async void RefreshInvite()
    {
        if (Demo || InviteBusy || !Model.Running) return;
        if (LiveInvite is not null && (InviteExpiry - DateTime.Now).TotalSeconds > 30) return;
        InviteBusy = true;
        Touch();
        try
        {
            var invite = await Model.CreateInviteAsync();
            LiveInvite = invite;
            InviteExpiry = DateTimeOffset.FromUnixTimeMilliseconds((long)invite.ExpiresAtMs).LocalDateTime;
        }
        catch (CoreException e) { _inviteFailedAt = DateTime.Now; Log.Write($"invite: {e.Message}"); Say(e.Sentence); }
        InviteBusy = false;
        Touch();
    }

    /// <summary>
    /// Before using a code: if it is a device paired already there's nothing to
    /// do (names keep up on their own), so say that instead of pairing again.
    /// </summary>
    private async void CheckThenConnect(string code, bool reply)
    {
        if (CheckingCode || Redeeming) return;
        CheckingCode = true;
        AlreadyPaired = null;
        Touch();
        try
        {
            var known = await Model.PairedDeviceForCodeAsync(code.Trim());
            CheckingCode = false;
            if (code != RxInput) { Touch(); return; }
            if (known is not null) AlreadyPaired = known.Name;
            else if (reply) ReplyLive();
            else RedeemLive(code);
        }
        catch (CoreException e)
        {
            CheckingCode = false;
            Sound.Play(Cue.Fail);
            Say(e.Sentence);
        }
        Touch();
    }

    /// <summary>The "paired already" note is read: clear the code.</summary>
    public void DismissAlreadyPaired()
    {
        AlreadyPaired = null;
        RxInput = "";
    }

    /// <summary>Uses someone's words or link: finds them, then waits for their yes.</summary>
    private async void RedeemLive(string code)
    {
        if (Redeeming) return;
        Redeeming = true;
        RedeemSafetyNumber = Model.CodeSafetyNumber(code.Trim());
        Touch();
        // Words need a DHT lookup before the other device is known: ask until it is.
        var poll = _ui.CreateTimer();
        poll.Interval = TimeSpan.FromMilliseconds(400);
        poll.Tick += (_, _) =>
        {
            if (!Redeeming) { poll.Stop(); return; }
            var n = Model.CodeSafetyNumber(code.Trim());
            if (n != RedeemSafetyNumber) { RedeemSafetyNumber = n; Touch(); }
        };
        poll.Start();
        try
        {
            var peer = await Model.RedeemAsync(code.Trim());
            RxInput = "";
            LiveReply = null;
            Sound.Play(Cue.Paired);
            Say(L.F("Paired with %@. Files can now go both ways.", peer.Name));
        }
        catch (CoreException e) { Sound.Play(Cue.Fail); Say(e.Sentence); }
        poll.Stop();
        Redeeming = false;
        RedeemSafetyNumber = null;
        Touch();
    }

    /// <summary>Makes our reply to an hd1 code, then keeps trying to get through while they paste it.</summary>
    private void ReplyLive()
    {
        var code = RxInput.Trim();
        try
        {
            LiveReply = Model.ReplyCode(code);
            RxReply = true;
            RedeemLive(code);
        }
        catch (CoreException e) { Say(e.Sentence); }
    }

    private void AcceptReplyLive()
    {
        try
        {
            Model.AcceptReply(ReplyInput.Trim());
            ReplyInput = "";
            Say(L.T("Reaching out to them…"));
        }
        catch (CoreException e) { Say(e.Sentence); }
    }

    private void AnswerPairingLive(bool accept)
    {
        if (Model.PairRequests.FirstOrDefault() is not { } request) return;
        Model.Answer(request, accept);
        // The invite is used up either way.
        LiveInvite = null;
        if (accept)
        {
            Lane = Lane.Log;
            if (Pocket is not null) _sendAfterPairing = request.Peer.Id;
            Sound.Play(Cue.Paired);
            Say(L.F("%@ joined your orbit", request.Peer.Name));
        }
        else Say(L.T("Not paired. The code is now void."));
    }

    /// <summary>
    /// Puts new pairing requests in front of the person, and sends the pocket to
    /// a device that just paired if they asked for that.
    /// </summary>
    private void SyncPairing()
    {
        if (Model.PairRequests.FirstOrDefault() is { } r && _seenPairRequests.Add(r.RequestId)) Open(Lane.Invite);
        if (_sendAfterPairing is { } id && Devices.ContainsKey(id))
        {
            _sendAfterPairing = null;
            Send(id);
        }
    }

    // ---- history on disk ----

    private static string HistoryPath => Path.Combine(Platform.DataFolder, "history.json");

    private void LoadHistory()
    {
        try
        {
            _history = File.Exists(HistoryPath) ? JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(HistoryPath)) ?? [] : [];
        }
        catch { _history = []; }
    }

    private void SaveHistory()
    {
        try
        {
            Directory.CreateDirectory(Platform.DataFolder);
            File.WriteAllText(HistoryPath, JsonSerializer.Serialize(_history.Take(500).ToList()));
        }
        catch (Exception e) { Hopdrop.Model.Log.Write($"history: {e.Message}"); }
    }

    public static DeviceIcon IconOf(DeviceKind k) => k switch
    {
        DeviceKind.Mac => DeviceIcon.Laptop,
        DeviceKind.Iphone or DeviceKind.AndroidPhone => DeviceIcon.Phone,
        DeviceKind.Ipad or DeviceKind.AndroidTablet => DeviceIcon.Tablet,
        DeviceKind.WindowsPc or DeviceKind.Linux => DeviceIcon.Desktop,
        _ => DeviceIcon.Laptop,
    };

    public static string LabelOf(DeviceKind k) => k switch
    {
        DeviceKind.Mac => "Mac",
        DeviceKind.Iphone => "iPhone",
        DeviceKind.Ipad => "iPad",
        DeviceKind.AndroidPhone => "Android",
        DeviceKind.AndroidTablet => L.T("Android tablet"),
        DeviceKind.WindowsPc => "Windows",
        DeviceKind.Linux => "Linux",
        _ => L.T("Device"),
    };
}
