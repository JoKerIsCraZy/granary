using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed record TaskHistoryRow(TaskExecution Entry)
{
    public string Id => Entry.Id;
    public string Started => TaskWords.At(Entry.StartedAt);
    public string Duration => TaskWords.Duration(Entry.DurationMs);
    public string Status => TaskWords.Status(Entry);
    public string Details => TaskWords.Details(Entry);
}

public static partial class TaskWords
{
    public static IEnumerable<(string Title, string Value)> Measures(TaskMetrics metrics)
    {
        yield return (AppText.Get("web.admin.tasks.refreshMetrics.backlog"), AdminText.Count(metrics.Total));
        yield return (AppText.Get("web.admin.tasks.refreshMetrics.due"), AdminText.Count(metrics.Due));
        yield return (AppText.Get("web.admin.tasks.refreshMetrics.processing"), AdminText.Count(metrics.Leased));
        yield return (AppText.Get("web.admin.tasks.refreshMetrics.waitingSince"), At(metrics.OldestDueAt));
        yield return (AppText.Get("web.admin.tasks.refreshMetrics.nextClaimTimeout"), At(metrics.OldestLeaseExpiresAt));
    }

    public static IEnumerable<string> Reasons(TaskMetrics metrics) =>
        (metrics.ReasonCounts ?? []).OrderByDescending(item => item.Count).Select(item =>
            AppText.Get("web.admin.tasks.refreshMetrics.reasonCount", ("reason", Reason(item.Reason)), ("count", item.Count)));

    public static string Sample(TaskSample item)
    {
        string name = string.IsNullOrEmpty(item.Title) ? AppText.Get("web.admin.tasks.detail.itemFallback") : item.Title;
        if (item.SeasonNumber is { } season && item.EpisodeNumber is { } episode)
        {
            name = AppText.Get("web.admin.tasks.detail.sampleEpisode", ("code", FormattableString.Invariant($"S{season:D2}E{episode:D2}")),
                ("title", name));
        }
        return string.IsNullOrWhiteSpace(item.SeriesTitle) ? name :
            AppText.Get("web.admin.tasks.detail.sampleTitle", ("series", item.SeriesTitle), ("name", name));
    }

    private static string Reason(string code) => code switch
    {
        "episode_incomplete" => AppText.Get("web.admin.tasks.refreshReason.episodeIncomplete"),
        "stale_provider_id" => AppText.Get("web.admin.tasks.refreshReason.staleProviderId"),
        "provider_id_incomplete" => AppText.Get("web.admin.tasks.refreshReason.providerIdIncomplete"),
        "refresh_failure" => AppText.Get("web.admin.tasks.refreshReason.refreshFailure"),
        "core_metadata_incomplete" => AppText.Get("web.admin.tasks.refreshReason.coreMetadataIncomplete"),
        "trailers_requested" => AppText.Get("web.admin.tasks.refreshReason.trailersRequested"),
        "provider_artwork" => AppText.Get("web.admin.tasks.refreshReason.providerArtwork"),
        _ => code,
    };
}
