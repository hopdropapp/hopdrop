using System.Globalization;
using System.Text.Json.Serialization;

namespace Hopdrop.Model;

/// <summary>How a device is reached right now.</summary>
public enum Reach { Lan, Direct, Relay, Offline }

public static class ReachExt
{
    public static string Label(this Reach r) => r switch
    {
        Reach.Lan => L.T("LAN"),
        Reach.Direct => L.T("Direct"),
        Reach.Relay => L.T("Relay"),
        _ => L.T("Offline"),
    };

    public static string Route(this Reach r) => r switch
    {
        Reach.Lan => L.T("LAN"),
        Reach.Direct => L.T("Direct"),
        Reach.Relay => L.T("Relay"),
        _ => L.T("Offline"),
    };
}

public enum DeviceIcon { Phone, Tablet, Laptop, Desktop, Mini }

public enum Ring { Near, Far }

/// <summary>A device Hopdrop knows about.</summary>
public sealed record Device
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public DeviceIcon Icon { get; init; }
    public Ring Ring { get; init; }
    /// <summary>Position on the ring in degrees, 0 = right, 90 = bottom.</summary>
    public double Angle { get; init; }
    /// <summary>What it is, or where: "iPhone", "Office", "Behind 2 NATs".</summary>
    public string Kind { get; init; } = "";
    public Reach Reach { get; init; }
    public bool Paired { get; init; }
    public bool LocalSend { get; init; }
    /// <summary>Someone else's device that happens to be on the network.</summary>
    public bool Stranger { get; init; }
    public bool Recent { get; init; }
    /// <summary>Devices of one person are grouped on a crowded ring.</summary>
    public string? Owner { get; init; }
}

/// <summary>Files or a piece of text waiting to be sent: in the pocket, or on the shelf.</summary>
public sealed record Batch
{
    public enum Kinds { Files, Text }

    public required string Id { get; init; }
    public Kinds Kind { get; init; } = Kinds.Files;
    public required string Name { get; init; }
    public int Files { get; init; } = 1;
    public long Bytes { get; init; }
    /// <summary>Up to three file types, for the fanned cards.</summary>
    public List<string> Exts { get; init; } = ["", "", ""];
    public string? Text { get; init; }
    public List<string> Paths { get; init; } = [];
    /// <summary>Devices this batch went to.</summary>
    public List<string> SentTo { get; init; } = [];
    public string? Note { get; init; }

    public bool IsText => Kind == Kinds.Text;

    public string Meta => Note ?? (IsText
        ? L.F("%lld characters · text", Text?.Length ?? 0)
        : L.F("%lld files · %@", Files, Format.Bytes(Bytes)));

    public string Size => IsText ? L.T("text") : Format.Bytes(Bytes);

    public string Ext(int i) => i < Exts.Count ? Exts[i] : "";
}

/// <summary>Something flying to or from a device.</summary>
public sealed record Flight
{
    public required string Id { get; init; }
    public required string DeviceId { get; init; }
    public bool Outgoing { get; init; }
    public required string Title { get; init; }
    public string Meta { get; set; } = "";
    public Batch? Batch { get; set; }
    /// <summary>0…100.</summary>
    public double Progress { get; set; }
    public Reach Reach { get; set; }
    public bool Paused { get; set; }
    public bool Done
    {
        get => _done;
        set
        {
            if (value && !_done) DoneAt = DateTime.Now;
            _done = value;
        }
    }
    private bool _done;
    /// <summary>When it finished, landed or not.</summary>
    public DateTime? DoneAt { get; private set; }
    /// <summary>Set when it ended without landing.</summary>
    public string? Failure { get; set; }
    /// <summary>Demo: ticks left until the other side accepts. Live: 1 while waiting.</summary>
    public int Asking { get; set; }
    public string? Folder { get; set; }
    public int Ticks { get; set; }
    /// <summary>Live speed in bytes per second.</summary>
    public double? Rate { get; set; }

    public bool Flowing => !Done && !Paused && Asking == 0;

    /// <summary>A short word for how it ended badly: Declined, Cancelled or Failed.</summary>
    public string? FailureTitle => Failure switch
    {
        null => null,
        "Declined" or "Cancelled" or "Failed" => L.T(Failure),
        _ => L.T("Failed"),
    };

    /// <summary>The reason, when it is more than the title.</summary>
    public string? FailureDetail => Failure is null or "Declined" or "Cancelled" or "Failed" ? null : L.T(Failure);
}

/// <summary>One record in History.</summary>
public sealed record HistoryEntry
{
    public required string Id { get; init; }
    public bool Outgoing { get; init; }
    public bool IsText { get; init; }
    public required string Title { get; init; }
    public string? Text { get; init; }
    public required string DeviceName { get; init; }
    public string Detail { get; init; } = "";
    public string? Folder { get; init; }
    public string How { get; init; } = "";
    public DateTime Date { get; init; }
    /// <summary>Files on disk, for Open and Show in File Explorer.</summary>
    public List<string> Paths { get; init; } = [];
}

/// <summary>Someone asking to send you something.</summary>
public sealed record Knock
{
    public sealed record Item(string Name, string Detail);

    public required string Id { get; init; }
    public required string DeviceName { get; init; }
    public string? Owner { get; init; }
    public DeviceIcon Icon { get; init; }
    public List<Item> Items { get; init; } = [];
    public string Summary { get; init; } = "";
    public string? SafetyNumber { get; init; }
    public List<string> Texts { get; init; } = [];
}

