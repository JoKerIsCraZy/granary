using Granary.Core.Api.Admin;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public enum ProblemList
{
    Groups,
    Problems,
    Refusals,
}

/// <summary>One table's cursor trail, as the web's useProblemPage. Only a cursor issued for this view may continue it.</summary>
public sealed record ProblemPage(ProblemList List)
{
    private static readonly int[] Limits = [10, 25, 50, 100];

    private IReadOnlyList<string> Trail { get; init; } = [];

    private string? Next { get; init; }

    public bool HasNext => Next is not null;

    public bool HasPrevious => Trail.Count > 0;

    public bool IsPaged { get; private init; }

    public string Summary { get; private init; } = "";

    public string TruncatedText { get; private init; } = "";

    public bool IsTruncated => TruncatedText.Length > 0;

    public int SizeIndex { get; private init; }

    public IReadOnlyList<string> Sizes => [.. Limits.Select(n => AdminText.Count(n))];

    internal string? Kind { get; init; }

    internal ProblemPage First() => new(List) { SizeIndex = SizeIndex, Kind = Kind };

    internal ProblemPage? Resize(int index) => index >= 0 && index < Limits.Length && index != SizeIndex
        ? First() with { SizeIndex = index } : null;

    internal ProblemPage? Move(int direction) => direction switch
    {
        0 when HasPrevious => First(),
        -1 when HasPrevious => this with { Trail = [.. Trail.Take(Trail.Count - 1)] },
        1 when Next is { } next => this with { Trail = [.. Trail, next] },
        _ => null,
    };

    internal void Include(QueryBuilder query, string prefix)
    {
        query.Add(prefix + "_limit", Limits[SizeIndex]).Add(prefix + "_cursor", Trail.LastOrDefault());
    }

    internal ProblemPage Show(bool paged, AdminPageInfo? page, int rows, long before, long? total, bool truncated)
    {
        string? next = paged && page?.HasMore == true ? page.NextCursor : null;
        if (paged && page?.HasMore == true && (string.IsNullOrEmpty(next) || Trail.Contains(next)))
        {
            throw new HttpRequestException(HttpRequestError.InvalidResponse, "The Insights list does not continue.");
        }
        string summary = total is > 0 ? AppText.Get("web.ui.pagination.summary", ("count", total.Value),
            ("from", AdminText.Count(before + 1)), ("to", AdminText.Count(before + rows)), ("total", AdminText.Count(total.Value))) : "";
        string note = "";
        if (!paged && truncated)
        {
            note = List == ProblemList.Groups
                ? AppText.Get("web.admin.insights.problems.truncated.groups", ("amount", Amount(rows)), ("limit", AdminText.Count(rows)))
                : AppText.Get("web.admin.insights.problems.truncated.newest", ("amount", Amount(rows)), ("limit", AdminText.Count(rows)));
        }
        return this with { Next = next, IsPaged = paged && rows > 0, Summary = summary, TruncatedText = note };
    }

    internal static string Amount(long count) => count switch { 1 => "exactlyOne", 2 => "exactlyTwo", _ => "other" };
}

/// <summary>The filters specific to Problems, plus three independently navigable pages from the same cutoff.</summary>
internal sealed record ProblemOptions
{
    public int Group { get; init; }
    public int Method { get; init; }
    public int Reason { get; init; }
    public string? Client { get; init; }
    public string? Platform { get; init; }
    public string? Device { get; init; }
    public ProblemPage Groups { get; init; } = new(ProblemList.Groups);
    public ProblemPage Problems { get; init; } = new(ProblemList.Problems);
    public ProblemPage Refusals { get; init; } = new(ProblemList.Refusals);

    public ProblemPage Page(ProblemList list) => list switch
    {
        ProblemList.Groups => Groups,
        ProblemList.Problems => Problems,
        _ => Refusals,
    };

    public ProblemOptions With(ProblemPage page) => page.List switch
    {
        ProblemList.Groups => this with { Groups = page },
        ProblemList.Problems => this with { Problems = page },
        _ => this with { Refusals = page },
    };

    public bool HasCursor => Groups.HasPrevious || Problems.HasPrevious || Refusals.HasPrevious;

    public ProblemOptions First() => this with { Groups = Groups.First(), Problems = Problems.First(), Refusals = Refusals.First() };
}
