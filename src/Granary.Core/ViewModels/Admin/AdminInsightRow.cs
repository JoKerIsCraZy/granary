using System.Globalization;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>A closed session or a group of refused attempts, as the web's admin-insights/ProblemsLists.tsx.</summary>
/// <param name="Version">The client's version with its build, under its name; empty when the server sent neither.</param>
public sealed record AdminInsightRow(string? SessionId, string When, string Kind, int Series, string Title, string Subtitle,
    string Who, string Profile, string Client, string Device, string Method, string Evidence, string Count, string Version = "")
{
    public bool CanOpen => SessionId is { Length: > 0 };

    internal static AdminInsightRow Of(AdminProblem row, TimeZoneInfo zone)
    {
        string subtitle = "";
        string title = TitleOf(row.Title, row.MediaItemId);
        if (!string.IsNullOrWhiteSpace(row.SeriesTitle))
        {
            string code = row.SeasonNumber is { } season && row.EpisodeNumber is { } episode
                ? AppText.Get("web.admin.users.detail.common.episodeCode",
                    ("season", season.ToString("D2", CultureInfo.InvariantCulture)), ("episode", episode.ToString("D2", CultureInfo.InvariantCulture)))
                : "";
            subtitle = Join(code, row.Title == row.SeriesTitle ? null : row.Title);
            title = row.SeriesTitle;
        }
        string evidence = row.Kind switch
        {
            "heavy_buffering" => Stalled(row),
            "failed_start" when string.IsNullOrEmpty(row.FailureClassification) && row.EndReason == "aborted" =>
                AppText.Get("web.admin.insights.problems.evidence.serverEnded"),
            "failed_start" => AppText.Get("web.admin.insights.problems.evidence.playerError",
                ("classification", row.FailureClassification ?? AppText.Get("web.admin.insights.problems.group.unknown"))),
            "ended_before_picture" when row.StartedAt is { } start && row.EndedAt is { } end =>
                AppText.Get("web.admin.insights.problems.evidence.noPicture", ("duration", Milliseconds((end - start).TotalMilliseconds))),
            _ => AdminText.None,
        };
        return new(row.SessionId, Timestamp(row.StartedAt, zone), Label(row.Kind), ColorIndex(row.Kind), title, subtitle,
            row.UserName ?? AdminText.None, row.ProfileName == row.UserName ? "" : row.ProfileName ?? "",
            DisplayName(row.ClientName), DeviceName(row.DeviceModel, row.DevicePlatform),
            string.IsNullOrEmpty(row.PlayMethod) ? AdminText.None : AdminPlayMethod.Label(row.PlayMethod), evidence, "",
            AdminText.AppVersion(row.ClientVersion, row.ClientBuild));
    }

    internal static AdminInsightRow Of(AdminRefusal row, TimeZoneInfo zone) =>
        new(null, Timestamp(row.LastAt, zone), Label(row.Kind), ColorIndex(row.Kind), TitleOf(row.Title, row.MediaItemId), "",
            row.UserName ?? AdminText.None, row.ProfileName == row.UserName ? "" : row.ProfileName ?? "",
            DisplayName(row.ClientName), DeviceName(row.DeviceModel, row.DevicePlatform), "", Reason(row.Reason), AdminText.Count(row.Count),
            AdminText.AppVersion(row.ClientVersion, row.ClientBuild));

    internal static string Reason(string? code)
    {
        string key = "web.admin.insights.problems.reason." + code;
        if (TextCatalog.Embedded(AppLanguage.English).Contains(key))
        {
            return AppText.Get(key);
        }
        string label = code == "subtitle_artifact_unavailable" ? AppText.Get("web.player.watch.subtitleTrackUnusable")
            : AppText.Get("web.player.watch.playbackUnavailable");
        return string.IsNullOrEmpty(code) ? label : $"{label} ({code})";
    }

    internal static string DisplayName(string? name) => name is null or "" or "Unknown"
        ? AppText.Get("web.admin.insights.problems.group.unknown") : name;

    private static string DeviceName(string? model, string? platform) => Join(model == "Unknown" ? null : model, platform == "Unknown" ? null : platform);

    private static string TitleOf(string? title, string? id) =>
        !string.IsNullOrWhiteSpace(title) ? title : !string.IsNullOrWhiteSpace(id) ? id : AdminText.None;

    internal static string Join(params string?[] values) => string.Join(" · ", values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct());

    internal static string Timestamp(DateTimeOffset? date, TimeZoneInfo zone) =>
        date is { } instant ? DateText.DateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime, seconds: false, medium: true) : AdminText.None;

    private static string Stalled(AdminProblem row)
    {
        double total = (double)row.StallTotalMs + row.PlayedMs;
        return AppText.Get("web.admin.insights.problems.evidence.stalled", ("stall", Milliseconds(row.StallTotalMs)),
            ("played", Milliseconds(row.PlayedMs)), ("share", NumberText.Decimal(total > 0 ? row.StallTotalMs * 100d / total : 0, 1, 0)));
    }

    private static string Milliseconds(double ms) => Duration(Math.Round(Math.Max(0, ms) / 1000d, MidpointRounding.AwayFromZero));

    internal static string Duration(double? seconds)
    {
        if (seconds is null)
        {
            return AdminText.None;
        }
        long s = (long)Math.Max(0, seconds.Value);
        return s switch
        {
            >= 3600 => AppText.Get("web.admin.history.duration.hoursMinutes", ("hours", s / 3600), ("minutes", s % 3600 / 60)),
            >= 60 => AppText.Get("web.admin.history.duration.minutesSeconds", ("minutes", s / 60), ("seconds", s % 60)),
            _ => AppText.Get("web.admin.history.duration.seconds", ("seconds", s)),
        };
    }

    private static int ColorIndex(string kind) => kind switch
    {
        "failed_start" or "fault" => 0,
        "heavy_buffering" or "not_supported" => 1,
        _ => 2,
    };

    internal static string Label(string kind) => kind switch
    {
        "failed_start" => AppText.Get("web.admin.insights.problems.kind.failedStart"),
        "heavy_buffering" => AppText.Get("web.admin.insights.problems.kind.heavyBuffering"),
        "ended_before_picture" => AppText.Get("web.admin.insights.problems.kind.endedBeforePicture"),
        "not_supported" => AppText.Get("web.admin.insights.problems.kind.notSupported"),
        "policy" => AppText.Get("web.admin.insights.problems.kind.policy"),
        "fault" => AppText.Get("web.admin.insights.problems.kind.fault"),
        _ => AppText.Get("web.admin.insights.problems.group.unknown"),
    };
}

public sealed record ProblemGroupRow(string Key, string Label, bool CanFilter, string Sessions, string Pictured, string Failed,
    string Ended, string Buffering, string Refused);

public sealed record ProblemChip(string Field, string Label)
{
    public string Remove => AppText.Get("web.admin.history.filter.removeChip", ("label", Label));
}

public sealed record ProblemCard(string Title, string Value, string Subtitle, string? Kind, string Extra = "", string? ExtraKind = null,
    bool Warning = false, string? Hint = null)
{
    public bool CanSelect => Kind is not null;
    public bool CanSelectExtra => ExtraKind is not null;
    public bool HasSubtitle => Subtitle.Length > 0;

    /// <summary>The "i" after a subtitle the tooltip explains.</summary>
    public string SubtitleIcon => Hint is null ? "" : "Info";
    public bool HasExtra => Extra.Length > 0;
}
