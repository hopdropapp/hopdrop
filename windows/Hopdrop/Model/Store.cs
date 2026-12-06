using Hopdrop.Theming;
using Hopdrop.UI;
using Microsoft.UI.Dispatching;

namespace Hopdrop.Model;

/// <summary>
/// Everything the window and the tray show, and every action on them.
///
/// In demo mode the store plays the design's scenario: fixed devices and
/// simulated transfers. Otherwise it mirrors the Rust core through <see cref="AppModel"/>.
/// Lives on the UI thread. Views redraw on <see cref="Changed"/>.
/// </summary>
public sealed partial class Store
{
    public AppSettings Settings { get; }
    public AppModel Model { get; }
    public bool Demo { get; private set; }

    // Orbit
    public Dictionary<string, Device> Devices { get; private set; } = [];
    /// <summary>Devices on the ring, in order.</summary>
    public List<string> RingIds { get; private set; } = [];
    public bool Crowded { get; set; }
    public List<string> Pins { get; } = [];
    public string CrowdQuery { get; set; } = "";
    /// <summary>null, "off", or "owner:&lt;name&gt;".</summary>
    public string? CrowdFilter { get; set; }

    // Lane
    public Lane Lane { get; set; } = Lane.Log;
    public string? DetailId { get; set; }
    public int MeTab { get; set; }
    public int InvTab { get; set; }
    private string _rxInput = "";
    public string RxInput
    {
        get => _rxInput;
        set
        {
            if (value != _rxInput)
            {
                RxReply = false;
                AlreadyPaired = null;
            }
            _rxInput = value;
        }
    }
    public bool RxReply { get; set; }
    public string ReplyInput { get; set; } = "";
    public string? Copied { get; private set; }
    public DateTime InviteExpiry { get; set; } = DateTime.Now.AddSeconds(582);

    // Pocket and shelf
    public Batch? Pocket { get; set; }
    public List<Batch> Shelf { get; set; } = [];
    public bool TextOpen { get; set; }
    public string TextDraft { get; set; } = "";
    public bool ShelfOpen { get; set; }
    /// <summary>Bumped to wiggle the pocket.</summary>
    public int Nudge { get; private set; }
    private int _batchCounter = 1;

    // History
    private List<HistoryEntry> _history = [];
    public List<HistoryEntry> History { get => _history; set { _history = value; if (!Demo) SaveHistory(); } }
    public int HistoryTab { get; set; }
    public string? HistoryMenu { get; set; }

    // Flights
    public List<Flight> Flights { get; set; } = [];

    // Visitors
    public Knock? Knock { get; set; }
    public bool KeepVisitor { get; set; } = true;
    public SavedFolder? InFolder { get; set; }
    public enum SamState { None, Asking, Paired }
    public SamState Sam { get; set; } = SamState.None;
    public bool LinaPaired { get; set; }

    // Live codes
    public Core.Invite? LiveInvite { get; set; }
    public bool InviteBusy { get; set; }
    public bool Redeeming { get; set; }
    /// <summary>Finding out whether the code is a device paired already, before using it.</summary>
    public bool CheckingCode { get; set; }
    /// <summary>The paired device the code turned out to be: nothing to do, so the app says so.</summary>
    public string? AlreadyPaired { get; set; }
    /// <summary>While redeeming: the digits the other screen shows, once they are known.</summary>
    public string? RedeemSafetyNumber { get; set; }
    public string? LiveReply { get; set; }
    private readonly HashSet<string> _seenPairRequests = [];
    private string? _sendAfterPairing;

    // Chrome
    public string? Toast { get; private set; }
    public int ToastSerial { get; private set; }
    public Confirmation? Confirm { get; set; }
    public bool VisOpen { get; set; }
    public bool MoreOpen { get; set; }
    public bool Flipped { get; set; }
    public int SettingsTab { get; set; }
    /// <summary>"in", "set" or "lang": which folder or language menu is open.</summary>
    public string? FolderMenu { get; set; }
    private string _query = "";
    public string Query { get => _query; set { if (value != _query) CmdIndex = 0; _query = value; } }
    public bool CmdOpen { get; set; }
    public int CmdIndex { get; set; }
    /// <summary>"pocket", "k:&lt;batch id&gt;" or a flight id while something is dragged.</summary>
    public string? Dragging { get; set; }

    /// <summary>Whether Windows is in dark mode right now.</summary>
    public bool SystemDark { get; set; }
    /// <summary>Whether Windows transparency effects are on.</summary>
    public bool SystemTransparency { get; set; } = true;

    /// <summary>Raised on the UI thread, at most once per frame, after anything changes.</summary>
    public event Action? Changed;
    /// <summary>Raised when the look changes, with where the switch was asked from.</summary>
    public event Action<Theme>? LookChanging;

    private readonly DispatcherQueue _ui;
    private bool _queued;
    private DispatcherQueueTimer? _toastTimer, _copyTimer, _tickTimer;

