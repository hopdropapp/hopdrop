using System.Text.Json.Serialization;

namespace Hopdrop.Core;

[JsonConverter(typeof(JsonStringEnumConverter<DeviceKind>))]
public enum DeviceKind { Mac, Iphone, Ipad, AndroidPhone, AndroidTablet, WindowsPc, Linux, Unknown }

[JsonConverter(typeof(JsonStringEnumConverter<CoreVisibility>))]
public enum CoreVisibility { Everyone, MyDevices, Hidden }

[JsonConverter(typeof(JsonStringEnumConverter<Congestion>))]
public enum Congestion { Bbr, Cubic, Brutal }

public enum Direction { Outgoing, Incoming }

public enum Route { Lan, Direct, Relay, Unknown }

/// <summary>Another device: a Hopdrop device, or a LocalSend app.</summary>
public sealed record Peer(string Id, string Name, DeviceKind Kind, bool Paired, bool LocalSend);

public sealed record OfferFile(string Path, ulong Size);

/// <summary>Someone wants to send us something.</summary>
public sealed record IncomingOffer(
    string TransferId, Peer From, List<OfferFile> Files, List<string> Texts, ulong TotalBytes, string? SafetyNumber);

public sealed record Progress(
    string TransferId, string Direction, string PeerId, ulong DoneBytes, ulong TotalBytes, string Route)
{
    public Route RouteValue => Route switch
    {
        "lan" => Core.Route.Lan,
        "direct" => Core.Route.Direct,
        "relay" => Core.Route.Relay,
        _ => Core.Route.Unknown,
    };
}

/// <summary>How a transfer ended.</summary>
public sealed record TransferOutcome(string Kind, List<string>? Saved = null, string? Message = null)
{
    public bool Completed => Kind == "completed";
    public bool Declined => Kind == "declined";
    public bool Cancelled => Kind == "cancelled";
    public bool Failed => Kind == "failed";
}

/// <summary>Someone used one of our invites and wants to pair.</summary>
public sealed record PairRequest(string RequestId, Peer Peer, string Via, string SafetyNumber);

/// <summary>A one-time way for someone far away to reach this device.</summary>
public sealed record Invite(string Words, string Link, string ManualCode, ulong ExpiresAtMs);

public sealed record NetworkSettings
{
    public CoreVisibility Visibility { get; init; } = CoreVisibility.Everyone;
    public bool LocalOnly { get; init; }
    /// <summary>Let file data go through the relay when no direct path can be made. The relay
    /// still helps find addresses and punch through NATs either way.</summary>
    public bool RelayFallback { get; init; } = true;
    /// <summary>Relays of your own instead of n0's public ones; empty for those. The closest is used.</summary>
    public IReadOnlyList<string> RelayUrls { get; init; } = [];
    public bool BypassVpn { get; init; }
    public bool PortMapping { get; init; } = true;
    public bool LocalSend { get; init; } = true;
    public Congestion Congestion { get; init; } = Congestion.Bbr;
    public bool CircuitBreaker { get; init; } = true;
    /// <summary>Bytes per second; 0 is no limit.</summary>
    public ulong UploadLimit { get; init; }
}

/// <summary>Something the core reported.</summary>
public abstract record CoreEvent
{
    public sealed record PeerFound(Peer Peer) : CoreEvent;
    public sealed record PeerLost(string PeerId) : CoreEvent;
    public sealed record Offer(IncomingOffer Value) : CoreEvent;
    public sealed record ProgressMade(Progress Value) : CoreEvent;
    public sealed record Finished(string TransferId, Direction Direction, TransferOutcome Outcome) : CoreEvent;
    public sealed record PairRequested(PairRequest Request) : CoreEvent;
    public sealed record Paired(Peer Peer) : CoreEvent;
    /// <summary>A paired device forgot this one, so the core forgot it too.</summary>
    public sealed record Unpaired(string PeerId) : CoreEvent;
}
