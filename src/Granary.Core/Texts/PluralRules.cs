namespace Granary.Core.Texts;

/// <summary>
/// CLDR cardinal plurals for the web's shipped languages. As in Intl.PluralRules, round to three decimals
/// and drop trailing zeroes before choosing a category. Thus 1.0 takes the same form as 1.
/// </summary>
internal static class PluralRules
{
    public const string Other = "other";

    public static string Category(string tag, decimal count)
    {
        decimal n = Math.Abs(Math.Round(count, 3, MidpointRounding.AwayFromZero));
        decimal i = decimal.Truncate(n);
        bool whole = n == i;
        return Language(tag) switch
        {
            "en" or "de" or "nl" or "tr" or "sv" or "nb" or "fi" or "hu" or "et" or "el" or "bg" => n == 1 ? "one" : Other,
            "es" or "ca" or "it" or "pt-PT" => n == 1 ? "one" : Millions(i, whole) ? "many" : Other,
            "fr" or "pt" => i is 0 or 1 ? "one" : Millions(i, whole) ? "many" : Other,
            "da" => n == 1 || (!whole && i is 0 or 1) ? "one" : Other,
            "hi" => i == 0 || n == 1 ? "one" : Other,
            "he" => (!whole && i == 0) || n == 1 ? "one" : n == 2 ? "two" : Other,
            "cs" or "sk" => !whole ? "many" : i == 1 ? "one" : i is >= 2 and <= 4 ? "few" : Other,
            "ro" => n == 1 ? "one" : !whole || n == 0 || i % 100 is >= 1 and <= 19 ? "few" : Other,
            "sl" => !whole ? "few" : (i % 100) switch { 1 => "one", 2 => "two", 3 or 4 => "few", _ => Other },
            "hr" => Ending(whole ? i : Fraction(n), Other),
            "ru" or "uk" => whole ? Ending(i, "many") : Other,
            "pl" => !whole ? Other : i == 1 ? "one" : Few(i) ? "few" : "many",
            "lt" => Lithuanian(i, whole),
            "lv" => Latvian(n, whole),
            "ar" => Arabic(n, whole),
            // Indonesian, Malay, Vietnamese, Thai, Japanese, Korean and both Chinese scripts have only "other".
            _ => Other,
        };
    }

    private static bool Millions(decimal i, bool whole) => whole && i != 0 && i % 1_000_000 == 0;

    private static bool Few(decimal i) => i % 10 is >= 2 and <= 4 && i % 100 is not (>= 12 and <= 14);

    private static string Ending(decimal i, string otherwise) =>
        i % 10 == 1 && i % 100 != 11 ? "one" : Few(i) ? "few" : otherwise;

    private static string Lithuanian(decimal i, bool whole)
    {
        if (!whole)
        {
            return "many";
        }
        if (i % 100 is >= 11 and <= 19)
        {
            return Other;
        }
        return (i % 10) switch { 1 => "one", >= 2 => "few", _ => Other };
    }

    private static string Latvian(decimal n, bool whole)
    {
        decimal digits = whole ? n : Fraction(n);
        // The teen exception also applies to exactly two visible fraction digits (0.11, but not 0.111).
        decimal fraction = n % 1;
        bool twoPlaces = fraction * 10 % 1 != 0 && fraction * 100 % 1 == 0;
        if ((whole && n % 10 == 0) || ((whole || twoPlaces) && digits % 100 is >= 11 and <= 19))
        {
            return "zero";
        }
        return digits % 10 == 1 ? "one" : Other;
    }

    // CLDR's f after rounding, without trailing zeroes. Only called with a non-integral count.
    private static decimal Fraction(decimal n)
    {
        decimal digits = (n % 1) * 1000;
        while (digits != 0 && digits % 10 == 0)
        {
            digits /= 10;
        }
        return digits;
    }

    private static string Arabic(decimal n, bool whole)
    {
        if (!whole)
        {
            return Other;
        }
        decimal hundreds = n % 100;
        return n switch
        {
            0 => "zero",
            1 => "one",
            2 => "two",
            _ when hundreds is >= 3 and <= 10 => "few",
            _ when hundreds is >= 11 and <= 99 => "many",
            _ => Other,
        };
    }

    private static string Language(string tag)
    {
        if (tag.Equals("pt-PT", StringComparison.OrdinalIgnoreCase) || tag.Equals("pt_PT", StringComparison.OrdinalIgnoreCase))
        {
            return "pt-PT";
        }
        int dash = tag.IndexOfAny(['-', '_']);
        return (dash < 0 ? tag : tag[..dash]).ToLowerInvariant();
    }
}
