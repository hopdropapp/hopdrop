using Hopdrop.Core;
using Microsoft.UI.Dispatching;

namespace Hopdrop.Model;

/// <summary>App state on top of the Rust core. Lives on the UI thread.</summary>
public sealed class AppModel
{
    public enum State { Starting, Running, Failed }

    public sealed class Transfer
    {
        public required string Id { get; init; }
        public Direction Direction { get; init; }
        public required string PeerId { get; init; }
        public required string PeerName { get; init; }
        public required string Title { get; init; }
        public List<string> Files { get; init; } = [];
        public ulong Done { get; set; }
        public ulong Total { get; set; }
        public Route Route { get; set; } = Route.Unknown;
        public TransferOutcome? Outcome { get; set; }
        /// <summary>Bytes per second, smoothed.</summary>
        public double Rate { get; set; }
        public DateTime? LastSample { get; set; }
        /// <summary>The receiver has accepted (outgoing) and bytes are moving.</summary>
        public bool Started { get; set; }
        public double Fraction => Total == 0 ? 0 : (double)Done / Total;
    }

    public sealed record ReceivedText(Guid Id, string From, string Text);

    public State Status { get; private set; } = State.Starting;
    public string? Failure { get; private set; }
    public string? NodeId { get; private set; }
    public List<Peer> Peers { get; private set; } = [];
    public List<IncomingOffer> Offers { get; } = [];
    public List<Transfer> Transfers { get; } = [];
    public List<ReceivedText> ReceivedTexts { get; } = [];
    public List<PairRequest> PairRequests { get; } = [];
    public List<Peer> PairedDevices { get; private set; } = [];
    public NetworkSettings Settings { get; private set; } = new();
    public string DeviceName { get; }

    /// <summary>Raised on the UI thread after anything changes.</summary>
    public event Action? Changed;

    private readonly DispatcherQueue _ui;
    private readonly string? _profile;
    private CoreNode? _node;

    public AppModel(DispatcherQueue ui)
    {
        _ui = ui;
        // HOPDROP_PROFILE runs a second, separate device on the same PC for testing.
        _profile = Environment.GetEnvironmentVariable("HOPDROP_PROFILE");
        var computer = Environment.MachineName;
        DeviceName = _profile is null ? Platform.FriendlyComputerName ?? computer : $"{computer} ({_profile})";
    }

    public bool Running => _node is not null;

    /// <summary>Sets the start-up settings before the node runs.</summary>
    public void Prepare(NetworkSettings s)
    {
        if (_node is null) Settings = s;
    }

