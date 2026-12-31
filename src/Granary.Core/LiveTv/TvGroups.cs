using System.Text;
using System.Text.RegularExpressions;
using Granary.Core.Api.LiveTv;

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

    /// <summary>
    /// Every group of the lineup, which can be thousands, a page at a time through <paramref name="read"/>. A cursor that does not
    /// move on ends the reading.
    /// </summary>
    public static async Task<IReadOnlyList<TvGroup>> ReadAllAsync(Func<string?, Task<TvGroupPage>> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var groups = new List<TvGroup>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        while (true)
        {
            var page = await read(cursor);
            int before = groups.Count;
            groups.AddRange(page.Items.Where(group => seen.Add(Key(group.Name))));
            if (page.Page is not { HasMore: true, NextCursor: { Length: > 0 } next } || next == cursor || groups.Count == before)
            {
                return groups;
            }
            cursor = next;
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
