using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Hopdrop.Theming;

/// <summary>The six looks Hopdrop ships with. Each has a light and a dark palette.</summary>
public enum ThemeStyle { Hop, Courier, Chamber, Glide, Draft, Riso }

public enum AppearanceChoice { Auto, Light, Dark }

/// <summary>Opaque surfaces, or Mica and Acrylic.</summary>
public enum SurfaceMaterial { Solid, Glass }

public enum BubbleShape { Circle, Rounded, Blob }

/// <summary>A CSS border: width, dashed or not, color. Width 0 means none.</summary>
public readonly record struct Stroke(double Width, bool Dashed, Color Color)
{
    public static readonly Stroke None = new(0, false, default);
    public bool IsNone => Width <= 0 || Color.A == 0;
}

/// <summary>A CSS box shadow. Blur 0 gives the hard sticker shadows.</summary>
public readonly record struct Shadow(double X, double Y, double Blur, double Spread, Color Color, bool Inset);

/// <summary>Everything a view needs to draw in the current style.</summary>
public sealed partial class Theme
{
    public ThemeStyle Style { get; }
    public bool Dark { get; }
    public bool Glass { get; }
    private readonly Dictionary<string, string> _v;

    public Theme(ThemeStyle style, bool dark, SurfaceMaterial material = SurfaceMaterial.Solid, double glassT = 50)
    {
        Style = style;
        Dark = dark;
        var look = ThemeData.Looks[style];
        _v = new Dictionary<string, string>(dark
            ? new Dictionary<string, string> { ["okBg"] = "#14322A", ["okFg"] = "#6FE3A7", ["warnBg"] = "#3A2F14", ["warnFg"] = "#F2C14E", ["labelBg"] = "rgba(26,27,31,0.88)" }
            : new Dictionary<string, string> { ["okBg"] = "#DDF3E3", ["okFg"] = "#1A7F37", ["warnBg"] = "#FFF1CC", ["warnFg"] = "#7A5200", ["labelBg"] = "rgba(255,255,255,0.88)" });
        foreach (var (k, v) in look.Common) _v[k] = v;
        foreach (var (k, v) in dark ? look.Dark : look.Light) _v[k] = v;
        Glass = material == SurfaceMaterial.Glass;
        if (Glass) Glassify(glassT);
    }

    // ---- traits ----

    public string Name => _v["name"];
    public string Tagline => L.T(_v["tag"]);
    public string Verb => L.T(_v["verb"]);
    public string VerbLower => Verb.ToLower(L.Culture);
    public string Verbing => L.T(_v["ing"]);
    public string NearLabel => L.T(_v["near"]);
    public string FarLabel => L.T(_v["far"]);
    public string GlyphName => _v["glyph"];
    public string Glyph => ThemeData.Glyphs[GlyphName];
    public bool Upper => _v["upper"] == "true";
    public double RingWidth => Num("ringW");
    public double[] RingDash => Dash(_v["ringDash"]);
    public double Radius => Num("rad");
    /// <summary>Control corner radius; 999 means a pill.</summary>
    public double Ctrl => Num("ctrl");
    public bool Pill => Ctrl >= 999;
    public double Tilt => Num("tilt");
    public double ArcWidth => Num("arcW");
    public double[] ArcDash => Dash(_v["arcDash"]);
    public Color LogoTop => C("logoA");
    public Color LogoBottom => C("logoB");

    public BubbleShape BubbleShape => _v["bubRad"] switch
    {
        "50%" => BubbleShape.Circle,
        "blob" => BubbleShape.Blob,
        _ => BubbleShape.Rounded,
    };

    public double BubbleCorner => _v["bubRad"].EndsWith("px") ? double.Parse(_v["bubRad"][..^2], CultureInfo.InvariantCulture) : 0;

    // ---- palette ----

    public Color Win => C("win");
    public Color Text => C("text");
    public Color Muted => C("muted");
    public Color Line => C("line");
    public Color Card => C("card");
    public Color Field => C("field");
    public Color Accent => C("accent");
    public Color OnAccent => C("onAccent");
    public Color Ink => C("ink");
    public Color Soft => C("soft");
    public Color SoftText => C("softText");
    public Color Track => C("track");
    public Color C1 => C("c1");
    public Color C2 => C("c2");
    public Color C2Text => C("c2Text");
    public Color Ring => C("ring");
    public Color Bub => C("bub");
    public Color BubIcon => C("bubIcon");
    public Color Arc => C("arc");
    public Color Pkt => C("pkt");
    public Color PktStroke => C("pktStroke");
    public Color LabelBg => C("labelBg");
    public Color OkBg => C("okBg");
    public Color OkFg => C("okFg");
    public Color WarnBg => C("warnBg");
    public Color WarnFg => C("warnFg");