    public Store(AppSettings settings, AppModel model, DispatcherQueue ui)
    {
        Settings = settings;
        Model = model;
        _ui = ui;
        Demo = settings.Demo;
        model.Changed += () => { Sync(); Touch(); };
        if (Demo) SeedDemo(); else LoadHistory();
        _sweep = _ui.CreateTimer();
        _sweep.Interval = TimeSpan.FromSeconds(5);
        _sweep.IsRepeating = true;
        _sweep.Tick += (_, _) => SweepLanded();
        _sweep.Start();
    }

    // ---- finished transfers in the dock ----

    /// <summary>How long a landed transfer stays in the dock. Failed ones stay until cleared.</summary>
    private static readonly TimeSpan LandedStays = TimeSpan.FromMinutes(1);
    private readonly DispatcherQueueTimer _sweep;
    /// <summary>Finished transfers taken out of the dock; History still has them.</summary>
    private readonly HashSet<string> _cleared = [];

    public bool AnyFinished => Flights.Any(f => f.Done);

    /// <summary>Takes one finished transfer out of the dock.</summary>
    public void ClearFlight(string id) => Clear(Flights.Where(f => f.Id == id && f.Done));

    /// <summary>Takes every finished transfer out of the dock, landed or not.</summary>
    public void ClearFinished() => Clear(Flights.Where(f => f.Done));

    private void Clear(IEnumerable<Flight> which)
    {
        var ids = which.Select(f => f.Id).ToHashSet();
        if (ids.Count == 0) return;
        _cleared.UnionWith(ids);
        Flights = Flights.Where(f => !ids.Contains(f.Id)).ToList();
        if (Lane == Lane.Detail && DetailId is { } open && ids.Contains(open)) CloseLane();
    }

    /// <summary>Landed transfers leave the dock after a minute, unless their card is open.</summary>
    private void SweepLanded()
    {
        var now = DateTime.Now;
        var open = ShownLane == Lane.Detail && !Flipped ? DetailId : null;
        var landed = Flights.Where(f => f.Done && f.Failure is null && f.Id != open && now - f.DoneAt > LandedStays).ToList();
        if (landed.Count == 0) return;
        Clear(landed);
        Touch();
    }

    /// <summary>Asks the views to redraw, once, on the next turn of the UI thread.</summary>
    public void Touch()
    {
        if (_queued) return;
        _queued = true;
        _ui.TryEnqueue(DispatcherQueuePriority.Normal, () =>
        {
            _queued = false;
            Changed?.Invoke();
        });
    }

    /// <summary>Runs a view's action and redraws.</summary>
    public void Do(Action a)
    {
        a();
        Touch();
    }

    // ---- look ----

    public Theme Theme { get; private set; } = new(ThemeStyle.Hop, false);

    public bool IsDark => Settings.Appearance == AppearanceChoice.Dark || (Settings.Appearance == AppearanceChoice.Auto && SystemDark);

    public SurfaceMaterial EffectiveMaterial => SystemTransparency ? Settings.Material : SurfaceMaterial.Solid;

    /// <summary>Rebuilds the theme. Returns whether the style or light/dark changed.</summary>
    public bool RefreshTheme()
    {
        var next = new Theme(Settings.Style, IsDark, EffectiveMaterial, Settings.GlassTransparency);
        var changed = next.Style != Theme.Style || next.Dark != Theme.Dark;
        Theme = next;
        return changed;
    }

    /// <summary>Changes style or appearance with the wipe.</summary>
    public void SetLook(ThemeStyle? style = null, AppearanceChoice? appearance = null)
    {
        var next = new Theme(style ?? Settings.Style,
            (appearance ?? Settings.Appearance) == AppearanceChoice.Dark || ((appearance ?? Settings.Appearance) == AppearanceChoice.Auto && SystemDark),
            EffectiveMaterial, Settings.GlassTransparency);
        if (style is { } s) Settings.Style = s;
        if (appearance is { } a) Settings.Appearance = a;
        Settings.Save();
        CmdOpen = false;
        Query = "";
        if (next.Style != Theme.Style || next.Dark != Theme.Dark) LookChanging?.Invoke(next);
        else { RefreshTheme(); Touch(); }
    }

    public string Verb => Theme.Verb;
    public string VerbLower => Theme.VerbLower;

    /// <summary>Switches between the design's scenario and the live core.</summary>
    public void SetDemo(bool on)
    {
        if (on == Demo) return;
        Demo = on;
        Settings.Demo = on;
        Settings.Save();
        _tickTimer?.Stop();
        Flights = [];
        Pocket = null;
        Shelf = [];
        Knock = null;
        Lane = Lane.Log;
        Crowded = false;
        if (on) SeedDemo();
        else
        {
            Devices = [];
            RingIds = [];
            LoadHistory();
            Sync();
            if (!Model.Running) _ = Model.StartAsync();
        }
        Touch();
    }

    // ---- messages ----

