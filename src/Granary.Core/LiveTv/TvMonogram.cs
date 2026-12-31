using System.Globalization;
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

    /// <summary>"NH" for "(ABC 12) | Nature Hour"; "?" for a name without a letter.</summary>
    public static string Of(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var words = Word().Matches(DistinguishingPart(name));
        string letters = words.Count switch
        {
            0 => "",
            1 => Leading(words[0].Value, 2),
            _ => Leading(words[0].Value, 1) + Leading(words[1].Value, 1),
        };
        return letters.Length == 0 ? "?" : letters.ToUpper(AppText.Language.Culture);
    }

    // The part of the name that tells the channel from its neighbours. A source often puts the same thing on each: a group
    // before a "|", a bracketed tag, a two-letter region before a colon, a quality tag after a "|". "ZZ | Daily News | HD" is
    // "Daily News"; a name that is nothing but such parts keeps them.
    private static string DistinguishingPart(string name)
    {
        var pieces = name.Split('|').Where(piece => Word().IsMatch(piece)).ToList();
        while (pieces.Count > 1)
        {
            string last = pieces[^1].Trim();
            if (Word().IsMatch(WithoutLeadingBrackets(last)) && !VariantTag().IsMatch(last))
            {
                break;
            }
            pieces.RemoveAt(pieces.Count - 1);
        }
        string part = pieces.Count > 0 ? pieces[^1] : "";
        string unbracketed = WithoutLeadingBrackets(part);
        string rest = Word().IsMatch(unbracketed) ? unbracketed : part;
        string named = RegionPrefix().Replace(rest, "");
        return Word().IsMatch(named) ? named : rest;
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

    // Letters and digits, with the marks and joiners that belong to them.
    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}\p{M}\u200D]*")]
    private static partial Regex Word();

    // A tag for quality or a variant of a channel, which says nothing of which channel it is.
    [GeneratedRegex(@"^(?:[UFS]?HD|SD|[248]K|HDR(?:10)?|HEVC|H\.?26[45]|(?:480|576|720|1080|2160)[pi]?|\d{2,3}\s?fps|RAW|VIP|BACKUP|\+\s?\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VariantTag();

    // Two letters and a colon at the start: a region before the name, as in "ZZ: Name".
    [GeneratedRegex(@"^\s*\p{L}{2}\s*:\s*(?=\S)")]
    private static partial Regex RegionPrefix();
}
