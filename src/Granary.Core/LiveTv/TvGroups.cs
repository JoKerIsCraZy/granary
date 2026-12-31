using System.Text;
using System.Text.RegularExpressions;

namespace Granary.Core.LiveTv;

/// <summary>How groups are told apart and found by name (the web's <c>lib/tv/groups.ts</c>).</summary>
public static partial class TvGroups
{
    /// <summary>
    /// What makes two names one group, as the server reads a name: composed one way, its ends trimmed and each run of spaces
    /// as one. Case counts: "News" and "news" are two groups.
    /// </summary>
    public static string Key(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Spaces().Replace(name.Normalize(NormalizationForm.FormC).Trim(), " ");
    }

    public static bool IsSame(string? a, string? b) => a is not null && b is not null && Key(a) == Key(b);

    /// <summary>
    /// The entries whose names hold every word of <paramref name="typed"/>, in their order; all of them for nothing typed. Here
    /// case does not count: finding a name is not telling two apart.
    /// </summary>
    public static IReadOnlyList<T> Matching<T>(IReadOnlyList<T> entries, string typed, Func<T, string> name)
    {
        ArgumentNullException.ThrowIfNull(typed);
        string[] words = Key(typed).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? entries
            : [.. entries.Where(entry => Key(name(entry)).ToLowerInvariant() is var text && words.All(word => text.Contains(word, StringComparison.Ordinal)))];
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