    public void Say(string text)
    {
        Toast = text;
        ToastSerial++;
        _toastTimer ??= MakeTimer(() => { Toast = null; });
        _toastTimer.Interval = TimeSpan.FromSeconds(3.2);
        _toastTimer.Start();
        Touch();
    }

    /// <summary>Puts text on the clipboard and flips the button to "Copied ✓".</summary>
    public void Copy(string text, string key, string message)
    {
        if (string.IsNullOrEmpty(text)) return;
        Platform.CopyText(text);
        Sound.Play(Cue.Copy);
        Copied = key;
        Say(message);
        _copyTimer ??= MakeTimer(() => { Copied = null; });
        _copyTimer.Interval = TimeSpan.FromSeconds(1.6);
        _copyTimer.Start();
    }

    public string CopyLabel(string key) => Copied == key ? L.T("Copied ✓") : L.T("Copy");

    private DispatcherQueueTimer MakeTimer(Action onTick)
    {
        var t = _ui.CreateTimer();
        t.IsRepeating = false;
        t.Tick += (_, _) => { onTick(); Touch(); };
        return t;
    }

    // ---- lookups ----

    public Device? Device(string id) => Devices.GetValueOrDefault(id);
    public string NameOf(string id) => Devices.TryGetValue(id, out var d) ? d.Name : L.T("Unknown device");
    public Flight? LastFlight(string id) => Flights.LastOrDefault(f => f.DeviceId == id);
    public List<Flight> LiveFlights => Flights.Where(f => !f.Done).ToList();

    /// <summary>Average progress of everything flowing, 0…100, or null when nothing is.</summary>
    public double? TotalProgress
    {
        get
        {
            var f = LiveFlights.Where(x => x.Asking == 0).ToList();
            return f.Count == 0 ? null : f.Average(x => x.Progress);
        }
    }

    public Flight? DetailFlight => Flights.FirstOrDefault(f => f.Id == DetailId);

    /// <summary>The lane to actually show, falling back to the log when its subject is gone.</summary>
    public Lane ShownLane =>
        (Lane == Lane.Detail && DetailFlight is null) || (Lane == Lane.Incoming && Knock is null) ? Lane.Log : Lane;

    public bool IsBlocked(Device d) =>
        (Settings.Reach == ReachMode.LocalOnly && d.Ring == Ring.Far)
        || (Settings.Reach == ReachMode.Everywhere && !Settings.RelayFallback && d.Reach == Reach.Relay);

    public bool IsUnavailable(Device d) => d.Reach == Reach.Offline || (d.LocalSend && !Settings.LocalSend) || IsBlocked(d);

    public int VisibleCount => RingIds.Count(id => Devices.TryGetValue(id, out var d) && d.Reach != Reach.Offline);

    /// <summary>The window subtitle: "1 in flight · 6 devices around".</summary>
    public string Subtitle
    {
        get
        {
            var parts = new List<string>();
            if (Settings.Reach == ReachMode.LocalOnly) parts.Add(L.T("This Wi‑Fi only"));
            else if (LiveFlights.Any(f => f.Reach == Reach.Relay)) parts.Add(L.T("Using public relay"));
            else if (!Settings.RelayFallback) parts.Add(L.T("Direct only"));
            if (LiveFlights.Count > 0) parts.Add(L.F("%lld in flight", LiveFlights.Count));
            var n = VisibleCount;
            parts.Add(L.F("%lld devices around", n));
            if (!Demo && Model.Status == AppModel.State.Failed) parts.Insert(0, L.T("Core not running"));
            return string.Join(" · ", parts);
        }
    }

    /// <summary>"Relay · n0 public", or "Relay · yours" with relays of your own.</summary>
    public string RelayLabel => Settings.RelayUrls.Count > 0 ? L.T("Relay · yours") : L.T("Relay · n0 public");

    public string DeviceName => Demo ? "Surface Laptop" : Model.DeviceName;

    // ---- lanes ----

    public void Open(Lane lane)
    {
        Lane = lane;
        Flipped = false;
        CmdOpen = false;
        Query = "";
        if (lane == Lane.Invite || lane == Lane.Me) RefreshInvite();
    }

    public void ToggleLane(Lane lane)
    {
        Lane = Lane == lane ? Lane.Log : lane;
        if (Lane is Lane.Invite or Lane.Me) RefreshInvite();
    }

    public void CloseLane() => Lane = Lane.Log;

    public void OpenDetail(string id)
    {
        DetailId = id;
        Open(Lane.Detail);
    }

    // ---- pocket ----

    /// <summary>Makes a batch the pocket; whatever was in the pocket moves to the shelf.</summary>
    public void Activate(Batch batch)
    {
        var all = (Pocket is null ? new List<Batch>() : [Pocket]).Concat(Shelf).ToList();
        var found = all.FirstOrDefault(b => b.Id == batch.Id) ?? batch;
        Pocket = found;
        Shelf = all.Where(b => b.Id != found.Id).Take(12).ToList();
    }