    public Stroke BubBorder => Border(_v["bubBorder"]);
    public Stroke? BubFarBorder => _v.TryGetValue("bubFar", out var b) ? Border(b) : null;
    public Stroke CardBorder => Border(_v["cardBorder"]);
    public Stroke BtnBorder => Border(_v["btnBorder"]);
    /// <summary>The design's `softBorder`: no border becomes a hairline in the line color.</summary>
    public Stroke SoftCardBorder => _v["cardBorder"] == "0" ? new Stroke(1, false, Line) : CardBorder;
    public Stroke SoftBtnBorder => _v["btnBorder"] == "0" ? new Stroke(1, false, Line) : BtnBorder;
    public Shadow[] BubShadow => Shadows(_v["bubShadow"]);
    public Shadow[] CardShadow => Shadows(_v["cardShadow"]);
    public Shadow[] BtnShadow => Shadows(_v["btnShadow"]);

    /// <summary>The stage pattern's colors, in the order the design lists them; the last is the base.</summary>
    public Color[] StageColors => Colors(_v["stage"]);
    public Color[] StripColors => Colors(_v["strip"]);

    // ---- type ----

    /// <summary>
    /// The style's display face. The design's Google fonts come first; Windows
    /// faces stand in when they aren't installed.
    /// </summary>
    public FontFamily DisplayFont => new(Style switch
    {
        ThemeStyle.Hop => "Fredoka, Segoe UI Variable Display, Segoe UI",
        ThemeStyle.Courier => "Fraunces, Georgia, Cambria",
        ThemeStyle.Chamber => "Space Grotesk, Bahnschrift, Segoe UI",
        ThemeStyle.Glide => "Nunito, Segoe UI Variable Display, Segoe UI",
        ThemeStyle.Draft => "IBM Plex Mono, Cascadia Mono, Consolas",
        _ => "Archivo Black, Arial Black, Segoe UI Black",
    });

    public Windows.UI.Text.FontWeight DisplayWeight => Style switch
    {
        ThemeStyle.Hop => FontWeights.SemiBold,
        ThemeStyle.Courier or ThemeStyle.Chamber => FontWeights.Bold,
        ThemeStyle.Glide => FontWeights.ExtraBold,
        ThemeStyle.Draft => FontWeights.SemiBold,
        _ => FontWeights.Black,
    };

    /// <summary>Sizes from the design: the second when the style sets type in capitals.</summary>
    public double Size(double normal, double upper) => Upper ? upper : normal;

    public string Title(string s) => Upper ? s.ToUpperInvariant() : s;

    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    // ---- glass (the design's `glassify`) ----

    private void Glassify(double transparency)
    {
        var dk = Dark;
        var q = transparency / 100;
        double Lerp(double x, double y) => x + (y - x) * q;
        string A(string c, double al)
        {
            if (!TryColor(c, out var v)) return c;
            var a = Math.Clamp(v.A / 255.0 * al, 0, 1);
            return $"rgba({v.R},{v.G},{v.B},{a.ToString("0.00", CultureInfo.InvariantCulture)})";
        }
        double Lum(string c) => TryColor(c, out var v) ? 0.299 * v.R + 0.587 * v.G + 0.114 * v.B : 0;
        var surf = dk ? Lerp(0.8, 0.18) : Lerp(0.9, 0.28);
        var winA = dk ? Lerp(0.88, 0.32) : Lerp(0.94, 0.38);
        // macOS's Liquid Glass draws its own refracted edge, so a white rim is enough there.
        // Acrylic has no edge: on a light window a white rim on a white card vanishes, so
        // light glass gets a faint dark hairline, keeps the white highlight along the top,
        // and lifts a little more off the window.
        var rim = dk ? "rgba(255,255,255,0.22)" : "rgba(24,32,64,0.16)";
        var hi = dk ? "rgba(255,255,255,0.3)" : "rgba(255,255,255,0.95)";
        var drop = dk ? "rgba(0,0,0,0.45)" : "rgba(30,40,90,0.24)";
        // Ink-dark or paper-white borders turn into the light rim; colored ones (part of the style) stay, thinner.
        string Border(string b, double cap)
        {
            var m = BorderRx().Match(b);
            if (!m.Success) return "1px solid " + rim;
            var l = Lum(m.Groups[3].Value);
            var w = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return l < 70 || l > 235
                ? $"1px {m.Groups[2].Value} {rim}"
                : $"{Math.Min(w, cap).ToString(CultureInfo.InvariantCulture)}px {m.Groups[2].Value} {A(m.Groups[3].Value, 0.85)}";
        }
        var win = _v["win"];
        var card = _v["card"];
        _v["winG"] = A(win, winA);
        _v["card"] = A(card, surf);
        _v["field"] = A(_v["field"], Math.Min(1, surf + 0.12));
        _v["bub"] = A(_v["bub"], surf);
        _v["labelBg"] = A(card, Math.Min(1, surf + 0.18));
        _v["line"] = dk ? "rgba(255,255,255,0.14)" : "rgba(24,32,64,0.10)";
        _v["cardBorder"] = Border(_v["cardBorder"], 1.5);
        _v["btnBorder"] = Border(_v["btnBorder"], 1.5);
        _v["bubBorder"] = Border(_v["bubBorder"], 2.5);
        if (_v.TryGetValue("bubFar", out var far)) _v["bubFar"] = Border(far, 2.5);
        _v["cardShadow"] = $"inset 0 1px 1px {hi}, 0 18px 44px {drop}";
        _v["btnShadow"] = $"inset 0 1px 0 {hi}, 0 3px 10px {(dk ? "rgba(0,0,0,0.25)" : "rgba(30,40,90,0.16)")}";
        _v["bubShadow"] = $"inset 0 1.5px 1px {hi}, inset 0 -3px 8px {(dk ? "rgba(255,255,255,0.06)" : "rgba(255,255,255,0.3)")}, 0 10px 24px {drop}";
        _v["stage"] = HexRx().Replace(_v["stage"], h => A(h.Value, dk ? Lerp(0.5, 0.04) : Lerp(0.55, 0.06)));
        var mA = dk ? Lerp(0.9, 0.58) : Lerp(0.9, 0.55);
        _v["mica"] = A(win, mA);
        WindowAlpha = mA;
        SurfaceAlpha = surf;
    }

