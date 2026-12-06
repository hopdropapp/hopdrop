using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Hopdrop.Model;

/// <summary>
/// What Hopdrop adds to Windows for the current user: "Send with Hopdrop" on
/// files and folders in File Explorer, and the hopdrop:// link scheme that
/// invite links open.
/// </summary>
public static class ShellIntegration
{
    private const string Verb = "Hopdrop";

    /// <summary>Points the link scheme at this exe, and adds or removes the Explorer verb.</summary>
    public static void Apply(bool explorerMenu)
    {
        if (Environment.ProcessPath is not { } exe) return;
        try
        {
            using (var proto = Registry.CurrentUser.CreateSubKey(@"Software\Classes\hopdrop"))
            {
                proto.SetValue("", "URL:Hopdrop link");
                proto.SetValue("URL Protocol", "");
                using var icon = proto.CreateSubKey("DefaultIcon");
                icon.SetValue("", $"\"{exe}\",0");
                using var cmd = proto.CreateSubKey(@"shell\open\command");
                cmd.SetValue("", $"\"{exe}\" --open \"%1\"");
            }
            foreach (var target in new[] { "*", "Directory" })
            {
                var path = $@"Software\Classes\{target}\shell\{Verb}";
                if (explorerMenu)
                {
                    using var key = Registry.CurrentUser.CreateSubKey(path);
                    key.SetValue("MUIVerb", L.T("Send with Hopdrop"));
                    key.SetValue("Icon", $"\"{exe}\",0");
                    // One process per selected item; they all hand over to the running Hopdrop.
                    key.SetValue("MultiSelectModel", "Player");
                    using var cmd = key.CreateSubKey("command");
                    cmd.SetValue("", $"\"{exe}\" --send \"%1\"");
                }
                else
                {
                    Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
                }
            }
        }
        catch (Exception e)
        {
            Hopdrop.Model.Log.Write($"shell integration: {e.Message}");
        }
    }

    /// <summary>What a launch asked for.</summary>
    public sealed record Request(List<string> Send, string? Open, bool Background);

    /// <summary>Reads --send &lt;path&gt; (any number), --open &lt;link&gt; and --background.</summary>
    public static Request Parse(IReadOnlyList<string> args)
    {
        var send = new List<string>();
        string? open = null;
        var background = false;
        for (int i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--send" when i + 1 < args.Count:
                    send.Add(args[++i]);
                    break;
                case "--open" when i + 1 < args.Count:
                    open = args[++i];
                    break;
                case "--background":
                    background = true;
                    break;
                default:
                    if (args[i].StartsWith("hopdrop://", StringComparison.OrdinalIgnoreCase)) open = args[i];
                    break;
            }
        }
        return new Request(send, open, background);
    }

    /// <summary>Splits a command line the way Windows does.</summary>
    public static List<string> Split(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return [];
        var p = CommandLineToArgvW(commandLine, out var n);
        if (p == IntPtr.Zero) return [];
        try
        {
            var list = new List<string>(n);
            for (int i = 0; i < n; i++) list.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, i * IntPtr.Size)) ?? "");
            return list;
        }
        finally
        {
            LocalFree(p);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgvW(string cmdLine, out int numArgs);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);
}
