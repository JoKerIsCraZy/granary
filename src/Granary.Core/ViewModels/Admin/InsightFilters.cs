using Granary.Core.Api.Catalog;

namespace Granary.Core.ViewModels.Admin;

/// <summary>The web's shared time window and scope (admin-insights/insightsHelpers.ts).</summary>
public sealed record InsightFilters(string Range, string? Zone, string? From, string? To, string? LibraryId, string? UserId)
{
    internal TimeZoneInfo DisplayZone(TimeProvider time, string? reported = null) =>
        (Zone ?? reported) is { } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : time.LocalTimeZone;

    internal QueryBuilder Query(bool refresh, bool account = true, bool utc = false, bool library = true) =>
        new QueryBuilder().Add("range", Range).Add("tz", Zone)
            .Add("from_date", Range == "custom" ? From : null).Add("to_date", Range == "custom" ? To : null)
            .Add("library_id", utc || !library ? null : LibraryId).Add("user_id", utc || !account ? null : UserId)
            .AddFlag("refresh", refresh);
}

public enum InsightTab
{
    Activity, Playback, Problems, Titles, Library, People, Devices, Bandwidth, Downloads, Ai,
}

/// <summary>What the Downloads tab lists: every file sent, those still being sent, or those sent about as fast as they play.</summary>
public enum InsightDownloadsView
{
    All, Active, PlaybackSpeed,
}

public sealed record InsightRequest(InsightTab Tab, InsightFilters Filters, string? Sort = null, string? Search = null, bool Ascending = false, int MinimumSessions = 5,
    InsightDownloadsView Downloads = InsightDownloadsView.All);
