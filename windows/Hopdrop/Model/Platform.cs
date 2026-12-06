using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Hopdrop.Model;

/// <summary>Windows things the store needs: folders, the clipboard, pickers and the shell.</summary>
public static class Platform
{
    /// <summary>The main window, for pickers.</summary>
    public static IntPtr Hwnd { get; set; }

    /// <summary>%LOCALAPPDATA%\Hopdrop, or Hopdrop-&lt;profile&gt; for a second test device (HOPDROP_PROFILE).</summary>
    public static string DataFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetEnvironmentVariable("HOPDROP_PROFILE") is { Length: > 0 } p ? $"Hopdrop-{p}" : "Hopdrop");

    public static string DownloadsFolder { get; } = KnownFolder(new Guid("374DE290-123F-4565-9164-39C4925E467B"))
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>The name in Settings › System › About, such as "Noah's Surface".</summary>
    public static string? FriendlyComputerName
    {
        get
        {
            try
            {
                return new Windows.Security.ExchangeActiveSyncProvisioning.EasClientDeviceInformation().FriendlyName is { Length: > 0 } f ? f : null;
            }
            catch { return null; }
        }
    }

    // ---- clipboard ----

    public abstract record Pasted
    {
        public sealed record Files(List<string> Paths) : Pasted;
        public sealed record Image(string Path) : Pasted;
        public sealed record Text(string Value) : Pasted;
        public sealed record Nothing : Pasted;
    }

    public static async Task<Pasted> ReadClipboardAsync()
    {
        try
        {
            var data = Clipboard.GetContent();
            if (data.Contains(StandardDataFormats.StorageItems))
            {
                var items = await data.GetStorageItemsAsync();
                var paths = items.Select(i => i.Path).Where(p => !string.IsNullOrEmpty(p)).ToList();
                if (paths.Count > 0) return new Pasted.Files(paths);
            }
            if (data.Contains(StandardDataFormats.Bitmap))
            {
                var stream = await data.GetBitmapAsync();
                using var src = await stream.OpenReadAsync();
                var dir = Path.Combine(DataFolder, "Pasted");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, $"Pasted image {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
                var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(src);
                var bitmap = await decoder.GetSoftwareBitmapAsync();
                var folder = await StorageFolder.GetFolderFromPathAsync(dir);
                var file = await folder.CreateFileAsync(Path.GetFileName(path), CreationCollisionOption.GenerateUniqueName);
                using (var outStream = await file.OpenAsync(FileAccessMode.ReadWrite))
                {
                    var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(
                        Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, outStream);
                    encoder.SetSoftwareBitmap(bitmap);
                    await encoder.FlushAsync();
                }
                return new Pasted.Image(file.Path);
            }
            if (data.Contains(StandardDataFormats.Text))
            {
                var t = (await data.GetTextAsync()).Trim();
                if (t.Length > 0) return new Pasted.Text(t);
            }
        }
        catch (Exception e)
        {
            Log.Write($"clipboard: {e.Message}");
        }
        return new Pasted.Nothing();
    }

    public static async Task<string?> ReadClipboardTextAsync()
    {
        try
        {
            var data = Clipboard.GetContent();
            if (!data.Contains(StandardDataFormats.Text)) return null;
            var t = (await data.GetTextAsync()).Trim();
            return t.Length > 0 ? t : null;
        }
        catch { return null; }
    }

    public static void CopyText(string text)
    {
        var p = new DataPackage();
        p.SetText(text);
        Clipboard.SetContent(p);
    }

    // ---- pickers ----

    public static async Task<List<string>> ChooseFilesAsync()
    {
        var picker = new FileOpenPicker { ViewMode = PickerViewMode.List };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, Hwnd);
        var files = await picker.PickMultipleFilesAsync();
        return files.Select(f => f.Path).ToList();
    }

    public static async Task<SavedFolder?> ChooseFolderAsync()
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, Hwnd);
        var folder = await picker.PickSingleFolderAsync();
        return folder is null ? null : new SavedFolder(folder.Path);
    }

    // ---- shell ----

    public static bool Open(IEnumerable<string> paths)
    {
        var any = false;
        foreach (var p in paths.Where(p => File.Exists(p) || Directory.Exists(p)))
        {
            try
            {
                Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
                any = true;
            }
            catch (Exception e) { Log.Write($"open {p}: {e.Message}"); }
        }
        return any;
    }

    /// <summary>Shows files selected in File Explorer.</summary>
    public static bool Reveal(IEnumerable<string> paths)
    {
        var p = paths.FirstOrDefault(p => File.Exists(p) || Directory.Exists(p));
        if (p is null) return false;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{p}\"") { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) { Log.Write($"open {url}: {e.Message}"); }
    }

    // ---- start with Windows ----

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool StartsWithWindows()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Hopdrop") is string v && Environment.ProcessPath is { } exe && v.Contains(exe, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static void SetStartWithWindows(bool on)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key is null) return;
            if (on && Environment.ProcessPath is { } exe) key.SetValue("Hopdrop", $"\"{exe}\" --background");
            else key.DeleteValue("Hopdrop", throwOnMissingValue: false);
        }
        catch (Exception e) { Log.Write($"run key: {e.Message}"); }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    private static string? KnownFolder(Guid id)
    {
        try
        {
            if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) != 0) return null;
            var s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }
        catch { return null; }
    }
}

/// <summary>How many files a set of paths holds, how big, and of which types.</summary>
public readonly struct FileStats
{
    public int Count { get; }
    public long Bytes { get; }
    public List<string> Exts { get; }
    public string Name { get; }

    public FileStats(IEnumerable<string> paths)
    {
        int count = 0;
        long bytes = 0;
        var exts = new List<string>();
        var list = paths.ToList();
        foreach (var p in list)
        {
            if (Directory.Exists(p))
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(p, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                    {
                        count++;
                        try { bytes += new FileInfo(f).Length; } catch { }
                        AddExt(exts, f);
                    }
                }
                catch { }
            }
            else if (File.Exists(p))
            {
                count++;
                try { bytes += new FileInfo(p).Length; } catch { }
                AddExt(exts, p);
            }
        }
        Count = Math.Max(count, list.Count == 0 ? 0 : 1);
        Bytes = bytes;
        while (exts.Count < 3) exts.Add("");
        Exts = exts.Take(3).ToList();
        Name = list.Count == 1 ? Path.GetFileName(list[0].TrimEnd('\\')) : L.F("%lld items", list.Count);
    }

    private static void AddExt(List<string> exts, string file)
    {
        if (exts.Count >= 3) return;
        var e = Path.GetExtension(file).TrimStart('.').ToUpperInvariant();
        if (e.Length == 0 || e.Length > 4 || exts.Contains(e)) return;
        exts.Add(e);
    }
}
