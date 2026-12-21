namespace Granary.Core.Api.Subtitles;

/// <summary>Every operation, including quota, belongs to the viewer who opened the player.</summary>
internal sealed record SubtitleAiViewer(Uri Server, string AccountId, string ProfileId);

internal sealed record SubtitleAiStatus(bool Enabled, bool TranscribeEnabled);

internal sealed record SubtitleAiQuota(bool Limited, int Limit, int Remaining, string Period);

/// <summary>
/// SourceIndex is a combined subtitle ordinal or an audio ordinal. Source time is in seconds.
/// A session_id would request live cues. Granary follows the persisted job, as Android does.
/// </summary>
internal sealed record SubtitleAiRequest(string MediaFileId, string Kind, int SourceIndex, string SourceLanguage, string TargetLanguage,
    double StartPosition);

internal sealed record SubtitleAiResult(SubtitleAiJob? Job);

/// <summary>Both the initial 202 and the following reads can report an already completed job.</summary>
internal sealed record SubtitleAiJob
{
    public required string Id { get; init; }

    public required string MediaFileId { get; init; }

    public required string Kind { get; init; }

    public required int SourceIndex { get; init; }

    public required string Status { get; init; }

    public double Progress { get; init; }

    public string? ProgressMessage { get; init; }

    public string? ResultSubtitleId { get; init; }

    public string? ErrorMessage { get; init; }
}
