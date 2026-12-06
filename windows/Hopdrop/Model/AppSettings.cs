using System.Text.Json;
using System.Text.Json.Serialization;
using Hopdrop.Core;
using Hopdrop.Theming;

namespace Hopdrop.Model;

public enum CongestionControl { Bbr, Cubic, Brutal }

public enum ReachMode { Everywhere, LocalOnly }

/// <summary>Who can see this PC.</summary>
public enum DeviceVisibility { Everyone, MyDevices, Hidden }

public static class SettingLabels
{
    public static string Label(this CongestionControl c) => c switch
    {
        CongestionControl.Bbr => "BBR",
        CongestionControl.Cubic => "Cubic",
        _ => "Brutal",
    };

    public static string Summary(this CongestionControl c) => c switch
    {
        CongestionControl.Bbr => L.T("Fast and fair. Recommended."),
        CongestionControl.Cubic => L.T("Gentle. For old routers."),
        _ => L.T("Fixed rate, ignores loss. Can slow others."),
    };

    public static string Label(this DeviceVisibility v) => v switch
    {
        DeviceVisibility.Everyone => L.T("Visible to everyone"),
        DeviceVisibility.MyDevices => L.T("Paired devices only"),
        _ => L.T("Hidden"),
    };

    public static string Summary(this DeviceVisibility v) => v switch
    {
        DeviceVisibility.Everyone => L.T("Anyone nearby can send to you"),
        DeviceVisibility.MyDevices => L.T("Only your paired devices see you"),
        _ => L.T("No one can find this PC"),
    };
}

/// <summary>A folder received files can go to, remembered across launches.</summary>
public sealed record SavedFolder(string Path)
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The path under the user folder, like "Downloads" or "Pictures\Lina wedding".</summary>
    [JsonIgnore]
    public string Label
    {
        get
        {
            var p = System.IO.Path.GetFullPath(Path).TrimEnd('\\');
            if (p.StartsWith(Home, StringComparison.OrdinalIgnoreCase))
            {
                var rest = p[Home.Length..].Trim('\\');
                return rest.Length == 0 ? L.T("Home") : rest;
            }
            return System.IO.Path.GetFileName(p) is { Length: > 0 } n ? n : p;
        }
    }

    public static SavedFolder Downloads => new(Platform.DownloadsFolder);
}

/// <summary>
/// Everything on the back of the window, and the look, kept across launches
/// in %LOCALAPPDATA%\Hopdrop\settings.json.
/// </summary>
public sealed class AppSettings
{
    // Look
    public ThemeStyle Style { get; set; } = ThemeStyle.Hop;
    public AppearanceChoice Appearance { get; set; } = AppearanceChoice.Auto;
    public SurfaceMaterial Material { get; set; } = SurfaceMaterial.Solid;
    /// <summary>Glass transparency, 0…100.</summary>
    public double GlassTransparency { get; set; } = 50;
    /// <summary>Glass blur, 0…40 px.</summary>
    public double GlassBlur { get; set; } = 20;

    // General
    /// <summary>A language code, or null to follow Windows.</summary>
    public string? Language { get; set; }
    /// <summary>The folder received files start in; null means the last one used.</summary>
    public string? SaveTo { get; set; }
    public List<SavedFolder> Folders { get; set; } = [SavedFolder.Downloads];
    public bool StartWithWindows { get; set; }
    public bool ExplorerMenu { get; set; } = true;
    public bool AutoAcceptPaired { get; set; } = true;
    public bool TrayIcon { get; set; } = true;

    // Network
    public ReachMode Reach { get; set; } = ReachMode.Everywhere;
    public bool RelayFallback { get; set; } = true;
    /// <summary>Relays of your own ("https://relay.example.com"); empty for n0's public ones.</summary>
    public List<string> RelayUrls { get; set; } = [];
    public bool BypassVpn { get; set; } = true;
    public bool PortMapping { get; set; } = true;
    public bool LocalSend { get; set; } = true;
    public DeviceVisibility Visibility { get; set; } = DeviceVisibility.Everyone;

