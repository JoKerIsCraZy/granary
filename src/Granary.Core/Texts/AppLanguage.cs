using System.Globalization;

namespace Granary.Core.Texts;

/// <summary>
/// Which language Granary shows, by Silo's rules (docs/architecture/i18n.md, "Choosing the language at runtime"; the
/// web's <c>lib/appLocale.ts</c>, <c>matchShippedLanguage</c> and <c>resolveAppLocale</c>). As in Silo's apps, only
/// enabled languages are chosen, from the profile's setting as from Windows' list.
/// </summary>
public static class AppLanguage
{
    public const string English = "en";

    // Where CLDR's likely subtags give Chinese the Traditional script (Intl.Locale.maximize, CLDR 48): there zh-XX is
    // zh-Hant-XX. UK, PZ and VD are old names of GB, PA and VN.
    private static readonly HashSet<string> TraditionalChineseRegions = new(StringComparer.OrdinalIgnoreCase)
    {
        "AU", "BN", "GB", "GF", "HK", "ID", "MO", "PA", "PF", "PH", "SR", "TH", "TW", "US", "VN", "UK", "PZ", "VD",
    };

    // Language names a stored value may hold, as the web's canonicalLanguageTag reads them (lib/languageTags.ts).
    private static readonly Dictionary<string, string> LanguageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["arabic"] = "ar",
        ["english"] = "en",
        ["spanish"] = "es",
        ["french"] = "fr",
        ["german"] = "de",
        ["portuguese"] = "pt",
        ["brazilian portuguese"] = "pt-BR",
        ["portuguese (brazil)"] = "pt-BR",
        ["chinese (traditional)"] = "zh-Hant",
        ["traditional chinese"] = "zh-Hant",
    };

    // The web's SHIPPED_LANGUAGES with each language's name in itself: a fixed table, not .NET's culture names, so every PC
    // names them alike ("Português (Brasil)", where .NET writes "português (Brasil)").
    private static readonly (string Tag, string Endonym)[] ShippedLanguages =
    [
        ("en", "English"),
        ("es", "Español"),
        ("de", "Deutsch"),
        ("fr", "Français"),
        ("pt-BR", "Português (Brasil)"),
        ("pt-PT", "Português (Portugal)"),
        ("nl", "Nederlands"),
        ("it", "Italiano"),
        ("pl", "Polski"),
        ("tr", "Türkçe"),
        ("sv", "Svenska"),
        ("da", "Dansk"),
        ("nb", "Norsk bokmål"),
        ("fi", "Suomi"),
        ("cs", "Čeština"),
        ("hr", "Hrvatski"),
        ("hu", "Magyar"),
        ("ro", "Română"),
        ("sk", "Slovenčina"),
        ("sl", "Slovenščina"),
        ("ca", "Català"),
        ("lt", "Lietuvių"),
        ("lv", "Latviešu"),
        ("et", "Eesti"),
        ("id", "Bahasa Indonesia"),
        ("ms", "Bahasa Melayu"),
        ("vi", "Tiếng Việt"),
        ("el", "Ελληνικά"),
        ("bg", "Български"),
        ("ru", "Русский"),
        ("uk", "Українська"),
        ("hi", "हिन्दी"),
        ("th", "ไทย"),
        ("ja", "日本語"),
        ("ko", "한국어"),
        ("zh-Hans", "简体中文"),
        ("zh-Hant", "繁體中文"),
        ("ar", "العربية"),
        ("he", "עברית"),
    ];

    /// <summary>The languages Silo's web ships and Granary has catalogs for, in the web's order (<c>SHIPPED_LANGUAGES</c>).</summary>
    public static IReadOnlyList<string> Shipped { get; } = [.. ShippedLanguages.Select(language => language.Tag)];

    /// <summary>A shipped language's name in itself, for the language picker; null for any other tag.</summary>
    public static string? Endonym(string tag) =>
        ShippedLanguages.FirstOrDefault(language => string.Equals(language.Tag, tag, StringComparison.Ordinal)).Endonym;

    /// <summary>The picker offers a language once both its catalogs ship, in the web's order.</summary>
    public static IReadOnlyList<string> Enabled { get; } = TextCatalog.AvailableLanguages(Shipped);

    /// <summary>
    /// Match the language and likely script, preferring a matching region where available, as the web's
    /// <c>matchShippedLanguage</c> does. Portuguese defaults to Brazil, Chinese follows the script and Norwegian
    /// without a variety means Bokmål.
    /// </summary>
    public static string? Match(string? tag)
    {
        if (string.IsNullOrEmpty(tag) || !TryParse(tag, out string language, out string? script, out string? region))
        {
            return null;
        }
        language = language switch
        {
            "no" => "nb",
            "iw" => "he",
            "in" => "id",
            _ => language,
        };
        if (language == "zh")
        {
            script ??= region is not null && TraditionalChineseRegions.Contains(region) ? "Hant" : "Hans";
            return script.ToLowerInvariant() switch
            {
                "hans" => "zh-Hans",
                "hant" => "zh-Hant",
                _ => null,
            };
        }
        // Each remaining language ships in just one script. CLDR maximizes ms-CC to Arabic, not Latin.
        string? shippedScript = ShippedScript(language);
        if (shippedScript is null || (script is not null && !script.Equals(shippedScript, StringComparison.OrdinalIgnoreCase))
            || (script is null && language == "ms" && region is "CC"))
        {
            return null;
        }
        return language == "pt" ? (region == "PT" ? "pt-PT" : "pt-BR") : language;
    }

    /// <summary>
    /// The language to show, highest precedence first: the profile's <c>ui.app_language</c> (<paramref name="stored"/>,
    /// null to follow the device), then the first of Windows' <paramref name="preferred"/> languages, then English; a
    /// language counts only when it is <paramref name="enabled"/>. English is always enabled, and found in Windows' list it
    /// ends the search, as on the web.
    /// </summary>
    public static string Resolve(string? stored, IEnumerable<string> preferred, IReadOnlyCollection<string> enabled)
    {
        bool IsEnabled(string? language) =>
            language == English || (language is not null && enabled.Contains(language, StringComparer.OrdinalIgnoreCase));

        string? chosen = Match(Canonical(stored));
        if (IsEnabled(chosen))
        {
            return chosen!;
        }
        return preferred.Select(Match).FirstOrDefault(IsEnabled) ?? English;
    }

    /// <summary>
    /// The culture dates and numbers are written in (the web's <c>formatLocale</c>, from <c>resolveAppLocale</c>): Windows'
    /// regional format (<paramref name="windows"/>, the browser's own on the web), unless <paramref name="language"/> came
    /// from a choice (<paramref name="stored"/>, the profile's <c>ui.app_language</c>) and Windows' format is in another
    /// language, then the stored tag's own. So nobody who did not choose sees other formats than Windows', German chosen
    /// on a Swiss Windows keeps its Swiss numbers, and German chosen on an English Windows writes German ones.
    /// </summary>
    public static CultureInfo FormatCulture(string language, string? stored, CultureInfo windows)
    {
        string? chosen = Canonical(stored);
        if (chosen is null || Match(chosen) != language || Match(windows.Name) == language)
        {
            return windows;
        }
        try
        {
            return CultureInfo.GetCultureInfo(chosen.Replace('_', '-'));
        }
        catch (CultureNotFoundException)
        {
            return windows;
        }
    }

    /// <summary>
    /// What a start shows for <paramref name="stored"/> (the profile's <c>ui.app_language</c>, null to follow the device) on
    /// <paramref name="device"/>: the language (<see cref="Resolve"/>) and the culture of its dates and numbers
    /// (<see cref="FormatCulture"/>).
    /// </summary>
    public static (string Language, CultureInfo Formats) ForStart(string? stored, IDeviceLanguages device, IReadOnlyCollection<string> enabled)
    {
        ArgumentNullException.ThrowIfNull(device);
        string language = Resolve(stored, device.Preferred, enabled);
        return (language, FormatCulture(language, stored, device.RegionalFormat));
    }

    /// <summary>Whether a tag's language is written right to left, among the shipped ones (the web's <c>interfaceDirection</c>).</summary>
    public static bool IsRightToLeft(string tag) => Match(tag) is "ar" or "he";

    // A stored value as the web reads it: trimmed, a language name taken for its tag, and only a two- or three-letter
    // language accepted.
    private static string? Canonical(string? stored)
    {
        if (stored is null)
        {
            return null;
        }
        string trimmed = (LanguageNames.TryGetValue(stored.Trim(), out string? named) ? named : stored).Trim();
        return TryParse(trimmed, out string language, out _, out _) && language.Length is 2 or 3 ? trimmed : null;
    }

    private static string? ShippedScript(string language) => language switch
    {
        "en" or "es" or "de" or "fr" or "pt" or "nl" or "it" or "pl" or "tr" or "sv" or "da" or "nb"
            or "fi" or "cs" or "hr" or "hu" or "ro" or "sk" or "sl" or "ca" or "lt" or "lv" or "et"
            or "id" or "ms" or "vi" => "Latn",
        "bg" or "ru" or "uk" => "Cyrl",
        "el" => "Grek",
        "hi" => "Deva",
        "th" => "Thai",
        "ja" => "Jpan",
        "ko" => "Kore",
        "ar" => "Arab",
        "he" => "Hebr",
        _ => null,
    };

    // A BCP 47 tag as Intl.Locale takes it ('_' read as '-'): a language, then an optional script and region, then
    // variants, extensions and private use, which matching ignores. A malformed tag selects nothing, as Intl.Locale
    // refuses it.
    private static bool TryParse(string tag, out string language, out string? script, out string? region)
    {
        language = "";
        script = null;
        region = null;
        string[] parts = tag.Replace('_', '-').Split('-');
        if (parts.Any(part => part.Length is 0 or > 8 || !part.All(char.IsAsciiLetterOrDigit)))
        {
            return false;
        }
        if (parts[0].Length is not (>= 2 and <= 3) and not (>= 5 and <= 8) || !parts[0].All(char.IsAsciiLetter))
        {
            return false;
        }
        language = parts[0].ToLowerInvariant();
        int next = 1;
        if (next < parts.Length && parts[next].Length == 4 && parts[next].All(char.IsAsciiLetter))
        {
            script = parts[next++];
        }
        if (next < parts.Length && IsRegion(parts[next]))
        {
            region = parts[next++].ToUpperInvariant();
        }
        return IsWellFormedRest(parts.AsSpan(next));
    }

    // What follows the region: variants, each once; then extensions, each a singleton that comes once with at least one
    // subtag of two characters or more (de-u is no tag); then private use, x with at least one subtag. What an extension's
    // subtags say (-u-, -t-) is not checked further.
    private static bool IsWellFormedRest(ReadOnlySpan<string> parts)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int next = 0;
        while (next < parts.Length && IsVariant(parts[next]))
        {
            if (!seen.Add(parts[next++]))
            {
                return false;
            }
        }
        while (next < parts.Length && parts[next].Length == 1 && !IsPrivateUse(parts[next]))
        {
            if (!seen.Add(parts[next++]))
            {
                return false;
            }
            int first = next;
            while (next < parts.Length && parts[next].Length >= 2)
            {
                next++;
            }
            if (next == first)
            {
                return false;
            }
        }
        // After x, every subtag is private: any one to eight characters, which all parts are already.
        return next == parts.Length || (IsPrivateUse(parts[next]) && next + 1 < parts.Length);
    }

    private static bool IsPrivateUse(string part) => part is "x" or "X";

    private static bool IsRegion(string part) =>
        (part.Length == 2 && part.All(char.IsAsciiLetter)) || (part.Length == 3 && part.All(char.IsAsciiDigit));

    private static bool IsVariant(string part) =>
        part.Length is >= 5 and <= 8 || (part.Length == 4 && char.IsAsciiDigit(part[0]));
}
