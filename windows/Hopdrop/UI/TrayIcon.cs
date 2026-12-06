using System.Runtime.InteropServices;

namespace Hopdrop.UI;

/// <summary>
/// Hopdrop's icon in the notification area: click to open the window,
/// right-click for the menu (<see cref="TrayMenuWindow"/>). Messages arrive through a subclass of the main window.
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
}
