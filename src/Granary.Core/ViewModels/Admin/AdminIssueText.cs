using Granary.Core.Api.Admin;
using Granary.Core.Api.Images;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Issues;

namespace Granary.Core.ViewModels.Admin;

/// <summary>One report on the admin sheet. Its original words stay separate from the shared timeline.</summary>
public sealed record AdminReportRow(string Id, string Name, string Byline, string Description, string PlaybackHeading,
    IReadOnlyList<IssueFact> Playback, IReadOnlyList<IssueFact> Observations)
{
    public bool HasPlayback => Playback.Count > 0;

    public bool HasObservations => Observations.Count > 0;
}

/// <summary>As the web's pages/admin-issues/IssueSheet.tsx. A relay outcome and a tracker state are different things.</summary>
internal static class AdminIssueText
{
    internal static IssueRow Row(AdminIssue issue, Uri server) => new(issue.Id, IssueText.Title(issue.Target, includeYear: true),
        IssueText.Join(ReportProblemText.Category(issue.Category), issue.Target?.Kind is "movie" or "episode" ? IssueText.Version(issue.Version) : null,
            AppText.Get("web.admin.issues.queue.reportCount", ("count", issue.ReportCount)), IssueText.Date(issue.CreatedAt)),
        issue.Status, issue.LatestDescription ?? "", TrackerState(issue.Tracker?.State), ArtworkUrl.Resolve(server, issue.PosterUrl));

    internal static IssueThread Thread(AdminIssue issue, IReadOnlyList<AdminReportRow> reports) =>
        new(issue.Id, issue.Status, ReportProblemText.Category(issue.Category), IssueText.Title(issue.Target, includeYear: true),
            issue.Target?.ContentId, Facts(issue), "", issue.ResolutionNote ?? "",
            [.. issue.Activity.Select(item => Activity(item, reports))]) { CategoryIcon = AdminIcons.IssueCategory(issue.Category) };

    private static List<IssueFact> Facts(AdminIssue issue)
    {
        var facts = new List<IssueFact>();
        if (issue.Target?.Kind is "movie" or "episode")
        {
            Add(facts, "web.admin.issues.sheet.version", IssueText.Version(issue.Version));
        }
        Add(facts, "web.admin.issues.sheet.reports", NumberText.Grouped(issue.ReportCount));
        Add(facts, "web.admin.issues.sheet.created", IssueText.When(issue.CreatedAt));
        Add(facts, "web.admin.issues.sheet.updated", IssueText.When(issue.UpdatedAt));
        return facts;
    }

    private static IssueUpdate Activity(AdminIssueActivity item, IReadOnlyList<AdminReportRow> reports)
    {
        string reporter = reports.FirstOrDefault(r => r.Id == item.ReportId)?.Name ?? AppText.Get("web.admin.issues.activity.reporter");
        string author = item.Author switch
        {
            "tracker" => item.AuthorName is { Length: > 0 } name ? name : AppText.Get("web.admin.issues.activity.tracker"),
            "reporter" => item.AuthorName is { Length: > 0 } name ? name : reporter,
            _ => IssueText.Author(item),
        };
        string audience = item.Audience switch
        {
            "reporters" => AppText.Get("web.admin.issues.audience.everyone"),
            "report" => AppText.Get("web.admin.issues.audience.oneReporter", ("name", reporter)),
            _ => AppText.Get("web.admin.issues.audience.admins"),
        };
        return IssueText.Update(item, IssueText.Join(author, audience, Relay(item.RelayState)));
    }

    private static string Relay(string? state) => state switch
    {
        "pending" => AppText.Get("web.admin.issues.relay.pending"),
        "sent" => AppText.Get("web.admin.issues.relay.sent"),
        "failed" => AppText.Get("web.admin.issues.relay.failed"),
        "canceled" => AppText.Get("web.admin.issues.relay.canceled"),
        _ => "",
    };

    private static string TrackerState(string? state) => state switch
    {
        "pending" => AppText.Get("web.admin.issues.tracker.state.pending"),
        "sent" => AppText.Get("web.admin.issues.tracker.state.sent"),
        "failed" => AppText.Get("web.admin.issues.tracker.state.failed"),
        "unsupported" => AppText.Get("web.admin.issues.tracker.state.unsupported"),
        "detached" => AppText.Get("web.admin.issues.tracker.state.detached"),
        _ => "",
    };

    internal static IReadOnlyList<IssueFact> Tracker(AdminIssueTracker? tracker, bool linked)
    {
        if (tracker is null || tracker.State == "none")
        {
            return [];
        }
        var facts = new List<IssueFact>();
        Add(facts, "web.admin.issues.sheet.trackerState", TrackerState(tracker.State));
        if (!linked)
        {
            Add(facts, "web.admin.issues.sheet.trackerId", tracker.ExternalId);
        }
        Add(facts, "web.admin.issues.sheet.trackerSynced", IssueText.When(tracker.SyncedAt));
        if (tracker.LastError is { Length: > 0 } error)
        {
            facts.Add(new("", AppText.Get("web.admin.issues.sheet.trackerError", ("error", error))));
        }
        return facts;
    }