    /// <summary>With glass: how opaque the window tint over Mica is.</summary>
    public double WindowAlpha { get; private set; } = 1;
    /// <summary>With glass: how opaque cards are over the Acrylic blur.</summary>
    public double SurfaceAlpha { get; private set; } = 1;
    /// <summary>The window's own fill: opaque, or the tint over Mica with glass.</summary>
    public Color WindowFill => Glass ? C("mica") : Win;

    // ---- parsing ----

    private double Num(string key) => double.Parse(_v[key], CultureInfo.InvariantCulture);

    private Color C(string key) => TryColor(_v[key], out var c) ? c : default;

    private static double[] Dash(string s) =>
        s == "0" ? [] : s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();

    public static bool TryColor(string s, out Color c)
    {
        s = s.Trim();
        c = default;
        if (s == "transparent") return true;
        if (s.StartsWith('#') && s.Length == 7)
        {
            var n = Convert.ToUInt32(s[1..], 16);
            c = Color.FromArgb(255, (byte)(n >> 16), (byte)(n >> 8), (byte)n);
            return true;
        }
        var m = RgbaRx().Match(s);
        if (m.Success)
        {
            var p = m.Groups[1].Value.Split(',').Select(x => double.Parse(x.Trim(), CultureInfo.InvariantCulture)).ToArray();
            var a = p.Length > 3 ? p[3] : 1;
            c = Color.FromArgb((byte)Math.Round(a * 255), (byte)p[0], (byte)p[1], (byte)p[2]);
            return true;
        }
        return false;
    }

    private static Stroke Border(string s)
    {
        var m = BorderRx().Match(s.Trim());
        if (!m.Success) return Stroke.None;
        TryColor(m.Groups[3].Value, out var c);
        return new Stroke(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value != "solid", c);
    }

    private static Shadow[] Shadows(string s)
    {
        if (s.Trim() == "none") return [];
        var list = new List<Shadow>();
        // Split on commas outside parentheses.
        int depth = 0, start = 0;
        var parts = new List<string>();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')') depth--;
            else if (s[i] == ',' && depth == 0) { parts.Add(s[start..i]); start = i + 1; }
        }
        parts.Add(s[start..]);
        foreach (var raw in parts)
        {
            var p = raw.Trim();
            var inset = p.StartsWith("inset ");
            if (inset) p = p[6..];
            var colorAt = p.IndexOfAny(['#', 'r']);
            if (colorAt < 0) continue;
            TryColor(p[colorAt..], out var color);
            var nums = p[..colorAt].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => double.Parse(x.Replace("px", ""), CultureInfo.InvariantCulture)).ToArray();
            double N(int i) => i < nums.Length ? nums[i] : 0;
            list.Add(new Shadow(N(0), N(1), N(2), N(3), color, inset));
        }
        return list.ToArray();
    }

    private static Color[] Colors(string s) =>
        ColorRx().Matches(s).Select(m => TryColor(m.Value, out var c) ? c : default).ToArray();

    [GeneratedRegex(@"^([\d.]+)px (solid|dashed|dotted) (.+)$")]
    private static partial Regex BorderRx();

    [GeneratedRegex(@"^rgba?\(([^)]+)\)$")]
    private static partial Regex RgbaRx();

    [GeneratedRegex(@"#[0-9a-fA-F]{6}")]
    private static partial Regex HexRx();

    [GeneratedRegex(@"#[0-9a-fA-F]{6}|rgba?\([^)]*\)|transparent")]
    private static partial Regex ColorRx();
}

public static class ColorExt
{
    public static Color WithAlpha(this Color c, double a) => Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * c.A), c.R, c.G, c.B);
    public static Color Opaque(this Color c) => Color.FromArgb(255, c.R, c.G, c.B);
}
