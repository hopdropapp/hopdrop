using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Hopdrop;

/// <summary>
/// Text in the reader's language. The translations are the macOS app's string
/// catalog (apple/Hopdrop/Localizable.xcstrings), so both apps say the same
/// thing, plus Strings/Windows.xcstrings for what only Windows has. Keys are
/// the English text with %@ and %lld for the values, as in the catalog.
/// The language is picked once, at launch, as on macOS.
/// </summary>
public static class L
{
    /// <summary>The languages Hopdrop lists, by their own names.</summary>
    public static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"), ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文"), ("es", "Español"), ("fr", "Français"),
        ("de", "Deutsch"), ("ja", "日本語"), ("pt-BR", "Português (Brasil)"),
    ];

    /// <summary>The language in use, one of <see cref="Languages"/>.</summary>
    public static string Code { get; private set; } = "en";

    /// <summary>For dates and numbers in <see cref="Code"/>.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    // key → plural category ("one", "other") → text; a plain string is "other".
    private static Dictionary<string, Dictionary<string, string>> _table = [];

    /// <summary>Picks the language: <paramref name="choice"/>, or Windows' when null.</summary>
    public static void Use(string? choice)
    {
        Code = Resolve(choice);
        try
        {
            Culture = CultureInfo.GetCultureInfo(Code switch
            {
                "en" => CultureInfo.CurrentCulture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? CultureInfo.CurrentCulture.Name : "en-US",
                _ => Code,
            });
        }
        catch (CultureNotFoundException)
        {
            Culture = CultureInfo.InvariantCulture;
        }
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        var table = new Dictionary<string, Dictionary<string, string>>();
        foreach (var name in new[] { "Localizable.xcstrings", "Windows.xcstrings" }) Load(name, table);
        _table = table;
    }

    /// <summary>The name of the language in use, or "Follow System".</summary>
    public static string NameOf(string? choice) =>
        choice is null ? T("Follow System") : Languages.FirstOrDefault(l => l.Code == choice).Name ?? "English";

    /// <summary>Text with no values in it.</summary>
    public static string T(string key) =>
        Windowsy(_table.TryGetValue(key, out var forms) && forms.TryGetValue("other", out var s) ? s : key);

    /// <summary>
    /// Text with values: %@ for text, %lld for numbers, in order, or %1$@ by
    /// position. The first number picks the singular or plural form.
    /// </summary>
    public static string F(string key, params object?[] args)
    {
        var format = key;
        if (_table.TryGetValue(key, out var forms))
        {
            var count = args.FirstOrDefault(a => a is int or long);
            var category = count is null ? "other" : Plural(Convert.ToInt64(count, CultureInfo.InvariantCulture));
            format = forms.TryGetValue(category, out var s) ? s : forms.GetValueOrDefault("other", key);
        }
        return Windowsy(Fill(format, args));
    }

    /// <summary>macOS shortcuts in shared text, as Windows writes them: ⌘K → Ctrl+K.</summary>
    private static string Windowsy(string s) => s.Contains('⌘') ? s.Replace("⌘", "Ctrl+") : s;

    /// <summary>Plural category of n in the language in use (CLDR, integers only).</summary>
    private static string Plural(long n) => Code switch
    {
        "ja" or "zh-Hans" or "zh-Hant" => "other",
        "fr" or "pt-BR" => n is 0 or 1 ? "one" : "other",
        _ => n == 1 ? "one" : "other",
    };

    private static string Fill(string format, object?[] args)
    {
        var sb = new StringBuilder(format.Length + 16);
        var next = 0;
        for (int i = 0; i < format.Length; i++)
        {
            var c = format[i];
            if (c != '%' || i + 1 >= format.Length)
            {
                sb.Append(c);
                continue;
            }
            if (format[i + 1] == '%')
            {
                sb.Append('%');
                i++;
                continue;
            }
            // %[n$](@|lld|ld|d)
            var j = i + 1;
            var index = -1;
            var digits = j;
            while (digits < format.Length && char.IsAsciiDigit(format[digits])) digits++;
            if (digits > j && digits < format.Length && format[digits] == '$')
            {
                index = int.Parse(format.AsSpan(j, digits - j), CultureInfo.InvariantCulture) - 1;
                j = digits + 1;
            }
            var spec = format.AsSpan(j);
            var len = spec.StartsWith("@") ? 1 : spec.StartsWith("lld") ? 3 : spec.StartsWith("ld") ? 2 : spec.StartsWith("d") ? 1 : 0;
            if (len == 0)
            {
                sb.Append(c);
                continue;
            }
            var at = index >= 0 ? index : next++;
            sb.Append(at >= args.Length ? "" : args[at] is int or long
                ? Convert.ToInt64(args[at], CultureInfo.InvariantCulture).ToString("N0", Culture)
                : Convert.ToString(args[at], CultureInfo.InvariantCulture));
            i = j + len - 1;
        }
        return sb.ToString();
    }

    private static string Resolve(string? choice)
    {
        if (choice is not null && Languages.Any(l => l.Code == choice)) return choice;
        foreach (var tag in Preferred())
        {
            var t = tag.ToLowerInvariant();
            if (t.StartsWith("zh"))
                return t.Contains("hant") || t.EndsWith("-tw") || t.EndsWith("-hk") || t.EndsWith("-mo") ? "zh-Hant" : "zh-Hans";
            var lang = t.Split('-')[0];
            switch (lang)
            {
                case "en": return "en";
                case "es": return "es";
                case "fr": return "fr";
                case "de": return "de";
                case "ja": return "ja";
                case "pt": return "pt-BR";
            }
        }
        return "en";
    }

    /// <summary>Windows' display languages, most preferred first.</summary>
    private static IEnumerable<string> Preferred()
    {
        IReadOnlyList<string>? list = null;
        try
        {
            list = Windows.System.UserProfile.GlobalizationPreferences.Languages;
        }
        catch
        {
            // Not available everywhere; the UI culture is close enough.
        }
        if (list is not null) foreach (var l in list) yield return l;
        yield return CultureInfo.CurrentUICulture.Name;
    }

    /// <summary>Apple's terms in the shared translations, and what Windows calls them.</summary>
    private static readonly Dictionary<string, (string Mac, string Windows)[]> Platform = new()
    {
        ["zh-Hans"] = [("点按", "点击"), ("拷贝", "复制")],
        ["zh-Hant"] = [("拷貝", "複製"), ("剪貼板", "剪貼簿")],
        ["es"] = [("Ajustes", "Configuración")],
        ["fr"] = [("Réglages", "Paramètres"), ("réglages", "paramètres")],
        ["pt-BR"] = [("Ajustes", "Configurações")],
    };

    private static void Load(string resource, Dictionary<string, Dictionary<string, string>> table)
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (stream is null) return;
            using var doc = JsonDocument.Parse(stream);
            foreach (var entry in doc.RootElement.GetProperty("strings").EnumerateObject())
            {
                if (!entry.Value.TryGetProperty("localizations", out var locs)) continue;
                // English is the key itself unless the catalog says otherwise (plurals).
                if ((Forms(locs, Code) ?? Forms(locs, "en")) is not { } forms) continue;
                // The macOS catalog speaks Apple's words; say them the way Windows does.
                if (resource == "Localizable.xcstrings" && Platform.TryGetValue(Code, out var words))
                    foreach (var form in forms.Keys.ToList())
                        foreach (var (mac, win) in words) forms[form] = forms[form].Replace(mac, win);
                table[entry.Name] = forms;
            }
        }
        catch (Exception e)
        {
            Hopdrop.Model.Log.Write($"strings {resource}: {e.Message}");
        }
    }

    private static Dictionary<string, string>? Forms(JsonElement locs, string code)
    {
        if (!locs.TryGetProperty(code, out var loc)) return null;
        if (loc.TryGetProperty("stringUnit", out var unit))
            return new() { ["other"] = unit.GetProperty("value").GetString() ?? "" };
        if (loc.TryGetProperty("variations", out var v) && v.TryGetProperty("plural", out var plural))
        {
            var forms = new Dictionary<string, string>();
            foreach (var p in plural.EnumerateObject())
                forms[p.Name] = p.Value.GetProperty("stringUnit").GetProperty("value").GetString() ?? "";
            return forms;
        }
        return null;
    }
}
