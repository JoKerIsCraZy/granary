using Granary.Core.Api.Companion;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Player.Companion;

// The question asked, and what its answer, or why there is none, says on screen (the web's AskTab.tsx).
public sealed partial class AskViewModel
{
    private enum AskPhase
    {
        Sending,

        /// <summary>The server reads the file's subtitles first; nothing went to its AI provider yet.</summary>
        Preparing,

        /// <summary>The subtitles took too long, or the viewer went on.</summary>
        Stopped,
        Answered,
        Failed,
    }

    private enum AskFailure
    {
        None,

        /// <summary>The server, or the stream, is at another place than the playhead on screen.</summary>
        Position,
        RateLimited,
        Off,
        Other,
    }

    /// <param name="Requests">Ends the question's requests, and tells this question from a later one.</param>
    /// <param name="At">The moment asked about.</param>
    /// <param name="Seen">The furthest the playhead has been, up to <paramref name="At"/>, so that small moves back add up.</param>
    private sealed record Exchange(CancellationTokenSource Requests, string Attempt, string Question, double At, double Seen)
    {
        public AskPhase Phase { get; init; }

        public int Polls { get; init; }

        public bool IsPolling { get; init; }

        /// <summary>The poll that is out is the last one.</summary>
        public bool IsLastPoll { get; init; }

        public AskResponse? Response { get; init; }

        public AskFailure Failure { get; init; }

        public TimeSpan? RetryAfter { get; init; }

        /// <summary>The source being replayed, until the playhead is back at the moment asked about.</summary>
        public int? Replayed { get; init; }

        /// <summary>Where that replay is headed, until it arrives.</summary>
        public double? ReplayTo { get; init; }

        public bool IsWaiting => Phase is AskPhase.Sending or AskPhase.Preparing;
    }

    private CompanionNotice? NoticeOf(Exchange? asked) => asked?.Phase switch
    {
        null => null,
        AskPhase.Sending => CompanionNotice.Busy("web.player.companion.ask.answering"),
        AskPhase.Preparing => new CompanionNotice(AppText.Get("web.player.companion.justSaid.preparing"),
            AppText.Get("web.player.companion.ask.preparingNote"), IsBusy: true),
        AskPhase.Stopped => new CompanionNotice(AppText.Get("web.player.companion.ask.pollStoppedTitle"),
            AppText.Get("web.player.companion.ask.pollStoppedBody")),
        AskPhase.Failed => FailureNotice(asked),
        _ => NoAnswer(asked),
    };

    private static CompanionNotice FailureNotice(Exchange asked) => asked.Failure switch
    {
        AskFailure.RateLimited => new CompanionNotice(AppText.Get("web.player.companion.ask.rateLimitedTitle"),
            AppText.Get("web.player.companion.ask.rateLimitedBody", "seconds", (int)Math.Ceiling(asked.RetryAfter?.TotalSeconds ?? 0))),
        AskFailure.Position => CompanionNotice.Of("web.player.companion.ask.positionMismatch"),
        AskFailure.Off => CompanionNotice.Of("web.player.companion.ask.off"),
        _ => CompanionNotice.Of("web.player.companion.ask.failed"),
    };

    // Nothing could be read at all, or the lines so far do not say.
    private CompanionNotice? NoAnswer(Exchange asked)
    {
        if (OnlyUnreadable(asked.Response) is { } unreadable)
        {
            return new CompanionNotice(unreadable);
        }
        return asked.Response?.Answer is not null ? null
            : new CompanionNotice(AppText.Get(Worded("web.player.companion.ask.noAnswerEpisode", "web.player.companion.ask.noAnswerPart",
                "web.player.companion.ask.noAnswerMovie"), "time", DetailFacts.Clock(asked.At)));
    }

    private void ShowAnswer()
    {
        _canReplay = _player.CanSeek;
        var response = _exchange?.Response;
        bool isReadable = response is not null && OnlyUnreadable(response) is null;
        Coverage = isReadable ? CoverageText(response!.Coverage) : "";
        bool hasAnswer = isReadable && response!.Answer is not null;
        Answer = hasAnswer ? AskAnswerPiece.Split(response!.Answer!) : [];
        Sources = hasAnswer
            ? [.. (response!.Sources ?? []).Select(s => new AskSourceRow(s, _isMovie, s.FileId == _scope.FileId, _canReplay ? Replay : null))]
            : [];
    }

    // With nothing earlier to read either, the file's own state is all there is to say.
    private static string? OnlyUnreadable(AskResponse? response) =>
        response?.Coverage is { EpisodesTotal: 0 } coverage && Unreadable(coverage) is { Length: > 0 } text ? text : null;

    private static string Unreadable(AskCoverage coverage) => coverage.PlayingSubtitles switch
    {
        "none" => AppText.Get("web.player.companion.justSaid.noSubtitles"),
        "failed" => AppText.Get("web.player.companion.ask.subtitlesFailed"),
        _ => "",
    };

    private string CoverageText(AskCoverage? coverage)
    {
        if (coverage is not { EpisodesTotal: > 0 } || (!coverage.Partial && coverage.PlayingSubtitles == CompanionStates.Ready))
        {
            return "";
        }
        string count = AppText.Get(_isMovie ? "web.player.companion.ask.coverageParts" : "web.player.companion.ask.coverageEpisodes",
            ("read", coverage.EpisodesRead), ("total", coverage.EpisodesTotal), ("total_text", coverage.EpisodesTotal));
        return Unreadable(coverage) is { Length: > 0 } unreadable ? $"{unreadable} {count}" : count;
    }

    private void MarkSources()
    {
        int? replayed = _exchange?.Replayed;
        foreach (var source in Sources)
        {
            source.Mark(source.Number == replayed, source.Number == _lit);
        }
        var line = replayed is null ? null : _exchange!.Response?.Sources?.FirstOrDefault(s => s.N == replayed);
        string asked = line is null ? "" : DetailFacts.Clock(_exchange!.At);
        Banner = line is null ? ""
            : AppText.Get("web.player.companion.ask.replayingBanner", "time", asked, "line_time", DetailFacts.Clock(line.StartSeconds));
        BackLabel = line is null ? "" : AppText.Get("web.player.companion.ask.backToTime", "time", asked);
    }
}
