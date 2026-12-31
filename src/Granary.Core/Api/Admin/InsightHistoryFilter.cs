using System.Globalization;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>A playback-history link carries the report's actual time interval, including its exclusive end.</summary>
public sealed record InsightHistoryFilter(DateTimeOffset? From, DateTimeOffset? To, string? LibraryId, string? UserId,
    string? ProfileId = null, string? MediaItemId = null, string? SeriesId = null, string? ClientName = null,
    string? DevicePlatform = null, string? SourceVideoCodec = null, string? AdaptationReason = null,
    string? PlayMethod = null, bool SubtitleBurnIn = false, bool SiloDirect = false)
{
    internal QueryBuilder Apply(QueryBuilder query) => query
        .Add("library_id", LibraryId).Add("user_id", UserId).Add("profile_id", ProfileId)
        .Add("media_item_id", MediaItemId).Add("series_id", SeriesId)
        .Add("client_name", ClientName).Add("device_platform", DevicePlatform)
        .Add("source_video_codec", SourceVideoCodec).Add("adaptation_reason", AdaptationReason)
        .Add("play_method", PlayMethod).AddFlag("subtitle_burn_in", SubtitleBurnIn)
        .Add("media_transport", SiloDirect ? "direct" : null)
        .Add("started_after", From?.ToString("O", CultureInfo.InvariantCulture))
        .Add("started_before", To?.ToString("O", CultureInfo.InvariantCulture));
}