    private string NextKey(string prefix) => $"{prefix}{++_batchCounter}";

    /// <summary>Files from a picker, a drop or the clipboard.</summary>
    public void AddFiles(IReadOnlyList<string> paths, string? note = null, string? name = null)
    {
        if (paths.Count == 0) return;
        var stats = new FileStats(paths);
        if (Pocket is { Kind: Batch.Kinds.Files, SentTo.Count: 0 } p && note is null)
        {
            Pocket = p with
            {
                Paths = [.. p.Paths, .. paths],
                Files = p.Files + stats.Count,
                Bytes = p.Bytes + stats.Bytes,
                Exts = p.Exts.Concat(stats.Exts).Where(e => e.Length > 0).Distinct().Concat(["", "", ""]).Take(3).ToList(),
            };
            Say(L.F("Added %lld files to %@", stats.Count, p.Name));
            Sound.Play(Cue.Pocket);
            return;
        }
        var b = new Batch
        {
            Id = NextKey("f"), Name = name ?? stats.Name, Files = stats.Count, Bytes = stats.Bytes, Exts = stats.Exts,
            Paths = paths.ToList(), Note = note,
        };
        var old = Pocket;
        Activate(b);
        Sound.Play(Cue.Pocket);
        Flipped = false;
        TextOpen = false;
        if (old is not null) Say(L.F("New batch: %@. %@ moved to the shelf.", b.Name, old.Name));
        Touch();
    }

    public async void ChooseFiles()
    {
        if (Pocket is { Kind: Batch.Kinds.Text, SentTo.Count: 0 } p)
        {
            TextDraft = p.Text ?? "";
            TextOpen = true;
            Touch();
            return;
        }
        if (Demo && Pocket is { Kind: Batch.Kinds.Files, SentTo.Count: 0, Paths.Count: 0 } demo)
        {
            // The design's prototype: adding to a made-up batch.
            Pocket = demo with { Files = demo.Files + 2, Bytes = demo.Bytes + 40_000_000, Note = null };
            Say(L.F("Added %lld files to %@", 2, demo.Name));
            return;
        }
        try
        {
            var files = await Platform.ChooseFilesAsync();
            AddFiles(files);
        }
        catch (Exception e) { Say(L.F("Couldn’t open the file picker: %@", e.Message)); }
    }

    public void EmptyPocket()
    {
        if (Pocket is { } p)
        {
            Say(L.F("%@ moved to the shelf", p.Name));
            Shelf = new[] { p }.Concat(Shelf).Take(12).ToList();
        }
        Pocket = null;
    }

    public void OpenText()
    {
        TextOpen = true;
        TextDraft = "";
        ShelfOpen = false;
    }

    public void PutText()
    {
        var t = TextDraft.Trim();
        if (t.Length == 0) return;
        var b = TextBatch(t);
        TextOpen = false;
        if (Pocket is { Kind: Batch.Kinds.Text, SentTo.Count: 0 } p)
        {
            Pocket = b with { Id = p.Id };
            Say(L.T("Text updated"));
            return;
        }
        var old = Pocket;
        Activate(b);
        Sound.Play(Cue.Pocket);
        Say(old is null ? L.T("Text is in your pocket") : L.F("Text is in your pocket. %@ moved to the shelf", old.Name));
    }

