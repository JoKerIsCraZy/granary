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

    internal static InsightSection Recent(InsightJobHistory history)
    {
        string completed = AppText.Get("granary.admin.subtitleJobs.completed") + "  " + Number(history.Completed);
        string failed = AppText.Get("granary.admin.subtitleJobs.failed") + "  " + Number(history.Failed);
        var languages = (history.Languages ?? []).Select(l => l.Language + "  " + Number(l.Completed));
        return new(Join(completed, failed), [.. (history.Recent ?? []).Select(j =>
            new InsightRow(Join(j.Title, j.Requester), [Join(j.Language, j.Status)]))],
            string.Join(" · ", languages), Empty: AppText.Get("granary.admin.subtitleJobs.empty"));
    }

    internal static InsightSection Jobs(InsightJobs jobs) =>
        new($"{AppText.Get("granary.admin.subtitleJobs.title")}   {Number(jobs.Total)}",
            [.. (jobs.Items ?? []).Select(j => new InsightRow(Join(j.Title, j.Requester),
                [Join(j.Language, j.Status), j.Progress is { } p ? Percent(p) : AdminText.None], j.Progress))],
            Empty: AppText.Get("web.ui.select.noResults"));
}