/// <summary>What the card beside the orbit shows.</summary>
public enum Lane { Log, History, Crowd, Me, Invite, Incoming, Detail }

/// <summary>A question asked before something is removed.</summary>
public abstract record Confirmation
{
    public sealed record PocketItem(string Name) : Confirmation;
    public sealed record ShelfItem(string Id, string Name) : Confirmation;
    public sealed record ShelfAll(int Count) : Confirmation;
    public sealed record HistoryItem(string Id, string Name, bool IsText) : Confirmation;
    public sealed record HistoryAll(int Count) : Confirmation;
    public sealed record ForgetDevice(string Id, string Name) : Confirmation;
    /// <summary>The batch already went to this device: send a second copy?</summary>
    public sealed record SendAgain(string DeviceId, string DeviceName, string BatchId, string BatchName) : Confirmation;
    /// <summary>Restart now in the language just picked.</summary>
    public sealed record Relaunch(string Language) : Confirmation;

    /// <summary>Removes or forgets something, so the dialog warns; sending again doesn't.</summary>
    public bool Destructive => this is not (SendAgain or Relaunch);

    private static string Bare(string n) => n.Trim('“', '”');

    public string Title => this switch
    {
        PocketItem p => L.F("Remove “%@” from your pocket?", Bare(p.Name)),
        ShelfItem s => L.F("Remove “%@” from the shelf?", Bare(s.Name)),
        ShelfAll => L.T("Clear the shelf?"),
        HistoryItem h => L.F("Remove “%@” from history?", Bare(h.Name)),
        HistoryAll => L.T("Clear all history?"),
        ForgetDevice f => L.F("Forget %@?", f.Name),
        SendAgain a => L.F("Send “%@” to %@ again?", Bare(a.BatchName), a.DeviceName),
        Relaunch r => L.F("Restart in %@?", r.Language),
        _ => "",
    };

    public string Body => this switch
    {
        PocketItem or ShelfItem => L.T("Anything already sent keeps going. You can still find it in History."),
        ShelfAll s => L.F("%lld batches will be removed. Transfers keep going and History keeps them.", s.Count),
        HistoryItem h => h.IsText ? L.T("Only the record goes. This can’t be undone.")
            : L.T("Only the record goes. The file stays where it was saved. This can’t be undone."),
        HistoryAll h => L.F("%lld records will be removed. Received files stay where they are. This can’t be undone.", h.Count),
        ForgetDevice => L.T("It will have to ask before sending, and you’ll need a new code to reach it from afar. Pair again any time."),
        SendAgain => L.T("It already went there. Sending again makes a second copy on their side."),
        Relaunch => L.T("Hopdrop opens again right away. Anything in flight stops and can be sent again."),
        _ => "",
    };

    public string Action => this switch
    {
        PocketItem or ShelfItem or HistoryItem => L.T("Remove"),
        ShelfAll => L.T("Clear shelf"),
        HistoryAll => L.T("Clear history"),
        SendAgain => L.T("Send again"),
        Relaunch => L.T("Restart"),
        _ => L.T("Forget"),
    };
}

public static class Format
{
    public static string Bytes(long n)
    {
        // Decimal units, like File Explorer's transfer dialogs and the design.
        if (n < 1000) return L.F("%lld bytes", n);
        string[] units = ["KB", "MB", "GB", "TB"];
        double v = n;
        int i = -1;
        while (v >= 1000 && i < units.Length - 1) { v /= 1000; i++; }
        var digits = v >= 100 || i == 0 ? "0" : "0.#";
        return v.ToString(digits, L.Culture) + " " + units[i];
    }

    public static string Rate(double bytesPerSecond) => Bytes((long)bytesPerSecond) + "/s";

    /// <summary>"2 min", "1 h", "Yesterday", "Mon", "Nov 28".</summary>
    public static string When(DateTime date, DateTime? nowOrNull = null)
    {
        var now = nowOrNull ?? DateTime.Now;
        var s = (now - date).TotalSeconds;
        if (s < 60) return L.T("now");
        if (s < 3600) return L.F("%lld min", (int)(s / 60));
        if (date.Date == now.Date) return L.F("%lld h", (int)(s / 3600));
        if (date.Date == now.Date.AddDays(-1)) return L.T("Yesterday");
        if (s < 6 * 86400) return date.ToString("ddd", L.Culture);
        return date.ToString(L.Code switch
        {
            "en" => "MMM d",
            "zh-Hans" or "zh-Hant" or "ja" => "M月d日",
            "de" => "d. MMM",
            _ => "d MMM",
        }, L.Culture);
    }
}

/// <summary>Where things go when there are more devices than seats.</summary>
public sealed class CrowdLayout
{
    public sealed record Group(string Owner, List<string> Ids, Ring Ring, double Angle);

    /// <summary>Seated single devices, with their ring and angle set.</summary>
    public List<Device> Seated { get; } = [];
    public List<Group> Groups { get; } = [];
    /// <summary>Online devices without a seat.</summary>
    public List<string> Rest { get; set; } = [];
    public List<string> Offline { get; set; } = [];

    public static readonly double[] NearSlots = [-145, -35, 35, 145];
    public static readonly double[] FarSlots = [-128, -52, -12, 28, 152, 192];
    public const double MoreAngle = 58;
    public const double OffAngle = 122;
    public const double AddAngle = 90;
}

/// <summary>One row of the Ctrl+K list.</summary>
public sealed record CommandResult(int Index, string Label, string Detail, string Kind, Action Run);
