using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Granary.Core.Texts;

namespace Granary.Core.LiveTv;

/// <summary>
/// The letters a channel's tile shows in place of a logo (the web's <c>components/tv/channelName.ts</c>): the first of each of
/// the name's first two words, or the first two of its only one.
/// </summary>
public static partial class TvMonogram
{
    private const string Open = "([{<«（【「『〔［";
    private const string Close = ")]}>»）】」』〕］";
    private const int Joiner = 0x200D;

    /// <summary>"NH" for "(ABC 12) | Nature Hour"; "?" for a name without a letter.</summary>
    public static string Of(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var words = Words(DistinguishingPart(name));
        string letters = words.Count switch
        {
            0 => "",
            1 => Leading(words[0], 2),
            _ => Leading(words[0], 1) + Leading(words[1], 1),
        };
        return letters.Length == 0 ? "?" : letters.ToUpper(AppText.Language.Culture);
    }

    // The part of the name that tells the channel from its neighbours. A source often puts the same thing on each: a group
    // before a "|", a bracketed tag, a two-letter region before a colon, a quality tag after a "|". "ZZ | Daily News | HD" is
    // "Daily News"; a name that is nothing but such parts keeps them.
    private static string DistinguishingPart(string name)
    {
        var pieces = name.Split('|').Where(HasWord).ToList();
        while (pieces.Count > 1)
        {
            string last = pieces[^1].Trim();
            if (HasWord(WithoutLeadingBrackets(last)) && !VariantTag().IsMatch(last))
            {
                break;
            }
            pieces.RemoveAt(pieces.Count - 1);
        }
        string part = pieces.Count > 0 ? pieces[^1] : "";
        string unbracketed = WithoutLeadingBrackets(part);
        string rest = HasWord(unbracketed) ? unbracketed : part;
        string named = RegionPrefix().Replace(rest, "");
        return HasWord(named) ? named : rest;
    }

    private static string WithoutLeadingBrackets(string text)
    {
        string rest = text.TrimStart();
        while (rest.Length > 0 && Open.IndexOf(rest[0], StringComparison.Ordinal) is >= 0 and var kind)
        {
            int depth = 0;
            int end = -1;
            for (int at = 0; at < rest.Length && end < 0; at++)
            {
                if (rest[at] == Open[kind])
                {
                    depth++;
                }
                else if (rest[at] == Close[kind] && --depth == 0)
                {
                    end = at;
                }
            }
            if (end < 0)
            {
                // A bracket that never closes is not a bracketed part.
                break;
            }
            rest = rest[(end + 1)..].TrimStart();
        }
        return rest;
    }

    private static string Leading(string text, int count)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        string leading = "";
        while (count-- > 0 && elements.MoveNext())
        {
            leading += elements.GetTextElement();
        }
        return leading;
    }

    // Letters and digits, with the marks and joiners that belong to them. By runes: a regex sees a letter beyond the first
    // 65,536 characters, as rarer Chinese ones are, as two halves that are no letters.
    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsLetterOrNumber(rune) || (word.Length > 0 && (IsMark(rune) || rune.Value == Joiner)))
            {
                word.Append(rune.ToString());
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }
        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }
        return words;
    }

    private static bool HasWord(string text) => text.EnumerateRunes().Any(IsLetterOrNumber);

    private static bool IsLetterOrNumber(Rune rune) => Rune.IsLetter(rune) || Rune.IsNumber(rune);

    private static bool IsMark(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    // A tag for quality or a variant of a channel, which says nothing of which channel it is.
    [GeneratedRegex(@"^(?:[UFS]?HD|SD|[248]K|HDR(?:10)?|HEVC|H\.?26[45]|(?:480|576|720|1080|2160)[pi]?|\d{2,3}\s?fps|RAW|VIP|BACKUP|\+\s?\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VariantTag();

    // Two letters and a colon at the start: a region before the name, as in "ZZ: Name".
    [GeneratedRegex(@"^\s*\p{L}{2}\s*:\s*(?=\S)")]
    private static partial Regex RegionPrefix();
}
