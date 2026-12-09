using System.Globalization;
using System.Text;

namespace Granary.Core.Downloads;

/// <summary>
/// The names in the Readable folder (<see cref="ReadableFolder"/>): <c>Movies\Heat (1995).mkv</c> and
/// <c>Series\Breaking Bad\Season 01\S01E02 - Cat's in the Bag.mkv</c>. The folder words stay English whatever language Granary
/// shows: names on disk do not move when the language changes, and other players recognise <c>Season 01</c> and
/// <c>S01E02</c>.
/// </summary>
internal static class ReadableNaming
{
    public const string Folder = "Readable";

    public const string Movies = "Movies";

    public const string Series = "Series";

    // Long enough for any title, short enough that a whole path stays well within what Explorer and other players take.
    private const int MaxLength = 100;
    private const string Untitled = "Untitled";

    /// <summary>
    /// <paramref name="text"/> as Windows can keep it in a name: a colon becomes a dash, a slash, backslash or bar a dash, a
    /// double quote a single one, and <c>? * &lt; &gt;</c> and control characters go; spaces are collapsed, trailing dots and
    /// spaces trimmed, and the name is cut to 100 characters between two characters, never inside one. A device name such as
    /// <c>CON</c> gets <c>_</c> in front, and a name with nothing left is <c>Untitled</c>.
    /// </summary>
    public static string Clean(string? text)
    {
        var name = new StringBuilder((text ?? "").Replace(": ", " - ", StringComparison.Ordinal));
        for (int i = name.Length - 1; i >= 0; i--)
        {
            switch (name[i])
            {
                case ':' or '/' or '\\' or '|':
                    name[i] = '-';
                    break;
                case '"':
                    name[i] = '\'';
                    break;
                case '?' or '*' or '<' or '>':
                    name.Remove(i, 1);
                    break;
                case var c when char.IsControl(c) || char.IsWhiteSpace(c):
                    name[i] = ' ';
                    break;
            }
        }
        string cut = Cut(string.Join(' ', name.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        string clean = cut.Trim().TrimEnd('.', ' ');
        if (clean.Length == 0)
        {
            return Untitled;
        }
        return DownloadPaths.IsDeviceName(clean) ? "_" + clean : clean;
    }

    /// <summary>A film's name: its title, and its year when the server said it (<c>Heat (1995)</c>).</summary>
    public static string Movie(string? title, int? year) =>
        year is > 0 and < 10000 ? string.Create(CultureInfo.InvariantCulture, $"{Clean(title)} ({year})") : Clean(title);

    /// <summary>An episode's name: <c>S01E02 - Title</c>, or <c>E05 - Title</c> without a season; only its title without a number.</summary>
    public static string Episode(int? season, int? episode, string? title)
    {
        string? number = (season, episode) switch
        {
            ({ } s, { } e) => string.Create(CultureInfo.InvariantCulture, $"S{s:00}E{e:00}"),
            (null, { } e) => string.Create(CultureInfo.InvariantCulture, $"E{e:00}"),
            _ => null,
        };
        if (number is null)
        {
            return Clean(title);
        }
        return string.IsNullOrWhiteSpace(title) ? number : $"{number} - {Clean(title)}";
    }

    /// <summary>A season's folder: <c>Season 01</c>.</summary>
    public static string Season(int season) => string.Create(CultureInfo.InvariantCulture, $"Season {season:00}");

    /// <summary>The <paramref name="number"/>th name for a name that is taken: <c>Heat (1995) (2)</c>.</summary>
    public static string Numbered(string name, int number) => string.Create(CultureInfo.InvariantCulture, $"{name} ({number})");

    // The first 100 characters, cut between two of them (a pair of surrogates, or a letter and its accent, stays whole).
    private static string Cut(string name)
    {
        if (name.Length <= MaxLength)
        {
            return name;
        }
        int length = 0;
        var elements = StringInfo.GetTextElementEnumerator(name);
        while (elements.MoveNext())
        {
            int next = elements.ElementIndex + elements.GetTextElement().Length;
            if (next > MaxLength)
            {
                break;
            }
            length = next;
        }
        return name[..length];
    }
}
