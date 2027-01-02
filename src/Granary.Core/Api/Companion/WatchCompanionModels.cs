using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Companion;

/// <summary>Whose companion is asked: a request goes out only while the server still acts as this account and profile.</summary>
internal sealed record CompanionViewer(Uri Server, string AccountId, string ProfileId);

/// <summary>The movie or episode that plays, and its file.</summary>
internal sealed record CompanionFile(string ContentId, string FileId);

/// <summary>What the server's reads say of their work.</summary>
internal static class CompanionStates
{
    public const string Available = "available";
    public const string NotStarted = "not_started";
    public const string Preparing = "preparing";
    public const string Ready = "ready";
    public const string Empty = "empty";
    public const string Failed = "failed";
    public const string Off = "off";
    public const string NoSubtitles = "no_subtitles";
}

/// <summary>Why a recap is empty.</summary>
internal static class RecapReasons
{
    public const string NotAnEpisode = "not_an_episode";
    public const string NotAPremiere = "not_a_premiere";
    public const string NoSubtitles = "no_subtitles";
}

/// <summary>The recaps a request can name.</summary>
internal static class RecapKinds
{
    public const string Previously = "previously";
    public const string LastSeason = "last_season";
    public const string SoFar = "so_far";
}

/// <summary>Whether this server offers the companion to the viewer, and which of its parts.</summary>
internal sealed record CompanionCapability
{
    public string? State { get; init; }

    public bool Allowed { get; init; }

    public bool Recaps { get; init; }

    public bool Ask { get; init; }

    public bool IsAvailable => State == CompanionStates.Available && Allowed;
}

/// <summary>A subtitle line, in seconds from the start of the video.</summary>
internal sealed record DialogueLine
{
    public double StartSeconds { get; init; }

    public string? Text { get; init; }
}

/// <summary>What was just said.</summary>
internal sealed record DialogueLines
{
    public string? State { get; init; }

    public IReadOnlyList<DialogueLine>? Lines { get; init; }

    public string? Language { get; init; }

    /// <summary>The language read is not the viewer's first choice; <see cref="Language"/> names it.</summary>
    public bool Fallback { get; init; }
}

/// <summary>Where the recaps of the file that plays stand. Reading it starts no work.</summary>
internal sealed record CompanionRead
{
    public bool EarlierAvailable { get; init; }

    public RecapSection? Previously { get; init; }

    public RecapSection? LastSeason { get; init; }

    /// <summary>Only in a read that named a point.</summary>
    public RecapSection? SoFar { get; init; }

    /// <summary>The server says it of a movie, which has no earlier episodes.</summary>
    public bool IsMovie => Previously is { State: CompanionStates.Empty, Reason: RecapReasons.NotAnEpisode };

    /// <summary>The library is off for recaps and questions; only what was just said works there.</summary>
    public bool IsOff => Previously?.State == CompanionStates.Off && LastSeason?.State == CompanionStates.Off;

    public bool IsPreparing => IsBusy(Previously) || IsBusy(LastSeason) || IsBusy(SoFar);

    private static bool IsBusy(RecapSection? section) =>
        section?.State == CompanionStates.Preparing || section?.Translation?.State == CompanionStates.Preparing;
}

/// <summary>One recap: "Previously on" and last season have bullets, "So far" has events.</summary>
internal sealed record RecapSection
{
    public string? State { get; init; }

    public string? Reason { get; init; }

    /// <summary>The language it was written in.</summary>
    public string? Language { get; init; }

    /// <summary>Its translation into the app's language; absent where none is needed.</summary>
    public RecapTranslation? Translation { get; init; }

    public IReadOnlyList<RecapBullet>? Bullets { get; init; }

    public RecapRange? Range { get; init; }

    public double? UpToSeconds { get; init; }

    public IReadOnlyList<RecapEvent>? Events { get; init; }

    public bool IsReady => State == CompanionStates.Ready;

    public bool IsNotStarted => State == CompanionStates.NotStarted;
}

internal sealed record RecapTranslation
{
    public string? State { get; init; }

    public string? Language { get; init; }
}

/// <summary>The episodes of a season a recap covers.</summary>
internal sealed record RecapRange
{
    public int Season { get; init; }

    public int FirstEpisode { get; init; }

    public int LastEpisode { get; init; }
}

internal sealed record RecapBullet
{
    public string? Text { get; init; }

    public RecapEpisode? Episode { get; init; }

    /// <summary>The subtitle line it rests on; absent where it rests on the episode's description.</summary>
    public DialogueLine? Line { get; init; }
}

internal sealed record RecapEpisode
{
    public string? Id { get; init; }

    public int Season { get; init; }

    public int Number { get; init; }
}

internal sealed record RecapEvent
{
    public string? Text { get; init; }

    public DialogueLine? Line { get; init; }
}

/// <summary>The episodes before the recap's window, newest first.</summary>
internal sealed record EarlierEpisodesPage
{
    public IReadOnlyList<EarlierEpisode>? Items { get; init; }

    public PageInfo? Page { get; init; }
}

/// <summary>What the server noted in an episode, or its description where its subtitles were not read.</summary>
internal sealed record EarlierEpisode
{
    public RecapEpisode? Episode { get; init; }

    public IReadOnlyList<RecapEvent>? Events { get; init; }

    public string? Synopsis { get; init; }
}

/// <summary>Asks for a recap in the name of the playback attempt; <paramref name="AtSeconds"/> only for "So far".</summary>
internal sealed record RecapRequest(string FileId, string Kind, string PlaybackAttemptId, string AppLanguage, int? AtSeconds = null);

internal sealed record AskRequest(string FileId, string PlaybackAttemptId, double AtSeconds, string Question);

/// <summary>An answer, or <see cref="CompanionStates.Preparing"/> while the server still reads the file's subtitles.</summary>
internal sealed record AskResponse
{
    public string? State { get; init; }

    public int? RetryAfterSeconds { get; init; }

    /// <summary>Plain text with its sources as <c>[1]</c>; null when the lines so far do not say.</summary>
    public string? Answer { get; init; }

    public IReadOnlyList<AskSource>? Sources { get; init; }

    public AskCoverage? Coverage { get; init; }
}

/// <summary>A subtitle line an answer rests on.</summary>
internal sealed record AskSource
{
    public int N { get; init; }

    public string? FileId { get; init; }

    public int? Season { get; init; }

    public int? Episode { get; init; }

    /// <summary>The part of a film split across files.</summary>
    public int? Part { get; init; }

    public double StartSeconds { get; init; }

    public string? Text { get; init; }
}

/// <summary>What an answer could read.</summary>
internal sealed record AskCoverage
{
    public int EpisodesTotal { get; init; }

    public int EpisodesRead { get; init; }

    public bool Partial { get; init; }

    /// <summary><c>ready</c>, <c>preparing</c>, <c>none</c> or <c>failed</c>.</summary>
    public string? PlayingSubtitles { get; init; }
}
