namespace Hopdrop.Model;

/// <summary>A small diagnostics log in the data folder (hopdrop.log), kept to about 1 MB.</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(Platform.DataFolder, "hopdrop.log");

    public static void Write(string message)
    {
        System.Diagnostics.Debug.WriteLine("hopdrop: " + message);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Platform.DataFolder);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 1_000_000) File.Move(FilePath, FilePath + ".old", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