    internal static IReadOnlyList<IssueFact> Files(AdminIssue issue)
    {
        var facts = new List<IssueFact>();
        foreach (var file in issue.Files)
        {
            string label = IssueText.Join(file.LibraryName, file.Label, file.Present ? null : AppText.Get("web.admin.issues.sheet.fileMissing"));
            facts.Add(new(label, file.FilePath ?? ""));
        }
        facts.AddRange(issue.FolderPaths.Select(path => new IssueFact("", path)));
        return facts;
    }

    internal static AdminReportRow Report(AdminIssueReport report)
    {
        string author = report.ReporterName is { Length: > 0 } name ? name : AppText.Get("web.admin.issues.activity.reporter");
        string date = IssueText.When(report.CreatedAt);
        if (report.PositionMs is { } position)
        {
            date = AppText.Get("web.admin.issues.sheet.reportedAtPosition", ("date", date), ("position", IssueText.Clock(position)));
        }
        var playbackDetails = new List<IssueFact>();
        if (report.PlaybackContext is { } playback)
        {
            AddPlayback(playbackDetails, playback);
        }
        var facts = new List<IssueFact>();
        if (report.ClientObservations is { } observations)
        {
            Add(facts, "web.admin.issues.observations.decodeEngine", observations.DecodeEngine);
            if (observations.DroppedFrames is >= 0 and var dropped)
            {
                Add(facts, "web.admin.issues.observations.droppedFrames", NumberText.Digits(dropped));
            }
            if (observations.SubtitleDelayMs is { } delay)
            {
                Add(facts, "web.admin.issues.observations.subtitleDelay", AppText.Get("web.admin.issues.observations.ms", ("ms", delay)));
            }
        }
        return new AdminReportRow(report.Id, author, IssueText.Join(date, Relay(report.RelayState)),
            report.Description is { Length: > 0 } text ? text : AppText.Get("web.admin.issues.sheet.noDescription"),
            AppText.Get(report.PlaybackContext?.Ended == true ? "web.admin.issues.sheet.playbackEnded" : "web.admin.issues.sheet.playback"),
            playbackDetails, facts);
    }

    private static void AddPlayback(List<IssueFact> facts, AdminIssuePlayback playback)
    {
        Add(facts, "web.admin.issues.playback.session", playback.SessionId);
        Add(facts, "web.admin.issues.playback.playMethod", playback.PlayMethod);
        Add(facts, "web.admin.issues.playback.client", AdminText.Client(playback.ClientName, playback.ClientVersion, playback.ClientBuild));
        Add(facts, "web.admin.issues.playback.platform", playback.DevicePlatform);
        Add(facts, "web.admin.issues.playback.adaptation", string.Join(", ", playback.AdaptationReasons));
        Add(facts, "web.admin.issues.playback.planId", playback.PlanId);
        Add(facts, "web.admin.issues.playback.videoDecision", playback.VideoDecision);
        Add(facts, "web.admin.issues.playback.audioDecision", playback.AudioDecision);
        if (playback.Subtitle is { } subtitle)
        {
            Add(facts, "web.admin.history.detail.row.subtitles",
                IssueText.Join(subtitle.Language?.ToUpperInvariant(), AdminSessionText.Codec(subtitle.Codec), subtitle.Format?.ToUpperInvariant()));
        }
        if (playback.AudioTrackIndex is { } index)
        {
            Add(facts, "web.admin.issues.playback.audioTrack", NumberText.Digits(index));
        }
        Add(facts, "web.admin.issues.playback.targetResolution", playback.TargetResolution);
        Add(facts, "web.admin.issues.playback.targetVideo", playback.TargetVideoCodec);
        Add(facts, "web.admin.issues.playback.targetAudio", playback.TargetAudioCodec);
        if (playback.TargetBitrateKbps is > 0 and var bitrate)
        {
            Add(facts, "web.admin.issues.playback.targetBitrate", AppText.Get("web.admin.issues.playback.kbps", ("kbps", bitrate)));
        }
        Add(facts, "web.admin.issues.playback.container", playback.OutputContainer);
        Add(facts, "web.admin.issues.playback.protocol", playback.OutputProtocol);
        Add(facts, "web.admin.issues.playback.hardwareAccel", playback.HardwareAccel);
        Add(facts, "web.admin.issues.playback.toneMap", playback.ToneMapMode);
        Add(facts, "web.admin.issues.playback.endReason", playback.EndReason);
    }

    private static void Add(List<IssueFact> facts, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            facts.Add(new(AppText.Get(key), value));
        }
    }
}
