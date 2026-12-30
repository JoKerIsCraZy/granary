using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    internal static InsightReport History(InsightHistory history, TimeZoneInfo zone) => new([],
    [
        new("", [.. (history.Items ?? []).Select(s => new InsightRow(Join(s.SeriesTitle, s.MediaTitle),
            [Join(s.Username, s.ProfileName), s.DevicePlatform ?? AdminText.None, AdminPlayMethod.Label(s.PlayMethod == "direct_play" ? "direct" : s.PlayMethod ?? ""),
                Stamp(s.StartedAt, zone)]))], Headers: [AppText.Get("web.admin.history.column.media"), AppText.Get("web.admin.history.column.user"),
            AppText.Get("web.admin.history.column.client"), AppText.Get("web.admin.history.column.method"),
            AppText.Get("web.admin.history.detail.field.started")], Wide: true),
    ], Title: Text("action.history"));

    internal static InsightSection Recent(InsightJobHistory history, TimeZoneInfo zone)
    {
        string completed = AppText.Get("granary.admin.subtitleJobs.completed") + "  " + Number(history.Completed);
        string failed = AppText.Get("granary.admin.subtitleJobs.failed") + "  " + Number(history.Failed);
        string languages = string.Join(" · ", (history.Languages ?? []).Select(l => JobLanguage(l.Language) + "  " + Number(l.Completed)));
        return new(Join(completed, failed), [.. (history.Recent ?? []).Select(j => JobRow(j, zone, queue: false))],
            languages.Length == 0 ? null : AppText.Get("granary.admin.subtitleJobs.languages") + "  " + languages,
            Empty: AppText.Get("granary.admin.subtitleJobs.empty"));
    }

    internal static InsightSection Jobs(InsightJobs jobs, TimeZoneInfo zone) =>
        new($"{AppText.Get("granary.admin.subtitleJobs.title")}   {Number(jobs.Total)}",
            [.. (jobs.Items ?? []).Select(j => JobRow(j, zone, queue: true))], Empty: AppText.Get("web.ui.select.noResults"));

    private static string JobLanguage(string? language) => string.IsNullOrWhiteSpace(language)
        ? AppText.Get("granary.admin.subtitleJobs.auto") : Player.TrackText.LanguageName(language);

    private static InsightRow JobRow(InsightJob job, TimeZoneInfo zone, bool queue)
    {
        bool active = queue && job.Status is "running" or "pending";
        string name = string.IsNullOrWhiteSpace(job.Title)
            ? AppText.Get("granary.admin.subtitleJobs.file", ("id", job.MediaFileId ?? AdminText.None)) : job.Title;
        if (job.Season is { } season && job.Episode is { } episode)
        {
            name = Join(name, AppText.Get("web.admin.dashboard.widgets.nowPlaying.episodeFallback",
                ("season", Number(season)), ("episode", Number(episode))));
        }
        string status = job.Status switch
        {
            "pending" => AppText.Get("web.admin.common.taskStatus.queued"),
            "running" => AppText.Get("web.admin.common.taskStatus.running"),
            "failed" => AppText.Get("web.admin.common.taskStatus.failed"),
            "completed" => AppText.Get("web.admin.common.taskStatus.completed"),
            _ => job.Status ?? AdminText.None,
        };
        string? kind = job.Kind switch
        {
            "translate" => AppText.Get("granary.admin.subtitleJobs.translate"),
            "transcribe" => AppText.Get("granary.admin.subtitleJobs.transcribe"),
            "transcribe_translate" => AppText.Get("granary.admin.subtitleJobs.both"),
            _ => job.Kind,
        };
        string requester = string.IsNullOrWhiteSpace(job.Requester)
            ? AppText.Get("granary.admin.subtitleJobs.unknownRequester")
            : AppText.Get("granary.admin.subtitleJobs.requester", ("name", job.Requester));
        double? rate = active ? Math.Clamp(job.Progress ?? 0, 0, 1) : null;
        return new(name, [status, rate is { } p ? Percent(p) : ""], rate)
        {
            Detail = Join(kind, JobLanguage(job.Language), requester, active || job.UpdatedAt is null ? null : Stamp(job.UpdatedAt, zone)),
            JobId = active && !string.IsNullOrWhiteSpace(job.Id) && job.Id is not ("." or "..") ? job.Id : null,
        };
    }
}
