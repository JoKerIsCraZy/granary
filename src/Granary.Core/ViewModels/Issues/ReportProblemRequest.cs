using Granary.Core.Api.Issues;

namespace Granary.Core.ViewModels.Issues;

/// <summary>A version a report can name: a file by its id and label, or all versions (<see cref="FileId"/> null).</summary>
public sealed record ReportVersionChoice(string? FileId, string Label);

/// <summary>The playing version and the moment the viewer opened the report. They stay the same through retries.</summary>
public sealed record ReportPlayback(string SessionId, string FileId, long PositionMs, IssueClientObservations Observations);

/// <summary>
/// What a title page or the player hands the report dialog, as the web's ActionBar.tsx and WatchIssueReport.tsx do.
/// </summary>
/// <param name="Kind"><c>movie</c>, <c>series</c>, <c>season</c> or <c>episode</c>.</param>
/// <param name="Subject">The title as the dialog names it, such as "1883 · S01E02 · Behind Us, a Cliff".</param>
/// <param name="Versions">The title's files, for a movie or an episode; the picker shows for two or more.</param>
/// <param name="PickedFileId">The file picked on the page; null when none was.</param>
/// <param name="Playback">The player fixes the version and includes its playback details. A page leaves them out.</param>
public sealed record ReportProblemRequest(string Kind, string ContentId, string Subject, IReadOnlyList<ReportVersionChoice> Versions,
    string? PickedFileId, ReportPlayback? Playback = null);
