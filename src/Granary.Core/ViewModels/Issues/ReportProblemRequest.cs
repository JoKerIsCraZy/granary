namespace Granary.Core.ViewModels.Issues;

/// <summary>A version a report can name: a file by its id and label, or all versions (<see cref="FileId"/> null).</summary>
public sealed record ReportVersionChoice(string? FileId, string Label);

/// <summary>
/// What a title's page hands the report dialog, as the web's ActionBar.tsx hands ReportProblemDialog its target, subject,
/// versions and the version picked on the page.
/// </summary>
/// <param name="Kind"><c>movie</c>, <c>series</c>, <c>season</c> or <c>episode</c>.</param>
/// <param name="Subject">The title as the dialog names it, such as "1883 · S01E02 · Behind Us, a Cliff".</param>
/// <param name="Versions">The title's files, for a movie or an episode; the picker shows for two or more.</param>
/// <param name="PickedFileId">The file picked on the page; null when none was.</param>
public sealed record ReportProblemRequest(string Kind, string ContentId, string Subject, IReadOnlyList<ReportVersionChoice> Versions, string? PickedFileId);