    public async Task StartAsync()
    {
        if (_node is not null) return;
        var dir = Path.Combine(Platform.DataFolder, "core");
        Directory.CreateDirectory(dir);
        var startedWith = Settings;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var node = await CoreNode.StartAsync(DeviceName, DeviceKind.WindowsPc, dir, startedWith,
                e => _ui.TryEnqueue(() => Handle(e)));
            _node = node;
            NodeId = node.Id();
            Peers = node.Peers();
            PairedDevices = node.PairedDevices();
            Status = State.Running;
            Log.Write($"core started in {clock.ElapsedMilliseconds} ms");
            // Settings changed while it was starting (say, Hidden right after launch):
            // the node runs with what it was given, so hand it the rest now.
            if (Settings != startedWith)
            {
                var latest = Settings;
                Settings = startedWith;
                Log.Write("applying settings changed during start-up");
                await UpdateAsync(latest);
            }
        }
        catch (Exception e)
        {
            Status = State.Failed;
            Failure = e is CoreException ce ? ce.Sentence : e.Message;
            Hopdrop.Model.Log.Write($"core did not start: {e}");
        }
        Changed?.Invoke();
    }

    public async Task StopAsync()
    {
        var node = _node;
        _node = null;
        if (node is null) return;
        await node.ShutdownAsync();
        node.Dispose();
    }

    // ---- sending ----

    public string? Send(IReadOnlyList<string> paths, IReadOnlyList<string> texts, Peer peer, string title)
    {
        if (_node is null || (paths.Count == 0 && texts.Count == 0)) return null;
        try
        {
            var id = _node.Send(peer.Id, paths, texts);
            Transfers.Insert(0, new Transfer { Id = id, Direction = Direction.Outgoing, PeerId = peer.Id, PeerName = peer.Name, Title = title });
            Changed?.Invoke();
            return id;
        }
        catch (Exception e)
        {
            Hopdrop.Model.Log.Write($"send failed: {e.Message}");
            return null;
        }
    }

    public void Cancel(string id) => Try(() => _node?.Cancel(id));
    public void Pause(string id) => Try(() => _node?.Pause(id));
    public void Resume(string id) => Try(() => _node?.Resume(id));

    /// <summary>Applies new settings: at once where the core can, else by restarting the node.</summary>
    public async Task UpdateAsync(NetworkSettings next)
    {
        var old = Settings;
        Settings = next;
        var node = _node;
        if (node is null) return;
        // Relay fallback applies at once; a different relay takes a new endpoint.
        var restart = old.LocalOnly != next.LocalOnly || !old.RelayUrls.SequenceEqual(next.RelayUrls)
            || old.BypassVpn != next.BypassVpn || old.PortMapping != next.PortMapping
            || old.Congestion != next.Congestion || old.CircuitBreaker != next.CircuitBreaker
            || (next.Congestion == Congestion.Brutal && old.UploadLimit != next.UploadLimit);
        if (restart)
        {
            _node = null;
            await node.ShutdownAsync();
            node.Dispose();
            Peers = [];
            Status = State.Starting;
            Changed?.Invoke();
            await StartAsync();
        }
        else
        {
            await node.ApplySettingsAsync(next);
        }
    }

    // ---- pairing ----

    public Task<Invite> CreateInviteAsync() =>
        _node?.CreateInviteAsync() ?? Task.FromException<Invite>(NotRunning());

    public void CancelInvites() => Try(() => _node?.CancelInvites());

    public Task<Peer> RedeemAsync(string code) =>
        _node?.RedeemCodeAsync(code) ?? Task.FromException<Peer>(NotRunning());

    public Task<Peer?> PairedDeviceForCodeAsync(string code) =>
        _node?.PairedDeviceForCodeAsync(code) ?? Task.FromException<Peer?>(NotRunning());

    public string ReplyCode(string code) => (_node ?? throw NotRunning()).ReplyCode(code);

    public void AcceptReply(string reply) => (_node ?? throw NotRunning()).AcceptReplyCode(reply);

    public void Answer(PairRequest r, bool accept)
    {
        PairRequests.RemoveAll(x => x.RequestId == r.RequestId);
        Try(() => _node?.AnswerPairing(r.RequestId, accept));
        Changed?.Invoke();
    }

    public void Forget(string peerId)
    {
        Try(() => _node?.ForgetDevice(peerId));
        PairedDevices.RemoveAll(p => p.Id == peerId);
        Changed?.Invoke();
    }

    public string? CodeSafetyNumber(string code)
    {
        try { return _node?.CodeSafetyNumber(code); }
        catch { return null; }
    }

    public string? SafetyNumber(string peerId)
    {
        try { return _node?.SafetyNumber(peerId); }
        catch { return null; }
    }

    // ---- receiving ----

    public void Answer(IncomingOffer offer, bool accept, string? folder)
    {
        Offers.RemoveAll(o => o.TransferId == offer.TransferId);
        Try(() => _node?.Respond(offer.TransferId, accept, accept ? folder ?? Platform.DownloadsFolder : null));
        if (accept)
        {
            foreach (var t in offer.Texts) ReceivedTexts.Insert(0, new ReceivedText(Guid.NewGuid(), offer.From.Name, t));
            if (offer.Files.Count > 0)
            {
                Transfers.Insert(0, new Transfer
                {
                    Id = offer.TransferId, Direction = Direction.Incoming, PeerId = offer.From.Id, PeerName = offer.From.Name,
                    Title = offer.Files.Count == 1 ? offer.Files[0].Path : L.F("%lld files", offer.Files.Count),
                    Files = offer.Files.Select(f => f.Path).ToList(), Total = offer.TotalBytes, Started = true,
                });
            }
        }
        Changed?.Invoke();
    }

    // ---- core events ----

    private void Handle(CoreEvent e)
    {
        switch (e)
        {
            case CoreEvent.PeerFound(var peer):
                Peers.RemoveAll(p => p.Id == peer.Id);
                Peers.Add(peer);
                Peers.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
                break;
            case CoreEvent.PeerLost(var id):
                Peers.RemoveAll(p => p.Id == id);
                break;
            case CoreEvent.Offer(var offer):
                Offers.Add(offer);
                break;
            case CoreEvent.ProgressMade(var p):
            {
                var t = Transfers.FirstOrDefault(x => x.Id == p.TransferId);
                if (t is null) return;
                var now = DateTime.UtcNow;
                if (t.LastSample is { } last && p.DoneBytes >= t.Done)
                {
                    var dt = (now - last).TotalSeconds;
                    if (dt > 0.05)
                    {
                        var sample = (p.DoneBytes - t.Done) / dt;
                        t.Rate = t.Rate == 0 ? sample : t.Rate * 0.7 + sample * 0.3;
                    }
                }
                t.LastSample = now;
                t.Started = true;
                t.Done = p.DoneBytes;
                t.Total = p.TotalBytes;
                t.Route = p.RouteValue;
                break;
            }
            case CoreEvent.Finished(var id, _, var outcome):
            {
                Offers.RemoveAll(o => o.TransferId == id);
                var t = Transfers.FirstOrDefault(x => x.Id == id);
                if (t is not null)
                {
                    t.Outcome = outcome;
                    if (outcome.Completed) t.Done = t.Total;
                }
                break;
            }
            case CoreEvent.PairRequested(var r):
                PairRequests.Add(r);
                break;
            case CoreEvent.Paired(var peer):
                PairedDevices.RemoveAll(p => p.Id == peer.Id);
                PairedDevices.Add(peer);
                var i = Peers.FindIndex(p => p.Id == peer.Id);
                if (i >= 0) Peers[i] = Peers[i] with { Paired = true };
                break;
            case CoreEvent.Unpaired(var id):
            {
                PairedDevices.RemoveAll(p => p.Id == id);
                var j = Peers.FindIndex(p => p.Id == id);
                if (j >= 0) Peers[j] = Peers[j] with { Paired = false };
                break;
            }
        }
        Changed?.Invoke();
    }

    private static CoreException NotRunning() => new("unavailable", L.T("Hopdrop isn’t running"));

    private static void Try(Action a)
    {
        try { a(); }
        catch (Exception e) { Hopdrop.Model.Log.Write($"{e.Message}"); }
    }
}