    /// <summary>A text batch. <paramref name="source"/> says where it came from, such as "clipboard".</summary>
    public Batch TextBatch(string t, string? source = null)
    {
        var shortText = t.Length > 24 ? t[..24] + L.T("…") : t;
        var isLink = Uri.TryCreate(t, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http");
        string? note = (isLink, source) switch
        {
            (true, "clipboard") => L.T("Link from the clipboard"),
            (true, _) => L.F("Link · %lld characters", t.Length),
            (false, "clipboard") => L.F("Text from the clipboard · %lld characters", t.Length),
            _ => null,
        };
        return new Batch { Id = NextKey("x"), Kind = Batch.Kinds.Text, Name = $"“{shortText}”", Exts = [isLink ? "URL" : "Aa", "", ""], Text = t, Note = note };
    }

    /// <summary>Ctrl+V: files, an image or text from the clipboard go into the pocket.</summary>
    public async void Paste()
    {
        var old = Pocket;
        switch (await Platform.ReadClipboardAsync())
        {
            case Platform.Pasted.Files(var paths):
                AddFiles(paths);
                break;
            case Platform.Pasted.Image(var path):
                AddFiles([path], note: L.F("Image from the clipboard · %@", Format.Bytes(new FileStats([path]).Bytes)), name: L.T("Pasted image"));
                break;
            case Platform.Pasted.Text(var t):
                Activate(TextBatch(t, "clipboard"));
                Sound.Play(Cue.Pocket);
                break;
            default:
                Say(L.T("The clipboard is empty"));
                return;
        }
        Flipped = false;
        TextOpen = false;
        Say(old is null || old == Pocket ? L.T("Pasted into your pocket") : L.F("Pasted into your pocket. %@ moved to the shelf", old.Name));
    }

    // ---- shelf ----

    public void PickFromShelf(Batch b)
    {
        Activate(b);
        ShelfOpen = false;
        Say(L.F("%@ is back in your pocket", b.Name));
    }

    public Batch? BatchWithId(string id)
    {
        if (Pocket?.Id == id) return Pocket;
        return Shelf.FirstOrDefault(b => b.Id == id) ?? Flights.FirstOrDefault(f => f.Id == id)?.Batch;
    }

    /// <summary>What a drag carries: the pocket, a shelf batch or a flight's batch.</summary>
    public Batch? DraggedBatch(string? key) => key switch
    {
        null => null,
        "pocket" => Pocket,
        _ when key.StartsWith("k:") => Shelf.FirstOrDefault(b => b.Id == key[2..]) ?? (Pocket?.Id == key[2..] ? Pocket : null),
        _ => Flights.FirstOrDefault(f => f.Id == key)?.Batch,
    };

    // ---- sending ----

    /// <summary>Sends the pocket (or <paramref name="batch"/>) to a device.</summary>
    public void Send(string id, Batch? batch = null, bool again = false)
    {
        if (!Devices.TryGetValue(id, out var d)) return;
        CmdOpen = false;
        Query = "";
        Flipped = false;
        Dragging = null;
        if (d.Reach == Reach.Offline) { Say(L.F("%@ is offline. Hopdrop will retry when it shows up again.", d.Name)); return; }
        if (d.LocalSend && !Settings.LocalSend) { Say(L.F("Turn on LocalSend compatibility to reach %@", d.Name)); return; }
        if (Settings.Reach == ReachMode.LocalOnly && d.Ring == Ring.Far) { Say(L.F("%@ is outside this network. Switch Reach to Everywhere.", d.Name)); return; }
        if (Settings.Reach == ReachMode.Everywhere && !Settings.RelayFallback && d.Reach == Reach.Relay)
        {
            Say(L.F("%@ can only be reached through a relay. Turn on Relay fallback.", d.Name));
            return;
        }
        var b = batch ?? Pocket;
        if (b is null)
        {
            var running = Flights.FirstOrDefault(f => f.DeviceId == id && !f.Done);
            if (running is not null) { OpenDetail(running.Id); return; }
            Nudge++;
            Sound.Play(Cue.Tap);
            Say(L.T("Your pocket is empty. Add files first."));
            return;
        }
        var known = (Pocket is null ? [] : new List<Batch> { Pocket }).Concat(Shelf).FirstOrDefault(x => x.Id == b.Id);
        // Still on its way: show it rather than start a second one.
        if (Flights.FirstOrDefault(f => f.DeviceId == id && !f.Done && f.Batch?.Id == b.Id) is { } flying)
        {
            OpenDetail(flying.Id);
            Say(L.F("%@ is already on its way to %@", b.Name, d.Name));
            return;
        }
        // It got there before: a second copy only if asked for, so a stray click doesn't send twice.
        if (!again && (known?.SentTo.Contains(id) ?? false))
        {
            Confirm = new Confirmation.SendAgain(id, d.Name, b.Id, b.Name);
            return;
        }

        string flightId;
        if (Demo)
        {
            flightId = "t" + NextKey("");
            var f = new Flight
            {
                Id = flightId, DeviceId = id, Outgoing = true, Title = b.Name, Meta = b.Meta, Batch = b,
                Progress = b.IsText ? 96 : 0, Reach = d.Reach, Asking = d.Paired ? 0 : 6,
            };
            Flights = Flights.Where(x => !(x.Done && x.DeviceId == id)).Append(f).TakeLast(6).ToList();
            StartTicking();
        }
        else
        {
            if (LiveSend(b, d) is not { } live) return;
            flightId = live;
        }

        MarkSent(b, id);
        Sound.Play(Cue.Send);
        // Sending again goes to someone already counted.
        var n = again ? known?.SentTo.Count ?? 1 : (known?.SentTo.Count ?? 0) + 1;
        OpenDetail(flightId);
        var asking = !d.Paired && Demo;
        Say((asking, n > 1) switch
        {
            (false, false) => L.F("%@ to %@", Theme.Verbing, d.Name),
            (false, true) => L.F("%@ to %@ · %@ is going to %lld people", Theme.Verbing, d.Name, b.Name, n),
            (true, false) => L.F("Asking %@ to accept", d.Name),
            (true, true) => L.F("Asking %@ to accept · %@ is going to %lld people", d.Name, b.Name, n),
        });
    }

    private void MarkSent(Batch b, string id)
    {
        Batch Mark(Batch x) => x.Id != b.Id || x.SentTo.Contains(id) ? x : x with { SentTo = [.. x.SentTo, id] };
        var known = (Pocket is null ? [] : new List<Batch> { Pocket }).Concat(Shelf).Any(x => x.Id == b.Id);
        if (Pocket is not null) Pocket = Mark(Pocket);
        Shelf = Shelf.Select(Mark).ToList();
        if (!known) Shelf = new[] { b with { SentTo = [id] } }.Concat(Shelf).Take(12).ToList();
    }

    /// <summary>Puts the batch of the shown transfer back in the pocket.</summary>
    public void SendToOthers()
    {
        if (DetailFlight is not { Batch: { } b } f) return;
        Activate(b with { SentTo = Flights.Where(x => x.Outgoing && x.Batch?.Id == b.Id).Select(x => x.DeviceId).ToList() });
        Lane = Lane.Log;
        Say(L.F("%@ is in your pocket. Click more bubbles to %@ it.", f.Title, VerbLower));
    }

    /// <summary>Transfers that are moving or paused: not still asking, not finished.</summary>
    private List<Flight> Pausable => LiveFlights.Where(f => f.Asking == 0 && f.Failure is null).ToList();
    public bool CanPauseAll => Pausable.Count > 0;
    public bool AllPaused => CanPauseAll && Pausable.All(f => f.Paused);

    /// <summary>Pauses or resumes everything in flight, from the tray menu. As on macOS.</summary>
    public void SetAllPaused(bool paused)
    {
        foreach (var f in Pausable.Where(f => f.Paused != paused))
        {
            f.Paused = paused;
            if (!Demo)
            {
                if (paused) Model.Pause(f.Id); else Model.Resume(f.Id);
            }
        }
    }

    public void TogglePause()
    {
        if (DetailFlight is not { } f) return;
        f.Paused = !f.Paused;
        if (!Demo)
        {
            if (f.Paused) Model.Pause(f.Id); else Model.Resume(f.Id);
        }
    }

    public void CancelShown()
    {
        if (DetailFlight is not { } f) return;
        if (!Demo) Model.Cancel(f.Id);
        Flights.RemoveAll(x => x.Id == f.Id);
        Lane = Lane.Log;
        Say(L.T("Cancelled. Partial data was removed."));
    }

    // ---- incoming ----

    public void Accept()
    {
        if (Knock is not { } k) return;
        var folder = InFolder ?? Settings.DefaultFolder;
        Settings.Remember(folder);
        Settings.Save();
        InFolder = null;
        FolderMenu = null;
        if (Demo)
        {
            var id = "t" + NextKey("");
            var b = new Batch { Id = "bw", Name = "Wedding Photos", Files = 1206, Bytes = 18_600_000_000, Exts = ["JPG", "RAW", "TXT"] };
            Flights = Flights.Append(new Flight
            {
                Id = id, DeviceId = "lina", Outgoing = false, Title = "Wedding Photos", Meta = "1,204 files · 18.6 GB", Batch = b,
                Progress = 0, Reach = Reach.Direct, Folder = folder.Label,
            }).TakeLast(6).ToList();
            Knock = null;
            LinaPaired = KeepVisitor;
            if (!KeepVisitor && Devices.TryGetValue("lina", out var lina)) Devices["lina"] = lina with { Paired = false };
            if (!RingIds.Contains("lina")) RingIds.Add("lina");
            StartTicking();
            OpenDetail(id);
        }
        else
        {
            LiveAnswer(k, true, folder);
            Knock = null;
            if (Lane == Lane.Incoming) Lane = Lane.Log;
        }
        Sound.Play(Cue.Accept);
        Say(L.F("Receiving from %@ into %@", k.DeviceName, folder.Label));
    }

    public void Decline()
    {
        if (Knock is not { } k) return;
        if (!Demo) LiveAnswer(k, false, null);
        Knock = null;
        Lane = Lane.Log;
        Say(L.T("Declined. Nothing was saved."));
    }

    public async void ChooseIncomingFolder()
    {
        FolderMenu = null;
        if (await Platform.ChooseFolderAsync() is not { } f) return;
        InFolder = f;
        Say(L.F("Picked %@", f.Label));
    }

    public async void ChooseDefaultFolder()
    {
        FolderMenu = null;
        if (await Platform.ChooseFolderAsync() is not { } f) return;
        Settings.Remember(f);
        Settings.SaveTo = f.Path;
        Settings.Save();
        Say(L.F("Received files now start in %@", f.Label));
    }

    public void ForgetFolder(SavedFolder f)
    {
        var wasDefault = Settings.SaveTo == f.Path;
        Settings.Forget(f);
        Settings.Save();
        if (InFolder?.Path == f.Path) InFolder = null;
        Say(wasDefault ? L.F("%@ removed from recent folders. Back to Last used. The folder itself is untouched.", f.Label)
            : L.F("%@ removed from recent folders. The folder itself is untouched.", f.Label));
    }

    // ---- receive with a code ----

    public enum CodeKind { Empty, Words, Link, Manual, Bad }

    public CodeKind RxKind
    {
        get
        {
            var v = RxInput.Trim().ToLowerInvariant();
            if (v.Length == 0) return CodeKind.Empty;
            if (v.StartsWith("hd1:")) return CodeKind.Manual;
            if (v.Contains("hopdropapp.github.io/t#") || v.StartsWith("hopdrop://t/")) return CodeKind.Link;
            var words = v.Split([' ', '-', '·', '.'], StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 3 && words.All(w => w.All(char.IsLetter))) return CodeKind.Words;
            return CodeKind.Bad;
        }
    }

    public string CodeHint => RxKind switch
    {
        CodeKind.Empty => L.T("Words, a Hopdrop link or an hd1 code all work here."),
        CodeKind.Words => L.T("Pickup code · looks the sender up on the DHT"),
        CodeKind.Link => L.T("Invite link · connects straight to the sender"),
        CodeKind.Manual => L.T("Manual code · makes a reply code for them"),
        _ => L.T("That doesn’t look like a code, link or hd1 code"),
    };

    public void ConnectCode()
    {
        switch (RxKind)
        {
            case CodeKind.Empty or CodeKind.Bad:
                return;
            case CodeKind.Manual:
                if (Demo) RxReply = true; else CheckThenConnect(RxInput, reply: true);
                break;
            default:
                if (Demo) { RxInput = ""; StartIncoming(); }
                else CheckThenConnect(RxInput, reply: false);
                break;
        }
    }

    public async void PasteCode()
    {
        if (await Platform.ReadClipboardTextAsync() is { } s) RxInput = s;
        else Say(L.T("The clipboard has no text"));
        Touch();
    }

    public async void PasteReply()
    {
        if (await Platform.ReadClipboardTextAsync() is { } s) ReplyInput = s;
        else Say(L.T("The clipboard has no text"));
        SubmitReply();
        Touch();
    }

    /// <summary>Takes the reply to our manual code.</summary>
    public void SubmitReply()
    {
        if (!ReplyInput.Trim().StartsWith("hd1:", StringComparison.OrdinalIgnoreCase)) return;
        if (Demo) Later(500, () => Sam = SamState.Asking);
        else AcceptReplyLive();
    }

    public string InviteCode => Demo ? "maple river orbit" : LiveInvite?.Words ?? (InviteBusy ? L.T("…") : "—");
    public string InviteLink => Demo ? "https://hopdropapp.github.io/t#k7p2q9xa" : LiveInvite?.Link ?? "";
    public string MyLink => Demo ? "https://hopdropapp.github.io/t#m4cbr0x8" : LiveInvite?.Link ?? "";
    public string ManualCode => Demo ? "hd1:eyJrIjoiazdwMnE5eGEiLCJ2NiI6IjI0MGU6M2ExOjo5YyJ9" : LiveInvite?.ManualCode ?? "";
    public string ReplyCode => Demo ? "hd1:eyJrIjoibTRjYjByMHgiLCJ2NCI6IjgzLjIxMC40LjE3In0" : LiveReply ?? "";

    /// <summary>A long link cut down to its start and end, for showing.</summary>
    public static string ShortLink(string link)
    {
        var bare = link.Replace("https://", "");
        var hash = bare.IndexOf('#');
        if (hash < 0) return bare;
        var fragment = bare[(hash + 1)..];
        return fragment.Length <= 10 ? bare : $"{bare[..(hash + 1)]}{fragment[..4]}…{fragment[^4..]}";
    }

    /// <summary>Who is on the line after using one of our codes.</summary>
    public sealed record PairAsk(string Name, string SafetyNumber);

    public PairAsk? Asking => Demo
        ? Sam == SamState.Asking ? new PairAsk("Sam’s ThinkPad", "482 913") : null
        : Model.PairRequests.FirstOrDefault() is { } r ? new PairAsk(r.Peer.Name, r.SafetyNumber) : null;

    public void ApprovePairing()
    {
        if (Demo) ApproveSam(); else AnswerPairingLive(true);
    }

    public void DenyPairing()
    {
        if (Demo) { Sam = SamState.None; Say(L.T("Not paired. The code is now void.")); }
        else AnswerPairingLive(false);
    }

    private void ApproveSam()
    {
        Sam = SamState.Paired;
        Sound.Play(Cue.Paired);
        if (!RingIds.Contains("sam")) RingIds.Add("sam");
        Lane = Lane.Log;
        if (Pocket is not null) Later(450, () => Send("sam"));
        else Say(L.T("Sam’s ThinkPad joined your orbit"));
    }

    // ---- history ----

    /// <summary>History, newest first, filtered by the tab.</summary>
    public List<HistoryEntry> HistoryRows => History.Where(h => HistoryTab == 0 || h.Outgoing == (HistoryTab == 1)).ToList();

    public void Record(Flight f)
    {
        var entry = new HistoryEntry
        {
            Id = f.Id, Outgoing = f.Outgoing, IsText = f.Batch?.IsText ?? false, Title = f.Title, Text = f.Batch?.Text,
            DeviceName = NameOf(f.DeviceId), Detail = f.Batch?.Size ?? f.Meta, Folder = f.Folder,
            How = f.Reach.Route(), Date = DateTime.Now, Paths = f.Outgoing ? [] : f.Batch?.Paths ?? [],
        };
        History = new[] { entry }.Concat(History.Where(h => h.Id != entry.Id)).ToList();
    }

    public void OpenEntry(HistoryEntry h)
    {
        HistoryMenu = null;
        if (h.IsText)
        {
            Platform.CopyText(h.Text ?? h.Title);
            Say(L.T("Copied to the clipboard"));
            return;
        }
        if (h.Outgoing || h.Paths.Count == 0) { ShowEntry(h); return; }
        if (Demo || !Platform.Open(h.Paths)) Say(h.Folder is { } f ? L.F("Opened %@ from %@", h.Title, f) : L.F("Opened %@", h.Title));
    }

    public void ShowEntry(HistoryEntry h)
    {
        HistoryMenu = null;
        if (!Demo && h.Paths.Count > 0 && Platform.Reveal(h.Paths)) return;
        Say(h.Folder is { } f ? L.F("Shown in File Explorer · %@", f) : L.T("Shown in File Explorer"));
    }

    public void Resend(HistoryEntry h)
    {
        HistoryMenu = null;
        Batch b;
        if (h.IsText) b = TextBatch(h.Text ?? h.Title);
        else
        {
            var stats = new FileStats(h.Paths);
            b = new Batch { Id = $"h-{h.Id}", Name = h.Title, Files = Math.Max(h.Paths.Count, 1), Bytes = stats.Bytes, Exts = stats.Exts, Paths = h.Paths, Note = h.Detail };
        }
        Activate(b);
        Lane = Lane.Log;
        Say(L.F("%@ is in your pocket. Click bubbles to %@ it.", h.Title, VerbLower));
    }

    // ---- confirmations ----

    /// <summary>Quits and opens Hopdrop again; set by the window.</summary>
    public Action? Restart { get; init; }

    public void Confirmed()
    {
        if (Confirm is not { } c) return;
        Confirm = null;
        switch (c)
        {
            case Confirmation.PocketItem(var name):
                Pocket = null;
                Say(L.F("%@ removed from your pocket", name));
                break;
            case Confirmation.ShelfItem(var id, var name):
                Shelf.RemoveAll(b => b.Id == id);
                if (Shelf.Count == 0) ShelfOpen = false;
                Say(L.F("%@ removed from the shelf", name));
                break;
            case Confirmation.ShelfAll(var n):
                Shelf = [];
                ShelfOpen = false;
                Say(L.F("Cleared %lld batches from the shelf. History still has them.", n));
                break;
            case Confirmation.HistoryItem(var id, _, var isText):
                History = History.Where(h => h.Id != id).ToList();
                Say(isText ? L.T("Removed from history.") : L.T("Removed from history. The file stays."));
                break;
            case Confirmation.HistoryAll:
                History = [];
                HistoryMenu = null;
                Say(L.T("History cleared. Received files stay where they are."));
                break;
            case Confirmation.SendAgain(var deviceId, _, var batchId, _):
                if (BatchWithId(batchId) is { } again) Send(deviceId, again, again: true);
                break;
            case Confirmation.Relaunch:
                Restart?.Invoke();
                break;
            case Confirmation.ForgetDevice(var id, var name):
                ForgetDevice(id);
                Say(L.F("%@ is no longer paired", name));
                break;
        }
    }

    // ---- crowd ----

    public void TogglePin(string id)
    {
        var name = NameOf(id);
        if (Pins.Remove(id)) Say(L.F("%@ goes back to automatic", name));
        else { Pins.Add(id); Say(L.F("%@ stays on the ring", name)); }
    }

    public void OpenCrowd(string? filter)
    {
        CrowdFilter = filter;
        CrowdQuery = "";
        Lane = Lane.Crowd;
    }

    // ---- escape ----

    /// <summary>Closes the topmost thing that is open. Returns whether anything was.</summary>
    public bool Escape()
    {
        if (Confirm is not null) Confirm = null;
        else if (CmdOpen) { CmdOpen = false; Query = ""; }
        else if (MoreOpen) MoreOpen = false;
        else if (VisOpen) VisOpen = false;
        else if (FolderMenu is not null) FolderMenu = null;
        else if (HistoryMenu is not null) HistoryMenu = null;
        else if (TextOpen || ShelfOpen) { TextOpen = false; ShelfOpen = false; }
        else if (Flipped) Flipped = false;
        else if (Lane != Lane.Log) Lane = Lane.Log;
        else return false;
        return true;
    }

    /// <summary>Runs an action after a delay, on the UI thread, then redraws.</summary>
    public void Later(int ms, Action a)
    {
        var t = _ui.CreateTimer();
        t.Interval = TimeSpan.FromMilliseconds(ms);
        t.IsRepeating = false;
        t.Tick += (_, _) => { t.Stop(); a(); Touch(); };
        t.Start();
    }
}