    // Transfer
    public CongestionControl Congestion { get; set; } = CongestionControl.Bbr;
    public bool CircuitBreaker { get; set; } = true;
    /// <summary>Upload limit in MB/s; 100 means no limit.</summary>
    public double UploadLimit { get; set; } = 80;

    // Sound
    public Hopdrop.UI.SoundLevel Sounds { get; set; } = Hopdrop.UI.SoundLevel.KeyMoments;
    /// <summary>0…100.</summary>
    public double SoundVolume { get; set; } = 60;

    /// <summary>Shown the "still running in the tray" note once.</summary>
    public bool TrayTold { get; set; }
    /// <summary>Check for, and download, new versions on their own (Settings › About).</summary>
    public bool AutoUpdate { get; set; } = true;
    /// <summary>The newest version the user was told is ready, so it's said once.</summary>
    public string? UpdateNoticed { get; set; }
    /// <summary>Plays the design's scenario instead of running the core (Settings › About › Developer).</summary>
    public bool Demo { get; set; }

    [JsonIgnore]
    public SavedFolder DefaultFolder =>
        (SaveTo is not null ? Folders.FirstOrDefault(f => f.Path == SaveTo) : null) ?? Folders.FirstOrDefault() ?? SavedFolder.Downloads;

    [JsonIgnore]
    public string LanguageName =>
        L.NameOf(Language);

    [JsonIgnore]
    public string UploadText => UploadLimit >= 100 ? L.T("No limit") : $"{(int)UploadLimit} MB/s";

    /// <summary>Puts a folder first in the recent list.</summary>
    public void Remember(SavedFolder f) =>
        Folders = [f, .. Folders.Where(x => !x.Path.Equals(f.Path, StringComparison.OrdinalIgnoreCase)).Take(4)];

    /// <summary>Drops a folder from the recent list. The folder itself is untouched.</summary>
    public void Forget(SavedFolder f)
    {
        var left = Folders.Where(x => x.Path != f.Path).ToList();
        Folders = left.Count == 0 ? [SavedFolder.Downloads] : left;
        if (SaveTo == f.Path) SaveTo = null;
    }

    /// <summary>The settings the core runs with.</summary>
    [JsonIgnore]
    public NetworkSettings Core => new()
    {
        Visibility = Visibility switch
        {
            DeviceVisibility.Everyone => CoreVisibility.Everyone,
            DeviceVisibility.MyDevices => CoreVisibility.MyDevices,
            _ => CoreVisibility.Hidden,
        },
        LocalOnly = Reach == ReachMode.LocalOnly,
        RelayFallback = RelayFallback,
        RelayUrls = RelayUrls.ToList(),
        BypassVpn = BypassVpn,
        PortMapping = PortMapping,
        LocalSend = LocalSend,
        Congestion = Congestion switch
        {
            CongestionControl.Bbr => Hopdrop.Core.Congestion.Bbr,
            CongestionControl.Cubic => Hopdrop.Core.Congestion.Cubic,
            _ => Hopdrop.Core.Congestion.Brutal,
        },
        CircuitBreaker = CircuitBreaker,
        UploadLimit = UploadLimit >= 100 ? 0 : (ulong)(UploadLimit * 1_000_000),
    };

    // ---- persistence ----

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static string FilePath => System.IO.Path.Combine(Platform.DataFolder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (Exception e)
        {
            Hopdrop.Model.Log.Write($"settings unreadable, starting fresh: {e.Message}");
        }
        return new();
    }

    private CancellationTokenSource? _pending;

    /// <summary>Saves a moment later, so a dragged slider writes once.</summary>
    public void Save()
    {
        _pending?.Cancel();
        var cts = _pending = new CancellationTokenSource();
        var text = JsonSerializer.Serialize(this, Options);
        _ = Task.Delay(300, cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            try
            {
                Directory.CreateDirectory(Platform.DataFolder);
                File.WriteAllText(FilePath, text);
            }
            catch (Exception e)
            {
                Hopdrop.Model.Log.Write($"could not save settings: {e.Message}");
            }
        }, TaskScheduler.Default);
    }
}
