using System.Runtime.InteropServices;

namespace Hopdrop.UI;

/// <summary>One line of the tray menu: an action, a submenu, or a separator.</summary>
public sealed record TrayMenuItem(string Text, Action? Run = null, bool Enabled = true, bool Checked = false,
    IReadOnlyList<TrayMenuItem>? Submenu = null, bool Bold = false)
{
    public static readonly TrayMenuItem Separator = new("-");
}

/// <summary>
/// Hopdrop's icon in the notification area: click to open the window,
/// right-click for the menu. Messages arrive through a subclass of the main window.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private const int WM_APP_TRAY = 0x8000 + 17;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_CONTEXTMENU = 0x007B;
    private const int NIN_SELECT = 0x0400;
    private const int NIN_KEYSELECT = 0x0401;
    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_SHOWTIP = 0x80;

    private readonly IntPtr _hwnd;
    private readonly SubclassProc _proc;
    private readonly IntPtr _icon;
    private bool _added;
    private uint _taskbarCreated;

    /// <summary>Left click (or Enter): open the window.</summary>
    public event Action? Activated;
    /// <summary>Right click: the menu, at the cursor.</summary>
    public event Action<int, int>? MenuRequested;

    public TrayIcon(IntPtr hwnd, string iconPath)
    {
        _hwnd = hwnd;
        _icon = LoadImage(IntPtr.Zero, iconPath, 1 /* IMAGE_ICON */, GetSystemMetrics(49), GetSystemMetrics(50), 0x10 /* LR_LOADFROMFILE */);
        _proc = WndProc;
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        SetWindowSubclass(hwnd, _proc, 1, IntPtr.Zero);
    }

    public bool Visible
    {
        get => _added;
        set
        {
            if (value == _added) return;
            if (value) Add(); else Remove();
        }
    }

    public void SetTip(string tip)
    {
        if (!_added) return;
        var d = Data(NIF_TIP | NIF_SHOWTIP);
        d.szTip = tip.Length > 127 ? tip[..127] : tip;
        Shell_NotifyIcon(NIM_MODIFY, ref d);
    }

    private void Add()
    {
        var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        d.szTip = L.T("Hopdrop");
        _added = Shell_NotifyIcon(NIM_ADD, ref d);
        d.uVersion = 4;
        Shell_NotifyIcon(NIM_SETVERSION, ref d);
    }

    private void Remove()
    {
        var d = Data(0);
        Shell_NotifyIcon(NIM_DELETE, ref d);
        _added = false;
    }

    private NOTIFYICONDATA Data(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _hwnd,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = WM_APP_TRAY,
        hIcon = _icon,
        szTip = "",
        szInfo = "",
        szInfoTitle = "",
    };

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, IntPtr id, IntPtr data)
    {
        if (msg == WM_APP_TRAY)
        {
            // With NOTIFYICON_VERSION_4 the event is in the low word of lParam,
            // and the cursor position in wParam.
            var ev = (int)(lParam.ToInt64() & 0xFFFF);
            var x = (short)(wParam.ToInt64() & 0xFFFF);
            var y = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
            switch (ev)
            {
                case NIN_SELECT or NIN_KEYSELECT or WM_LBUTTONUP:
                    Activated?.Invoke();
                    break;
                // Version 4 sends WM_RBUTTONUP and then WM_CONTEXTMENU for one right-click;
                // answering both opened the menu twice, the second dismissing the first.
                // WM_CONTEXTMENU also comes from Shift+F10 and the menu key.
                case WM_CONTEXTMENU:
                    MenuRequested?.Invoke(x, y);
                    break;
            }
            return IntPtr.Zero;
        }
        if (msg == _taskbarCreated && _added)
        {
            // Explorer restarted: put the icon back.
            _added = false;
            Add();
        }
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>
    /// Shows the system's own context menu at (x, y), screen pixels, and runs what was
    /// picked. As on macOS, where the menu bar item's right-click menu is an NSMenu.
    /// <paramref name="dark"/> follows Hopdrop's appearance rather than Windows'.
    /// </summary>
    public void ShowMenu(IReadOnlyList<TrayMenuItem> items, int x, int y, bool dark)
    {
        // The menu's own message loop runs queued UI work too: never open a second one inside it.
        if (_menuOpen) return;
        _menuOpen = true;
        try { Track(items, x, y, dark); }
        finally { _menuOpen = false; }
    }

    private bool _menuOpen;

    private void Track(IReadOnlyList<TrayMenuItem> items, int x, int y, bool dark)
    {
        // Menus draw dark or light by the app's preferred mode (uxtheme #135, #136).
        try
        {
            SetPreferredAppMode(dark ? 2 /* ForceDark */ : 3 /* ForceLight */);
            FlushMenuThemes();
        }
        catch (EntryPointNotFoundException) { }

        var runs = new List<Action?>();
        IntPtr Build(IReadOnlyList<TrayMenuItem> list)
        {
            var menu = CreatePopupMenu();
            foreach (var item in list)
            {
                if (ReferenceEquals(item, TrayMenuItem.Separator))
                {
                    AppendMenu(menu, MF_SEPARATOR, UIntPtr.Zero, null);
                    continue;
                }
                var flags = MF_STRING | (item.Enabled ? 0u : MF_GRAYED) | (item.Checked ? MF_CHECKED : 0u);
                if (item.Submenu is { } sub)
                {
                    AppendMenu(menu, flags | MF_POPUP, (UIntPtr)(nuint)Build(sub), item.Text);
                    continue;
                }
                runs.Add(item.Run);
                AppendMenu(menu, flags, (UIntPtr)(uint)runs.Count, item.Text);
                if (item.Bold) SetMenuDefaultItem(menu, (uint)runs.Count, 0);
            }
            return menu;
        }
        var root = Build(items);
        try
        {
            // The owner must be in front, or the menu doesn't close when you click away.
            SetForegroundWindow(_hwnd);
            var picked = TrackPopupMenuEx(root, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY | TPM_BOTTOMALIGN | TPM_RIGHTALIGN, x, y, _hwnd, IntPtr.Zero);
            PostMessage(_hwnd, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero);
            if (picked > 0 && picked <= runs.Count) runs[(int)picked - 1]?.Invoke();
        }
        finally
        {
            // Destroying the top menu destroys its submenus too.
            DestroyMenu(root);
        }
    }

    public void Dispose()
    {
        Remove();
        RemoveWindowSubclass(_hwnd, _proc, 1);
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
    }

    // ---- interop ----

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, IntPtr id, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, nuint id, IntPtr data);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, nuint id);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImage(IntPtr hinst, string name, uint type, int cx, int cy, uint load);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    private const uint MF_STRING = 0, MF_GRAYED = 1, MF_CHECKED = 8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800;
    private const uint TPM_RIGHTBUTTON = 2, TPM_RIGHTALIGN = 8, TPM_BOTTOMALIGN = 0x20, TPM_NONOTIFY = 0x80, TPM_RETURNCMD = 0x100;

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW")]
    private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string? text);

    [DllImport("user32.dll")]
    private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPosition);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    // Undocumented but stable since Windows 10 1903: how the app's menus are themed.
    [DllImport("uxtheme.dll", EntryPoint = "#135")]
    private static extern int SetPreferredAppMode(int mode);

    [DllImport("uxtheme.dll", EntryPoint = "#136")]
    private static extern void FlushMenuThemes();
}
