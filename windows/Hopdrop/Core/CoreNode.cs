using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hopdrop.Core;

/// <summary>
/// A running Hopdrop device in the Rust core. Methods block until the core
/// answers; the slow ones have async versions that run on the thread pool.
/// Events arrive on core threads.
/// </summary>
public sealed class CoreNode : IDisposable
{
    private readonly ulong _handle;
    // Kept alive for as long as the core may call it.
    private static Native.EventCallback? _callback;
    private static Action<CoreEvent>? _sink;

    private CoreNode(ulong handle) => _handle = handle;

    public static Task<CoreNode> StartAsync(
        string deviceName, DeviceKind kind, string dataDir, NetworkSettings settings, Action<CoreEvent> onEvent)
    {
        _sink = onEvent;
        _callback ??= OnEvent;
        var config = new JsonObject
        {
            ["deviceName"] = deviceName,
            ["deviceKind"] = JsonValue.Create(Camel(kind.ToString())),
            ["dataDir"] = dataDir,
            ["settings"] = SettingsJson(settings),
        };
        return Task.Run(() =>
        {
            var ok = Native.Start(config.ToJsonString(), _callback);
            return new CoreNode(ok!.GetValue<ulong>());
        });
    }

    public string Id() => Call("id")!.GetValue<string>();

    public List<Peer> Peers() => Deserialize<List<Peer>>(Call("peers")) ?? [];

    public List<Peer> PairedDevices() => Deserialize<List<Peer>>(Call("pairedDevices")) ?? [];

    public void SetDeviceName(string name) => Call("setDeviceName", new JsonObject { ["name"] = name });

    public Task ApplySettingsAsync(NetworkSettings s) =>
        Task.Run(() => Call("applySettings", new JsonObject { ["settings"] = SettingsJson(s) }));

    /// <summary>Sends files, folders and texts. Returns the transfer id at once.</summary>
    public string Send(string peerId, IEnumerable<string> paths, IEnumerable<string> texts)
    {
        var items = new JsonArray();
        foreach (var p in paths) items.Add(new JsonObject { ["path"] = p });
        foreach (var t in texts) items.Add(new JsonObject { ["text"] = t });
        return Call("send", new JsonObject { ["peerId"] = peerId, ["items"] = items })!.GetValue<string>();
    }

    public void Respond(string transferId, bool accept, string? folder) =>
        Call("respond", new JsonObject { ["transferId"] = transferId, ["accept"] = accept, ["folder"] = folder });

    public void Cancel(string transferId) => Call("cancel", new JsonObject { ["transferId"] = transferId });
    public void Pause(string transferId) => Call("pause", new JsonObject { ["transferId"] = transferId });
    public void Resume(string transferId) => Call("resume", new JsonObject { ["transferId"] = transferId });

    public Task<Invite> CreateInviteAsync() => Task.Run(() => Deserialize<Invite>(Call("createInvite"))!);

    public void CancelInvites() => Call("cancelInvites");

    /// <summary>Uses someone's words, link or hd1 code; returns once they answer.</summary>
    public Task<Peer> RedeemCodeAsync(string code) =>
        Task.Run(() => Deserialize<Peer>(Call("redeemCode", new JsonObject { ["code"] = code }))!);

    /// <summary>The paired device a code belongs to, or null if it isn't one; words take a DHT lookup.</summary>
    public Task<Peer?> PairedDeviceForCodeAsync(string code) =>
        Task.Run(() => Deserialize<Peer>(Call("pairedDeviceForCode", new JsonObject { ["code"] = code })));

    public string ReplyCode(string code) => Call("replyCode", new JsonObject { ["code"] = code })!.GetValue<string>();

    public void AcceptReplyCode(string reply) => Call("acceptReplyCode", new JsonObject { ["reply"] = reply });

    public void AnswerPairing(string requestId, bool accept) =>
        Call("answerPairing", new JsonObject { ["requestId"] = requestId, ["accept"] = accept });

    public bool ForgetDevice(string peerId) =>
        Call("forgetDevice", new JsonObject { ["peerId"] = peerId })!.GetValue<bool>();

    public string SafetyNumber(string peerId) =>
        Call("safetyNumber", new JsonObject { ["peerId"] = peerId })!.GetValue<string>();

    /// <summary>The safety number for a code being redeemed, once the other device is known; else null.</summary>
    public string? CodeSafetyNumber(string code) =>
        Call("codeSafetyNumber", new JsonObject { ["code"] = code }) is JsonValue v ? v.GetValue<string>() : null;

    public Task ShutdownAsync() => Task.Run(() => Call("shutdown"));

    public void Dispose() => Native.hd_release(_handle);

    private JsonNode? Call(string method, JsonObject? args = null) => Native.Call(_handle, method, args);

    private static T? Deserialize<T>(JsonNode? node) => node is null ? default : node.Deserialize<T>(Native.Json);

    private static string Camel(string s) => char.ToLowerInvariant(s[0]) + s[1..];

    private static JsonObject SettingsJson(NetworkSettings s) => new()
    {
        ["visibility"] = Camel(s.Visibility.ToString()),
        ["localOnly"] = s.LocalOnly,
        ["relayFallback"] = s.RelayFallback,
        ["relayUrls"] = new JsonArray(s.RelayUrls.Select(u => (JsonNode?)u).ToArray()),
        ["bypassVpn"] = s.BypassVpn,
        ["portMapping"] = s.PortMapping,
        ["localSend"] = s.LocalSend,
        ["congestion"] = Camel(s.Congestion.ToString()),
        ["circuitBreaker"] = s.CircuitBreaker,
        ["uploadLimit"] = s.UploadLimit,
    };

    private static void OnEvent(IntPtr p)
    {
        try
        {
            var e = JsonNode.Parse(Native.Read(p)) as JsonObject;
            if (e is null) return;
            CoreEvent? ev = (string?)e["type"] switch
            {
                "peerFound" => new CoreEvent.PeerFound(Deserialize<Peer>(e["peer"])!),
                "peerLost" => new CoreEvent.PeerLost((string)e["peerId"]!),
                "offer" => new CoreEvent.Offer(Deserialize<IncomingOffer>(e["offer"])!),
                "progress" => new CoreEvent.ProgressMade(Deserialize<Progress>(e["progress"])!),
                "finished" => new CoreEvent.Finished(
                    (string)e["transferId"]!,
                    (string?)e["direction"] == "incoming" ? Direction.Incoming : Direction.Outgoing,
                    Deserialize<TransferOutcome>(e["outcome"])!),
                "pairRequested" => new CoreEvent.PairRequested(Deserialize<PairRequest>(e["request"])!),
                "paired" => new CoreEvent.Paired(Deserialize<Peer>(e["peer"])!),
                "unpaired" => new CoreEvent.Unpaired((string)e["peerId"]!),
                _ => null,
            };
            if (ev is not null) _sink?.Invoke(ev);
        }
        catch (Exception ex)
        {
            Hopdrop.Model.Log.Write($"bad core event: {ex}");
        }
    }
}
