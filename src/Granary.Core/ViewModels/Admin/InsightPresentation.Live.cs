using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    internal static InsightReport History(InsightHistory history, TimeZoneInfo zone) => new([],
    [
        new("", [.. (history.Items ?? []).Select(s => HistoryRow(s, zone))], Headers: [AppText.Get("web.admin.history.column.media"), AppText.Get("web.admin.history.column.user"),
            AppText.Get("web.admin.history.column.client"), AppText.Get("web.admin.history.column.method"),
            AppText.Get("web.admin.history.detail.field.started")], Wide: true) { EmptyIcon = "History" },
    ], Title: Text("action.history"));

    private static InsightRow HistoryRow(InsightSession session, TimeZoneInfo zone)
    {
        // As the web's HistoryTableRow: the app over its platform and version, the method over the Silo Direct badge.
        string client = First(session.ClientName) ?? AdminText.None;
        string method = AdminPlayMethod.Label(session.PlayMethod == "direct_play" ? "direct" : session.PlayMethod ?? "");
        return new(Join(session.SeriesTitle, session.MediaTitle),
            [Join(session.Username, session.ProfileName), client, method, Stamp(session.StartedAt, zone)])
        {
            Stacked =
            [
                null,
                Named(client, Join(session.DevicePlatform, AdminText.AppVersion(session.ClientVersion, session.ClientBuild))),
                AdminText.IsSiloDirect(session.MediaTransport)
                    ? Cell(method) with { Badge = AppText.Get("web.player.routeBadge.siloDirect") } : null,
                null,
            ],
        };
    }

    internal static InsightSection Recent(InsightJobHistory history, TimeZoneInfo zone)
    {
        string completed = AppText.Get("web.admin.subtitleJobs.completed") + "  " + Number(history.Completed);
        string failed = AppText.Get("web.admin.subtitleJobs.failed") + "  " + Number(history.Failed);
        string languages = string.Join(" · ", (history.Languages ?? []).Select(l => JobLanguage(l.Language) + "  " + Number(l.Completed)));
        return new(Join(completed, failed), [.. (history.Recent ?? []).Select(j => JobRow(j, zone, queue: false))],
            languages.Length == 0 ? null : AppText.Get("web.admin.subtitleJobs.languages") + "  " + languages,
            Empty: AppText.Get("web.admin.subtitleJobs.empty"));
    }

    internal static InsightSection Jobs(InsightJobs jobs, TimeZoneInfo zone) =>
        new($"{AppText.Get("web.admin.subtitleJobs.title")}   {Number(jobs.Total)}",
            [.. (jobs.Items ?? []).Select(j => JobRow(j, zone, queue: true))], Empty: AppText.Get("web.ui.select.noResults"));

    private static string JobLanguage(string? language) => string.IsNullOrWhiteSpace(language)
        ? AppText.Get("web.admin.subtitleJobs.auto") : Player.TrackText.LanguageName(language);

    private static InsightRow JobRow(InsightJob job, TimeZoneInfo zone, bool queue)
    {
        bool active = queue && job.Status is "running" or "pending";
        string name = string.IsNullOrWhiteSpace(job.Title)
            ? AppText.Get("web.admin.subtitleJobs.file", ("id", job.MediaFileId ?? AdminText.None)) : job.Title;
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
            "translate" => AppText.Get("web.admin.subtitleJobs.translate"),
            "transcribe" => AppText.Get("web.admin.subtitleJobs.transcribe"),
            "transcribe_translate" => AppText.Get("web.admin.subtitleJobs.both"),
            _ => job.Kind,
        };
        string requester = string.IsNullOrWhiteSpace(job.Requester)
            ? AppText.Get("web.admin.subtitleJobs.unknownRequester")
            : AppText.Get("web.admin.subtitleJobs.requester", ("name", job.Requester));
        double? rate = active ? Math.Clamp(job.Progress ?? 0, 0, 1) : null;
        return new(name, [status, rate is { } p ? Percent(p) : ""], rate)
        {
            Detail = Join(kind, JobLanguage(job.Language), requester, active || job.UpdatedAt is null ? null : Stamp(job.UpdatedAt, zone)),
            JobId = active && !string.IsNullOrWhiteSpace(job.Id) && job.Id is not ("." or "..") ? job.Id : null,
        };
    }
}
