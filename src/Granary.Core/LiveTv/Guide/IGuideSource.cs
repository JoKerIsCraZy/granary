using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Guide;

/// <summary>Where the guide reads from: the page that shows it.</summary>
internal interface IGuideSource
{
    /// <summary>Now, by the server's clock.</summary>
    DateTimeOffset Now { get; }

    /// <summary>The profile's lineup as the last answer or event named it; null until then.</summary>
    string? LineupRevision { get; }

    Task<TvGuidePage> ReadGuideAsync(TvFilter filter, GuideSpan span, int offset, string? cursor, int limit, CancellationToken cancellationToken);

    /// <summary>Where a channel stands in the list of <paramref name="filter"/>; null when that has not got it.</summary>
    Task<TvListPosition?> FindRowAsync(TvFilter filter, string channelId, CancellationToken cancellationToken);
}
