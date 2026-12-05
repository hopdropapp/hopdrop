// Style values from the Hopdrop design canvas (WinPrototype.dc.html, `looks()`).
// Copied as the design writes them, CSS strings and all, and parsed in Theme.cs.
// Keep in step with the design when it changes.

namespace Hopdrop.Theming;

using D = Dictionary<string, string>;

internal static class ThemeData
{
    public sealed record Look(D Common, D Light, D Dark);

    public static readonly Dictionary<ThemeStyle, Look> Looks = new()
    {
        [ThemeStyle.Hop] = new(
            new D
            {
                ["name"] = "Hop", ["tag"] = "Stickers on dotted paper · a bouncing ball", ["verb"] = "Hop", ["ing"] = "Hopping to",
                ["near"] = "Same network", ["far"] = "Anywhere", ["glyph"] = "ball",
                ["fw"] = "600", ["upper"] = "false", ["ringW"] = "1.5", ["ringDash"] = "6 8", ["bubRad"] = "50%", ["rad"] = "16",
                ["ctrl"] = "999", ["tilt"] = "-0.6", ["arcW"] = "3.5", ["arcDash"] = "0.5 9", ["logoA"] = "#FF9A50", ["logoB"] = "#EC4A15",
            },
            new D
            {
                ["desk"] = "#DAD6CE", ["win"] = "#FFFDF9", ["text"] = "#17181C", ["muted"] = "#5F6168", ["line"] = "#E8E3DA", ["card"] = "#FFFFFF", ["field"] = "#F7F4EE",
                ["accent"] = "#FF5A1F", ["onAccent"] = "#17181C", ["ink"] = "#C93F0B", ["soft"] = "#FFE8DC", ["softText"] = "#A3330A", ["track"] = "#EEE8DD", ["menubar"] = "rgba(250,248,244,0.9)",
                ["c1"] = "#FF5A1F", ["c2"] = "#17181C", ["c2Text"] = "#FFFFFF",
                ["stage"] = "radial-gradient(#DCD2C1 1.4px, transparent 1.6px) 0 0 / 22px 22px, #F6F1E8",
                ["strip"] = "repeating-linear-gradient(90deg, #FF5A1F 0 26px, #17181C 26px 30px)", ["ring"] = "#CFC4B1",
                ["bub"] = "#FFFFFF", ["bubIcon"] = "#17181C", ["bubBorder"] = "2px solid #17181C", ["bubShadow"] = "0 4px 0 #17181C",
                ["cardBorder"] = "2px solid #17181C", ["cardShadow"] = "4px 5px 0 #17181C", ["btnBorder"] = "2px solid #17181C", ["btnShadow"] = "0 3px 0 #17181C",
                ["arc"] = "#FF5A1F", ["pkt"] = "#FF5A1F", ["pktStroke"] = "#17181C",
            },
            new D
            {
                ["desk"] = "#101012", ["win"] = "#1A1B1F", ["text"] = "#F2EEE8", ["muted"] = "#A6A3A0", ["line"] = "#303136", ["card"] = "#232429", ["field"] = "#16171A",
                ["accent"] = "#FF6A33", ["onAccent"] = "#17181C", ["ink"] = "#FF8A5C", ["soft"] = "#3A2116", ["softText"] = "#FFB08C", ["track"] = "#2D2E33", ["menubar"] = "rgba(26,27,31,0.92)",
                ["c1"] = "#FF6A33", ["c2"] = "#F2EEE8", ["c2Text"] = "#17181C",
                ["stage"] = "radial-gradient(#34322F 1.4px, transparent 1.6px) 0 0 / 22px 22px, #17171A",
                ["strip"] = "repeating-linear-gradient(90deg, #FF6A33 0 26px, #000000 26px 30px)", ["ring"] = "#45423D",
                ["bub"] = "#2A2B30", ["bubIcon"] = "#F2EEE8", ["bubBorder"] = "2px solid #000000", ["bubShadow"] = "0 4px 0 #000000",
                ["cardBorder"] = "2px solid #000000", ["cardShadow"] = "4px 5px 0 #000000", ["btnBorder"] = "2px solid #000000", ["btnShadow"] = "0 3px 0 #000000",
                ["arc"] = "#FF6A33", ["pkt"] = "#FF6A33", ["pktStroke"] = "#000000",
            }),

        [ThemeStyle.Courier] = new(
            new D
            {
                ["name"] = "Courier", ["tag"] = "Ruled paper · stamps · envelopes", ["verb"] = "Deliver", ["ing"] = "Delivering to",
                ["near"] = "Local delivery", ["far"] = "Overseas", ["glyph"] = "envelope",
                ["fw"] = "700", ["upper"] = "false", ["ringW"] = "1.5", ["ringDash"] = "1 7", ["bubRad"] = "8px", ["rad"] = "6",
                ["ctrl"] = "6", ["tilt"] = "0.4", ["arcW"] = "1.8", ["arcDash"] = "7 6", ["logoA"] = "#D8344C", ["logoB"] = "#9E0F24",
            },
            new D
            {
                ["desk"] = "#A9D3CF", ["win"] = "#FFFBF2", ["text"] = "#24243F", ["muted"] = "#5D5A6E", ["line"] = "#EADFCB", ["card"] = "#FFFDF7", ["field"] = "#F8F0E1",
                ["accent"] = "#B5122B", ["onAccent"] = "#FFFFFF", ["ink"] = "#B5122B", ["soft"] = "#FBE4E6", ["softText"] = "#8E0E22", ["track"] = "#EFE4D0", ["menubar"] = "rgba(255,252,246,0.9)",
                ["c1"] = "#C8102E", ["c2"] = "#2A2D4A", ["c2Text"] = "#FFFFFF", ["labelBg"] = "rgba(255,253,247,0.92)",
                ["stage"] = "repeating-linear-gradient(0deg, transparent 0 27px, rgba(36,36,63,0.07) 27px 28px), #F6ECD8",
                ["strip"] = "repeating-linear-gradient(135deg, #B5122B 0 12px, #FFFBF2 12px 22px, #2A2D4A 22px 34px, #FFFBF2 34px 44px)", ["ring"] = "#C9B48F",
                ["bub"] = "#FFFDF7", ["bubIcon"] = "#24243F", ["bubBorder"] = "2px dashed #B5122B", ["bubShadow"] = "2px 3px 0 rgba(36,36,63,0.18)",
                ["cardBorder"] = "1px solid #DCCDB2", ["cardShadow"] = "3px 4px 0 rgba(36,36,63,0.12)", ["btnBorder"] = "1px solid #CDBB9C", ["btnShadow"] = "none",
                ["arc"] = "#2A2D4A", ["pkt"] = "#FFFDF7", ["pktStroke"] = "#B5122B",
            },
            new D
            {
                ["desk"] = "#0C111C", ["win"] = "#171C2B", ["text"] = "#EFE6D2", ["muted"] = "#A9A396", ["line"] = "#2C3347", ["card"] = "#1E2437", ["field"] = "#131827",
                ["accent"] = "#E2475E", ["onAccent"] = "#14101A", ["ink"] = "#F27D8E", ["soft"] = "#3A1D27", ["softText"] = "#F7A8B3", ["track"] = "#2A3045", ["menubar"] = "rgba(23,28,43,0.92)",
                ["c1"] = "#E2475E", ["c2"] = "#8FA2D8", ["c2Text"] = "#14101A", ["labelBg"] = "rgba(23,28,43,0.9)",
                ["stage"] = "repeating-linear-gradient(0deg, transparent 0 27px, rgba(239,230,210,0.05) 27px 28px), #141927",
                ["strip"] = "repeating-linear-gradient(135deg, #E2475E 0 12px, #171C2B 12px 22px, #8FA2D8 22px 34px, #171C2B 34px 44px)", ["ring"] = "#4A4C62",
                ["bub"] = "#1E2437", ["bubIcon"] = "#EFE6D2", ["bubBorder"] = "2px dashed #E2475E", ["bubShadow"] = "2px 3px 0 rgba(0,0,0,0.35)",
                ["cardBorder"] = "1px solid #343B53", ["cardShadow"] = "3px 4px 0 rgba(0,0,0,0.3)", ["btnBorder"] = "1px solid #3B4361", ["btnShadow"] = "none",
                ["arc"] = "#8FA2D8", ["pkt"] = "#1E2437", ["pktStroke"] = "#E2475E",
            }),

        [ThemeStyle.Chamber] = new(
            new D
            {
                ["name"] = "Chamber", ["tag"] = "Test-lab tiles · two-color rings · orbs", ["verb"] = "Beam", ["ing"] = "Beaming to",
                ["near"] = "This chamber", ["far"] = "Elsewhere", ["glyph"] = "orb",
                ["fw"] = "700", ["upper"] = "true", ["ringW"] = "1", ["ringDash"] = "0", ["bubRad"] = "50%", ["rad"] = "4",
                ["ctrl"] = "4", ["tilt"] = "0", ["arcW"] = "2", ["arcDash"] = "0", ["logoA"] = "#5AA8FF", ["logoB"] = "#1C6FE0",
            },
            new D
            {
                ["desk"] = "#C9D0D6", ["win"] = "#F7F9FA", ["text"] = "#14181D", ["muted"] = "#55606B", ["line"] = "#DDE3E8", ["card"] = "#FFFFFF", ["field"] = "#F0F3F5",
                ["accent"] = "#0A66D6", ["onAccent"] = "#FFFFFF", ["ink"] = "#0A66D6", ["soft"] = "#FFF0E0", ["softText"] = "#A34A00", ["track"] = "#E3E8EC", ["menubar"] = "rgba(248,250,252,0.9)",
                ["c1"] = "#2F8FFF", ["c2"] = "#FF7A00", ["c2Text"] = "#FFFFFF",
                ["stage"] = "linear-gradient(rgba(20,24,29,0.07) 1px, transparent 1px) 0 0 / 48px 48px, linear-gradient(90deg, rgba(20,24,29,0.07) 1px, transparent 1px) 0 0 / 48px 48px, #EEF1F4",
                ["strip"] = "linear-gradient(90deg, #2F8FFF 50%, #FF7A00 50%)", ["ring"] = "#AEB9C4",
                ["bub"] = "#FFFFFF", ["bubIcon"] = "#14181D", ["bubBorder"] = "4px solid #2F8FFF", ["bubFar"] = "4px solid #FF7A00", ["bubShadow"] = "0 0 0 5px rgba(47,143,255,0.12)",
                ["cardBorder"] = "1px solid #CBD3DB", ["cardShadow"] = "0 1px 0 #CBD3DB", ["btnBorder"] = "1px solid #AEB9C4", ["btnShadow"] = "none",
                ["arc"] = "#FF7A00", ["pkt"] = "#2F8FFF", ["pktStroke"] = "#FFFFFF",
            },
            new D
            {
                ["desk"] = "#0B0E11", ["win"] = "#15191D", ["text"] = "#E8EDF2", ["muted"] = "#98A4B0", ["line"] = "#28303A", ["card"] = "#1B2026", ["field"] = "#11151A",
                ["accent"] = "#3D8BFF", ["onAccent"] = "#0A0F16", ["ink"] = "#6AA8FF", ["soft"] = "#3A2410", ["softText"] = "#FFB26B", ["track"] = "#252C34", ["menubar"] = "rgba(21,25,29,0.92)",
                ["c1"] = "#3D8BFF", ["c2"] = "#FF8A1F", ["c2Text"] = "#0A0F16",
                ["stage"] = "linear-gradient(rgba(232,237,242,0.06) 1px, transparent 1px) 0 0 / 48px 48px, linear-gradient(90deg, rgba(232,237,242,0.06) 1px, transparent 1px) 0 0 / 48px 48px, #12161A",
                ["strip"] = "linear-gradient(90deg, #3D8BFF 50%, #FF8A1F 50%)", ["ring"] = "#36404B",
                ["bub"] = "#1B2026", ["bubIcon"] = "#E8EDF2", ["bubBorder"] = "4px solid #3D8BFF", ["bubFar"] = "4px solid #FF8A1F", ["bubShadow"] = "0 0 0 5px rgba(61,139,255,0.18)",
                ["cardBorder"] = "1px solid #2E3741", ["cardShadow"] = "0 1px 0 #2E3741", ["btnBorder"] = "1px solid #3A4450", ["btnShadow"] = "none",
                ["arc"] = "#FF8A1F", ["pkt"] = "#3D8BFF", ["pktStroke"] = "#0A0F16",
            }),

        [ThemeStyle.Glide] = new(
            new D
            {
                ["name"] = "Glide", ["tag"] = "Soft sky · glass bubbles · paper planes", ["verb"] = "Glide", ["ing"] = "Gliding to",
                ["near"] = "Nearby", ["far"] = "Far away", ["glyph"] = "plane",
                ["fw"] = "800", ["upper"] = "false", ["ringW"] = "1.5", ["ringDash"] = "0", ["bubRad"] = "50%", ["rad"] = "22",
                ["ctrl"] = "999", ["tilt"] = "0", ["arcW"] = "2", ["arcDash"] = "2 6", ["logoA"] = "#7D97FF", ["logoB"] = "#4054D6",
            },
            new D
            {
                ["desk"] = "#B9CBE6", ["win"] = "#F8FAFE", ["text"] = "#1A2238", ["muted"] = "#5A647C", ["line"] = "#E1E7F2", ["card"] = "#FFFFFF", ["field"] = "#F1F4FA",
                ["accent"] = "#4054D6", ["onAccent"] = "#FFFFFF", ["ink"] = "#3346C4", ["soft"] = "#E8ECFF", ["softText"] = "#2B3AA6", ["track"] = "#E4E9F3", ["menubar"] = "rgba(248,250,254,0.9)",
                ["c1"] = "#5B7CFA", ["c2"] = "#FFB4A2", ["c2Text"] = "#1A2238",
                ["stage"] = "radial-gradient(ellipse 60% 50% at 80% 10%, rgba(255,190,170,0.35), transparent 70%), radial-gradient(ellipse 60% 60% at 10% 90%, rgba(150,180,255,0.35), transparent 70%), linear-gradient(160deg, #EEF3FF, #F9F4F1)",
                ["strip"] = "linear-gradient(90deg, #5B7CFA, #A88BFA, #FFB4A2)", ["ring"] = "rgba(91,124,250,0.28)",
                ["bub"] = "rgba(255,255,255,0.78)", ["bubIcon"] = "#1A2238", ["bubBorder"] = "1px solid #FFFFFF", ["bubShadow"] = "0 10px 24px rgba(40,60,140,0.16), inset 0 1px 0 #FFFFFF",
                ["cardBorder"] = "1px solid #FFFFFF", ["cardShadow"] = "0 18px 40px rgba(40,60,140,0.14)", ["btnBorder"] = "1px solid #DCE3F2", ["btnShadow"] = "0 2px 6px rgba(40,60,140,0.08)",
                ["arc"] = "#5B7CFA", ["pkt"] = "#FFFFFF", ["pktStroke"] = "#3346C4",
            },
            new D
            {
                ["desk"] = "#0B0F1E", ["win"] = "#141A2E", ["text"] = "#E8ECFA", ["muted"] = "#9AA3BE", ["line"] = "#262E48", ["card"] = "#1B2239", ["field"] = "#10152A",
                ["accent"] = "#7D97FF", ["onAccent"] = "#0B0F1E", ["ink"] = "#9DB0FF", ["soft"] = "#222B52", ["softText"] = "#B9C6FF", ["track"] = "#252D47", ["menubar"] = "rgba(20,26,46,0.92)",
                ["c1"] = "#7D97FF", ["c2"] = "#FFB4A2", ["c2Text"] = "#0B0F1E",
                ["stage"] = "radial-gradient(ellipse 60% 50% at 80% 10%, rgba(255,150,130,0.12), transparent 70%), radial-gradient(ellipse 60% 60% at 10% 90%, rgba(110,140,255,0.18), transparent 70%), linear-gradient(160deg, #10162B, #161A2C)",
                ["strip"] = "linear-gradient(90deg, #7D97FF, #A88BFA, #FFB4A2)", ["ring"] = "rgba(125,151,255,0.24)",
                ["bub"] = "rgba(255,255,255,0.08)", ["bubIcon"] = "#E8ECFA", ["bubBorder"] = "1px solid rgba(255,255,255,0.18)", ["bubShadow"] = "0 10px 24px rgba(0,0,0,0.35), inset 0 1px 0 rgba(255,255,255,0.12)",
                ["cardBorder"] = "1px solid #2A3352", ["cardShadow"] = "0 18px 40px rgba(0,0,0,0.35)", ["btnBorder"] = "1px solid #2F3858", ["btnShadow"] = "none",
                ["arc"] = "#7D97FF", ["pkt"] = "#E8ECFA", ["pktStroke"] = "#4054D6",
            }),

        [ThemeStyle.Draft] = new(
            new D
            {
                ["name"] = "Draft", ["tag"] = "Blueprint grid · ruler ticks · red-pencil paths", ["verb"] = "Route", ["ing"] = "Routing to",
                ["near"] = "Local", ["far"] = "Remote", ["glyph"] = "mark",
                ["fw"] = "600", ["upper"] = "true", ["ringW"] = "1", ["ringDash"] = "10 4 2 4", ["bubRad"] = "2px", ["rad"] = "2",
                ["ctrl"] = "2", ["tilt"] = "0", ["arcW"] = "1.6", ["arcDash"] = "6 4", ["logoA"] = "#3E6FE0", ["logoB"] = "#1A3E9A",
            },
            new D
            {
                ["desk"] = "#C7CCD1", ["win"] = "#FBFBF8", ["text"] = "#15233D", ["muted"] = "#5A6576", ["line"] = "#DCE1E8", ["card"] = "#FFFFFF", ["field"] = "#F4F6F8",
                ["accent"] = "#1F4FBF", ["onAccent"] = "#FFFFFF", ["ink"] = "#1F4FBF", ["soft"] = "#E6EDFB", ["softText"] = "#183E96", ["track"] = "#E5E9EF", ["menubar"] = "rgba(251,251,248,0.9)",
                ["c1"] = "#1F4FBF", ["c2"] = "#D9381E", ["c2Text"] = "#FFFFFF",
                ["stage"] = "linear-gradient(rgba(31,79,191,0.16) 1px, transparent 1px) 0 0 / 60px 60px, linear-gradient(90deg, rgba(31,79,191,0.16) 1px, transparent 1px) 0 0 / 60px 60px, linear-gradient(rgba(31,79,191,0.07) 1px, transparent 1px) 0 0 / 12px 12px, linear-gradient(90deg, rgba(31,79,191,0.07) 1px, transparent 1px) 0 0 / 12px 12px, #F7F8F4",
                ["strip"] = "repeating-linear-gradient(90deg, #1F4FBF 0 1px, transparent 1px 12px), linear-gradient(#FBFBF8, #FBFBF8)", ["ring"] = "rgba(31,79,191,0.5)",
                ["bub"] = "#FFFFFF", ["bubIcon"] = "#15233D", ["bubBorder"] = "1.5px solid #1F4FBF", ["bubShadow"] = "3px 3px 0 rgba(31,79,191,0.18)",
                ["cardBorder"] = "1.5px solid #1F4FBF", ["cardShadow"] = "4px 4px 0 rgba(31,79,191,0.15)", ["btnBorder"] = "1.5px solid #1F4FBF", ["btnShadow"] = "none",
                ["arc"] = "#D9381E", ["pkt"] = "#FFFFFF", ["pktStroke"] = "#D9381E",
            },
            new D
            {
                ["desk"] = "#071430", ["win"] = "#0E2350", ["text"] = "#EAF1FF", ["muted"] = "#A7B8DA", ["line"] = "#264377", ["card"] = "#123063", ["field"] = "#0B1D44",
                ["accent"] = "#FFD25E", ["onAccent"] = "#0E2350", ["ink"] = "#FFD25E", ["soft"] = "#1B3B78", ["softText"] = "#FFE39A", ["track"] = "#1B3566", ["menubar"] = "rgba(14,35,80,0.92)",
                ["c1"] = "#FFFFFF", ["c2"] = "#FFD25E", ["c2Text"] = "#0E2350", ["labelBg"] = "rgba(14,35,80,0.85)",
                ["stage"] = "linear-gradient(rgba(255,255,255,0.14) 1px, transparent 1px) 0 0 / 60px 60px, linear-gradient(90deg, rgba(255,255,255,0.14) 1px, transparent 1px) 0 0 / 60px 60px, linear-gradient(rgba(255,255,255,0.06) 1px, transparent 1px) 0 0 / 12px 12px, linear-gradient(90deg, rgba(255,255,255,0.06) 1px, transparent 1px) 0 0 / 12px 12px, #123A80",
                ["strip"] = "repeating-linear-gradient(90deg, #FFFFFF 0 1px, transparent 1px 12px), linear-gradient(#0E2350, #0E2350)", ["ring"] = "rgba(255,255,255,0.5)",
                ["bub"] = "#123A80", ["bubIcon"] = "#FFFFFF", ["bubBorder"] = "1.5px solid #FFFFFF", ["bubShadow"] = "none",
                ["cardBorder"] = "1.5px solid rgba(255,255,255,0.7)", ["cardShadow"] = "none", ["btnBorder"] = "1.5px solid rgba(255,255,255,0.7)", ["btnShadow"] = "none",
                ["arc"] = "#FFD25E", ["pkt"] = "#123A80", ["pktStroke"] = "#FFD25E",
            }),

        [ThemeStyle.Riso] = new(
            new D
            {
                ["name"] = "Riso", ["tag"] = "Risograph print · blobs · misprinted shadows", ["verb"] = "Toss", ["ing"] = "Tossing to",
                ["near"] = "Close by", ["far"] = "Far out", ["glyph"] = "heart",
                ["fw"] = "400", ["upper"] = "false", ["ringW"] = "2.5", ["ringDash"] = "0", ["bubRad"] = "blob", ["rad"] = "14",
                ["ctrl"] = "999", ["tilt"] = "-1", ["arcW"] = "3", ["arcDash"] = "0", ["logoA"] = "#FF7AB4", ["logoB"] = "#E0307E",
            },
            new D
            {
                ["desk"] = "#E9E2D6", ["win"] = "#FBF7EF", ["text"] = "#1E1B2E", ["muted"] = "#615B6E", ["line"] = "#E8DFD0", ["card"] = "#FFFDF8", ["field"] = "#F6F0E4",
                ["accent"] = "#FF4F9A", ["onAccent"] = "#1E1B2E", ["ink"] = "#C2156A", ["soft"] = "#FFE1EE", ["softText"] = "#A3114F", ["track"] = "#EFE7D9", ["menubar"] = "rgba(251,247,239,0.9)",
                ["c1"] = "#FF4F9A", ["c2"] = "#1FB5C9", ["c2Text"] = "#1E1B2E",
                ["stage"] = "radial-gradient(rgba(30,27,46,0.07) 0.8px, transparent 1px) 0 0 / 5px 5px, radial-gradient(circle at 75% 25%, rgba(31,181,201,0.18), transparent 40%), radial-gradient(circle at 20% 75%, rgba(255,79,154,0.16), transparent 40%), #FBF5EA",
                ["strip"] = "repeating-linear-gradient(90deg, #FF4F9A 0 40px, #FFD84D 40px 80px, #1FB5C9 80px 120px)", ["ring"] = "rgba(31,181,201,0.6)",
                ["bub"] = "#1FB5C9", ["bubIcon"] = "#1E1B2E", ["bubBorder"] = "0", ["bubShadow"] = "5px 4px 0 rgba(255,79,154,0.85)",
                ["cardBorder"] = "0", ["cardShadow"] = "6px 6px 0 rgba(255,79,154,0.55)", ["btnBorder"] = "0", ["btnShadow"] = "3px 3px 0 rgba(31,181,201,0.7)",
                ["arc"] = "#FF4F9A", ["pkt"] = "#FFD84D", ["pktStroke"] = "#1E1B2E",
            },
            new D
            {
                ["desk"] = "#0E0D12", ["win"] = "#17151E", ["text"] = "#F4EFE6", ["muted"] = "#A9A2B2", ["line"] = "#2C2836", ["card"] = "#1F1C28", ["field"] = "#131118",
                ["accent"] = "#FF5FA4", ["onAccent"] = "#17151E", ["ink"] = "#FF8DBF", ["soft"] = "#3A1730", ["softText"] = "#FFA6CB", ["track"] = "#2A2633", ["menubar"] = "rgba(23,21,30,0.92)",
                ["c1"] = "#FF5FA4", ["c2"] = "#2CCBDF", ["c2Text"] = "#17151E",
                ["stage"] = "radial-gradient(rgba(244,239,230,0.07) 0.8px, transparent 1px) 0 0 / 5px 5px, radial-gradient(circle at 75% 25%, rgba(44,203,223,0.14), transparent 40%), radial-gradient(circle at 20% 75%, rgba(255,95,164,0.14), transparent 40%), #141219",
                ["strip"] = "repeating-linear-gradient(90deg, #FF5FA4 0 40px, #FFE066 40px 80px, #2CCBDF 80px 120px)", ["ring"] = "rgba(44,203,223,0.45)",
                ["bub"] = "#2CCBDF", ["bubIcon"] = "#17151E", ["bubBorder"] = "0", ["bubShadow"] = "5px 4px 0 rgba(255,95,164,0.85)",
                ["cardBorder"] = "1px solid #2C2836", ["cardShadow"] = "6px 6px 0 rgba(255,95,164,0.4)", ["btnBorder"] = "0", ["btnShadow"] = "3px 3px 0 rgba(44,203,223,0.6)",
                ["arc"] = "#FF5FA4", ["pkt"] = "#FFE066", ["pktStroke"] = "#17151E",
            }),
    };

    /// <summary>The marks things ride on, in an 18 × 18 box.</summary>
    public static readonly Dictionary<string, string> Glyphs = new()
    {
        ["ball"] = "M9 2a7 7 0 1 0 0 14a7 7 0 1 0 0-14z",
        ["envelope"] = "M2 4.5h14v9H2zM2 4.5l7 5.5 7-5.5",
        ["orb"] = "M9 2.5a6.5 6.5 0 1 0 0 13a6.5 6.5 0 1 0 0-13zM9 6a3 3 0 1 0 0 6a3 3 0 1 0 0-6z",
        ["plane"] = "M1.5 8.6L16.5 2l-4.6 14-3.4-5.6zM8.5 10.4L16.5 2",
        ["mark"] = "M9 1.8L16.2 9 9 16.2 1.8 9zM9 5.5v7M5.5 9h7",
        ["heart"] = "M9 15.6C4 12.2 1.8 9.3 1.8 6.6A3.6 3.6 0 0 1 9 5.2a3.6 3.6 0 0 1 7.2 1.4c0 2.7-2.2 5.6-7.2 9z",
    };
}
