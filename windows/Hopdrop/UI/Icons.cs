using Hopdrop.Model;

namespace Hopdrop.UI;

/// <summary>Icon paths from the design, in a 24 × 24 box.</summary>
public static class Icons
{
    public const string Phone = "M9.5 2.5h5A2.5 2.5 0 0 1 17 5v14a2.5 2.5 0 0 1-2.5 2.5h-5A2.5 2.5 0 0 1 7 19V5a2.5 2.5 0 0 1 2.5-2.5zM11 18.5h2";
    public const string Desktop = "M4.5 4h15A1.5 1.5 0 0 1 21 5.5v9a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 14.5v-9A1.5 1.5 0 0 1 4.5 4zM9 20h6M12 16v4";
    public const string Tablet = "M7 3h10a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2zM11 18h2";
    public const string Mini = "M7 7h10a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2zM9 17v2h6v-2";
    public const string Laptop = "M5.5 5h13A1.5 1.5 0 0 1 20 6.5V16H4V6.5A1.5 1.5 0 0 1 5.5 5zM2 19h20";

    public const string Search = "M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM20 20l-4-4";
    public const string History = "M3.5 12a8.5 8.5 0 1 0 2.5-6M3.5 4v4h4M12 7.5V12l3 2";
    public const string Gear = "M9.87 5.02 L10.44 2.12 L13.56 2.12 L14.13 5.02 L15.43 5.55 L17.88 3.91 L20.09 6.12 L18.45 8.57 L18.98 9.87 L21.88 10.44 L21.88 13.56 L18.98 14.13 L18.45 15.43 L20.09 17.88 L17.88 20.09 L15.43 18.45 L14.13 18.98 L13.56 21.88 L10.44 21.88 L9.87 18.98 L8.57 18.45 L6.12 20.09 L3.91 17.88 L5.55 15.43 L5.02 14.13 L2.12 13.56 L2.12 10.44 L5.02 9.87 L5.55 8.57 L3.91 6.12 L6.12 3.91 L8.57 5.55Z M12 8.8a3.2 3.2 0 1 0 0 6.4a3.2 3.2 0 1 0 0-6.4z";
    public const string More = "M5.5 12h.01M12 12h.01M18.5 12h.01";
    public const string Moon = "M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5z";
    public const string Sun = "M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8zM12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.3 5.3l1.4 1.4M17.3 17.3l1.4 1.4M5.3 18.7l1.4-1.4M17.3 6.7l1.4-1.4";
    public const string Home = "M3.5 11.2 12 4l8.5 7.2M6 9.5v10h4.5v-5.5h3v5.5H18v-10";
    public const string Plus = "M12 5v14M5 12h14";
    public const string Cloud = "M7 18h10a4 4 0 0 0 .6-7.96A6 6 0 0 0 6.1 9.2 4.4 4.4 0 0 0 7 18z";
    public const string Pin = "M9 4h6l-1 5 3 3v2H7v-2l3-3zM12 14v6";
    public const string Folder = "M3 6.5A1.5 1.5 0 0 1 4.5 5h4.2l2 2h8.8A1.5 1.5 0 0 1 21 8.5v9a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 17.5z";
    public const string Chevron = "M6 9l6 6 6-6";
    public const string Globe = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18M3.5 9h17M3.5 15h17M12 3c-2.6 2.6-3.8 5.6-3.8 9s1.2 6.4 3.8 9M12 3c2.6 2.6 3.8 5.6 3.8 9s-1.2 6.4-3.8 9";
    public const string Trash = "M4 7h16M9.5 7V4.5h5V7M6.5 7l1 13h9l1-13M10 11v5.5M14 11v5.5";
    public const string Power = "M12 3.5v7.5M7 6.3A7.5 7.5 0 1 0 17 6.3";

    public const string SecAppearance = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 3v18";
    public const string SecGeneral = "M4 7h10M18 7h2M4 17h4M12 17h8M16 5v4M10 15v4";
    public const string SecNetwork = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM3 12h18M12 3c2.5 2.6 3.7 5.6 3.7 9s-1.2 6.4-3.7 9c-2.5-2.6-3.7-5.6-3.7-9S9.5 5.6 12 3z";
    public const string SecTransfer = "M7 20V5M3.5 8.5 7 5l3.5 3.5M17 4v15M13.5 15.5 17 19l3.5-3.5";
    public const string SecAbout = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 11v6M12 7.5v.5";
    /// <summary>A laptop and a phone, like macOS's laptopcomputer.and.iphone.</summary>
    public const string SecDevices = "M3.5 6.5A1.5 1.5 0 0 1 5 5h10a1.5 1.5 0 0 1 1.5 1.5V9M3.5 6.5V15h9M1.5 18h11M17 10h4a1 1 0 0 1 1 1v8a1 1 0 0 1-1 1h-4a1 1 0 0 1-1-1v-8a1 1 0 0 1 1-1zM18.5 17.5h1";

    public static string Of(DeviceIcon i) => i switch
    {
        DeviceIcon.Phone => Phone,
        DeviceIcon.Tablet => Tablet,
        DeviceIcon.Desktop => Desktop,
        DeviceIcon.Mini => Mini,
        _ => Laptop,
    };
}
