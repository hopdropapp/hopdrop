using System.Globalization;
using System.Text.Json.Serialization;

namespace Hopdrop.Model;

/// <summary>How a device is reached right now.</summary>
public enum Reach { Lan, Direct, Relay, Offline }

public static class ReachExt
{
    public static string Label(this Reach r) => r switch
    {
        Reach.Lan => "Wi-Fi",
        Reach.Direct => "Direct",
        Reach.Relay => "Relay",
        _ => "Offline",
    };

    public static string Route(this Reach r) => r switch
    {
        Reach.Lan => "LAN",
        Reach.Direct => "Direct",
        Reach.Relay => "Relay",
        _ => "Offline",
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
        ? $"{Text?.Length ?? 0} characters · text"
        : $"{Files.ToString("N0", CultureInfo.InvariantCulture)} {(Files == 1 ? "file" : "files")} · {Format.Bytes(Bytes)}");

    public string Size => IsText ? "text" : Format.Bytes(Bytes);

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
    public bool Done { get; set; }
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
        "Declined" or "Cancelled" => Failure,
        _ => "Failed",
    };

    /// <summary>The reason, when it is more than the title.</summary>
    public string? FailureDetail => Failure is null || Failure == FailureTitle ? null : Failure;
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
    public sealed record ShelfItem(string Id, string Name) : Confirmation;
    public sealed record ShelfAll(int Count) : Confirmation;
    public sealed record HistoryItem(string Id, string Name, bool IsText) : Confirmation;
    public sealed record HistoryAll(int Count) : Confirmation;
    public sealed record ForgetDevice(string Id, string Name) : Confirmation;
    /// <summary>The batch already went to this device: send a second copy?</summary>
    public sealed record SendAgain(string DeviceId, string DeviceName, string BatchId, string BatchName) : Confirmation;

    /// <summary>Removes or forgets something, so the dialog warns; sending again doesn't.</summary>
    public bool Destructive => this is not SendAgain;

    private static string Q(string n) => "“" + n.Trim('“', '”') + "”";

    public string Title => this switch
    {
        ShelfItem s => $"Remove {Q(s.Name)} from the shelf?",
        ShelfAll => "Clear the shelf?",
        HistoryItem h => $"Remove {Q(h.Name)} from history?",
        HistoryAll => "Clear all history?",
        ForgetDevice f => $"Forget {f.Name}?",
        SendAgain a => $"Send {Q(a.BatchName)} to {a.DeviceName} again?",
        _ => "",
    };

    public string Body => this switch
    {
        ShelfItem => "Anything already sent keeps going. You can still find it in History.",
        ShelfAll s => $"{(s.Count == 1 ? "1 batch" : $"{s.Count} batches")} will be removed. Transfers keep going and History keeps them.",
        HistoryItem h => h.IsText ? "Only the record goes. This can’t be undone."
            : "Only the record goes. The file stays where it was saved. This can’t be undone.",
        HistoryAll h => $"{(h.Count == 1 ? "1 record" : $"{h.Count} records")} will be removed. Received files stay where they are. This can’t be undone.",
        ForgetDevice => "It will have to ask before sending, and you’ll need a new code to reach it from afar. Pair again any time.",
        SendAgain => "It already went there. Sending again makes a second copy on their side.",
        _ => "",
    };

    public string Action => this switch
    {
        ShelfItem or HistoryItem => "Remove",
        ShelfAll => "Clear shelf",
        HistoryAll => "Clear history",
        SendAgain => "Send again",
        _ => "Forget",
    };
}

public static class Format
{
    public static string Bytes(long n)
    {
        // Decimal units, like File Explorer's transfer dialogs and the design.
        if (n < 1000) return $"{n} bytes";
        string[] units = ["KB", "MB", "GB", "TB"];
        double v = n;
        int i = -1;
        while (v >= 1000 && i < units.Length - 1) { v /= 1000; i++; }
        var digits = v >= 100 || i == 0 ? "0" : "0.#";
        return v.ToString(digits, CultureInfo.InvariantCulture) + " " + units[i];
    }

    public static string Rate(double bytesPerSecond) => Bytes((long)bytesPerSecond) + "/s";

    /// <summary>"2 min", "1 h", "Yesterday", "Mon", "Nov 28".</summary>
    public static string When(DateTime date, DateTime? nowOrNull = null)
    {
        var now = nowOrNull ?? DateTime.Now;
        var s = (now - date).TotalSeconds;
        if (s < 60) return "now";
        if (s < 3600) return $"{(int)(s / 60)} min";
        if (date.Date == now.Date) return $"{(int)(s / 3600)} h";
        if (date.Date == now.Date.AddDays(-1)) return "Yesterday";
        if (s < 6 * 86400) return date.ToString("ddd", CultureInfo.InvariantCulture);
        return date.ToString("MMM d", CultureInfo.InvariantCulture);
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
