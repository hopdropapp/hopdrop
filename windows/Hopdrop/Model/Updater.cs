using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Hopdrop.Model;

/// <summary>
/// Updates from the project's GitHub releases. Each platform has its own tags,
/// so only windows-v* releases count. The installer for this PC's architecture
/// is downloaded, checked against the SHA-256 GitHub records for it, and run
/// silently; it asks for administrator rights once (it installs for everyone and
/// sets the firewall rule), replaces Hopdrop and opens it again.
/// </summary>
public static class Updater
{
    private const string Releases = "https://api.github.com/repos/hopdropapp/hopdrop/releases?per_page=30";
    private const string TagPrefix = "windows-v";

    /// <summary>A newer release, and its installer for this PC.</summary>
    public sealed record Release(string Version, string Page, string Notes, string Installer, string Name, long Size, string Sha256);

    /// <summary>This build's version, such as "0.1.0" or "0.2.0-beta.1".</summary>
    public static string Current { get; } = ReadVersion();

    /// <summary>Installed by the installer, which can be run again to update. Not a build run from the source tree.</summary>
    public static bool Installed { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    private static string Arch => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    private static readonly HttpClient Http = MakeClient();

    private static HttpClient MakeClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        // GitHub asks for a User-Agent; a generic one, nothing about this PC.
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Hopdrop-Windows-Updater");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    /// <summary>The newest windows-v* release, if it is newer than this build and has an installer for this PC.</summary>
    public static async Task<Release?> CheckAsync(CancellationToken cancel = default)
    {
        using var stream = await Http.GetStreamAsync(Releases, cancel);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancel);
        Release? best = null;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith(TagPrefix, StringComparison.Ordinal)) continue;
            if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()) continue;
            var version = tag[TagPrefix.Length..];
            if (Compare(version, Current) <= 0 || (best is not null && Compare(version, best.Version) <= 0)) continue;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (!name.EndsWith($"-{Arch}-setup.exe", StringComparison.OrdinalIgnoreCase)) continue;
                var digest = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                // Without a checksum there is nothing to check the download against: skip it.
                if (!digest.StartsWith("sha256:", StringComparison.Ordinal)) break;
                best = new Release(version, r.GetProperty("html_url").GetString() ?? "",
                    r.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "",
                    a.GetProperty("browser_download_url").GetString() ?? "", name, a.GetProperty("size").GetInt64(), digest[7..]);
                break;
            }
        }
        return best;
    }

    /// <summary>Downloads the installer to a temporary folder and checks it. Returns its path.</summary>
    public static async Task<string> DownloadAsync(Release release, IProgress<double> progress, CancellationToken cancel = default)
    {
        var dir = Path.Combine(Path.GetTempPath(), "Hopdrop-update");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, release.Name);
        using (var response = await Http.GetAsync(release.Installer, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            response.EnsureSuccessStatusCode();
            await using var from = await response.Content.ReadAsStreamAsync(cancel);
            await using var to = File.Create(path);
            var buffer = new byte[256 * 1024];
            long done = 0;
            int n;
            while ((n = await from.ReadAsync(buffer, cancel)) > 0)
            {
                await to.WriteAsync(buffer.AsMemory(0, n), cancel);
                done += n;
                progress.Report(release.Size > 0 ? Math.Min(1, (double)done / release.Size) : 0);
            }
        }
        string hash;
        await using (var file = File.OpenRead(path))
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancel));
        if (!hash.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(path);
            throw new InvalidDataException($"checksum mismatch: {hash}");
        }
        return path;
    }

    /// <summary>
    /// Runs the installer silently. Windows asks for administrator rights first;
    /// false when that was turned down. The installer stops Hopdrop and opens it again.
    /// </summary>
    public static bool Install(string installer)
    {
        try
        {
            Process.Start(new ProcessStartInfo(installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART /SP-") { UseShellExecute = true });
            return true;
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            return false; // ERROR_CANCELLED: the administrator prompt was declined.
        }
    }

    /// <summary>Semantic version order: 1.2.10 after 1.2.9, and 1.0.0-beta before 1.0.0.</summary>
    public static int Compare(string a, string b)
    {
        static (int[] Core, string[] Pre) Parse(string v)
        {
            var dash = v.IndexOf('-');
            var core = (dash < 0 ? v : v[..dash]).Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
            var pre = dash < 0 ? [] : v[(dash + 1)..].Split('.');
            return (core, pre);
        }
        var (ca, pa) = Parse(a);
        var (cb, pb) = Parse(b);
        for (int i = 0; i < Math.Max(ca.Length, cb.Length); i++)
        {
            var c = (i < ca.Length ? ca[i] : 0).CompareTo(i < cb.Length ? cb[i] : 0);
            if (c != 0) return c;
        }
        if (pa.Length == 0 || pb.Length == 0) return pb.Length.CompareTo(pa.Length);
        for (int i = 0; i < Math.Min(pa.Length, pb.Length); i++)
        {
            var na = int.TryParse(pa[i], out var x);
            var nb = int.TryParse(pb[i], out var y);
            var c = na && nb ? x.CompareTo(y) : na ? -1 : nb ? 1 : string.CompareOrdinal(pa[i], pb[i]);
            if (c != 0) return c;
        }
        return pa.Length.CompareTo(pb.Length);
    }

    private static string ReadVersion()
    {
        var v = typeof(Updater).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(Updater).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        var plus = v.IndexOf('+');
        return plus < 0 ? v : v[..plus];
    }
}
