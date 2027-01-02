using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Companion;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// "Ask": one question at a time about the story so far, and an answer that rests on subtitle lines before the moment it was
/// asked about (the web's <c>AskTab.tsx</c> and <c>useAsk.ts</c>). Send reports the playhead first and asks about the position
/// the server took, never past the playhead on screen. The answer goes once the viewer is back before that moment.
/// </summary>
public sealed partial class AskViewModel : ObservableObject
{
    /// <summary>The longest question the server takes, in code points.</summary>
    public const int MaxQuestion = 300;

    private const int MinQuestion = 3;

    // A replay starts this long before its source.
    private const double ReplayLeadSeconds = 2;

    // A move back of the playhead smaller than this can be the stream settling.
    private const double SettleSeconds = 1;

    // A replay has arrived within this of its target; the report may differ from the playhead by as much.
    private const double SeekSeconds = 2;

    // While the server reads the file's subtitles the question goes out again: about two minutes long, and not once the
    // playhead is this far on, as the server takes no moment more than 30 s behind its last report.
    private const int MaxPolls = 40;
    private const double PollLapseSeconds = 20;
    private const int DefaultRetrySeconds = 3;

    private readonly CompanionScope _scope;
    private readonly ICompanionPlayer _player;
    private readonly IServerPlayback _playback;
    private readonly bool _isLaterPart;
    private readonly Func<double, double?, bool> _seek;
    private Exchange? _exchange;
    private bool _isMovie;
    private bool _isShown;
    private bool _canReplay;
    private int? _lit;
    private string _clock = "";

    internal AskViewModel(CompanionScope scope, ICompanionPlayer player, IServerPlayback playback, bool isLaterPart, Func<double, double?, bool> seek)
    {
        _scope = scope;
        _player = player;
        _playback = playback;
        _isLaterPart = isLaterPart;
        _seek = seek;
    }

    /// <summary>What the viewer types, cut at the longest question.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial string Draft { get; set; } = "";

    /// <summary>What an answer draws on, before a question is asked.</summary>
    [ObservableProperty]
    public partial string Scope { get; private set; } = "";

    /// <summary>"Answers can use any earlier episode, including ones you haven't watched."; empty for a movie.</summary>
    [ObservableProperty]
    public partial string Skipped { get; private set; } = "";

    /// <summary>What goes to the AI provider, before anything does: the question and the subtitles up to now.</summary>
    [ObservableProperty]
    public partial string Disclosure { get; private set; } = "";

    /// <summary>The question asked; empty before one.</summary>
    [ObservableProperty]
    public partial string Question { get; private set; } = "";

    [ObservableProperty]
    public partial CompanionNotice? Notice { get; private set; }

    /// <summary>"Based on 3 of 5 earlier episodes.", when the server could not read them all.</summary>
    [ObservableProperty]
    public partial string Coverage { get; private set; } = "";

    /// <summary>The answer, with its sources' numbers; empty without one.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AskAnswerPiece> Answer { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<AskSourceRow> Sources { get; private set; } = [];

    /// <summary>"Answered at 12:34 · replaying 5:30", until the playhead is back at the moment asked about.</summary>
    [ObservableProperty]
    public partial string Banner { get; private set; } = "";

    [ObservableProperty]
    public partial string BackLabel { get; private set; } = "";

    public bool CanSend => Trimmed(Draft) is var question && Length(question) is >= MinQuestion and <= MaxQuestion
        && _exchange?.IsWaiting != true && _scope.AttemptId is not null;

    internal static double ReplayStart(AskSource source) => Math.Max(0, source.StartSeconds - ReplayLeadSeconds);

    /// <summary>The server says of the title that it is a movie.</summary>
    internal void Take(bool isMovie)
    {
        if (isMovie != _isMovie)
        {
            _isMovie = isMovie;
            ShowAnswer();
            ShowPlace(_player.Position);
        }
    }

    /// <summary>What the viewer may do changed: a source is a button only for who may seek.</summary>
    internal void Refresh()
    {
        // The room tells of every viewer who joins: the rows on screen stay, and the focus with them.
        if (_player.CanSeek != _canReplay)
        {
            ShowAnswer();
            MarkSources();
        }
    }

    /// <summary>The section is on screen, or not: a question waits for the file's subtitles only while it is.</summary>
    internal void Show(bool isShown)
    {
        _isShown = isShown;
        Follow();
    }

    /// <summary>The viewer, or another section's replay, sought: an answer tells of things to come from before its moment.</summary>
    internal void Sought(double to)
    {
        if (_exchange is { } asked && to < asked.At && to != asked.ReplayTo)
        {
            Forget();
        }
    }

    /// <summary>The playhead moved, or the section showed or hid (the web's <c>follow</c>).</summary>
    internal void Follow()
    {
        double now = _player.Position;
        if (_exchange is { } asked && double.IsFinite(now))
        {
            Follow(asked, now);
        }
        // The line beside Send names the time by the second.
        if (_isShown && Clock(now) != _clock)
        {
            ShowPlace(now);
        }
    }

    /// <summary>The question, its answer and its requests go; the typed text stays.</summary>
    internal void Forget()
    {
        _exchange?.Requests.Cancel();
        Take((Exchange?)null);
    }

    /// <summary>
    /// The account's access changed: the answer may quote an episode the viewer may no longer open. The box loses the
    /// question asked; anything else typed there stays.
    /// </summary>
    internal void Withdraw()
    {
        if (_exchange is { } asked)
        {
            if (Trimmed(Draft) == asked.Question)
            {
                Draft = "";
            }
            Forget();
        }
    }

    /// <summary>Another profile, attempt or file: nothing of this one stays.</summary>
    internal void Clear()
    {
        Draft = "";
        Forget();
    }

    partial void OnDraftChanged(string value)
    {
        if (Length(value) > MaxQuestion)
        {
            Draft = string.Concat(value.EnumerateRunes().Take(MaxQuestion));
        }
    }

    [RelayCommand]
    private async Task SendAsync()
    {
        if (!CanSend || _scope.AttemptId is not { } attempt)
        {
            return;
        }
        double now = _player.Position;
        _exchange?.Requests.Cancel();
        var requests = CancellationTokenSource.CreateLinkedTokenSource(_scope.Lifetime);
        Take(new Exchange(requests, attempt, Trimmed(Draft), now, now));
        var report = await _playback.ReportNowAsync();
        if (_exchange?.Requests != requests || requests.IsCancellationRequested)
        {
            return;
        }
        // The report reads the stream, which stays behind while a seek is made: after one back its position is later than
        // anything the viewer was shown.
        if (report is null)
        {
            Fail(requests, _playback.Status.Phase == ServerPlaybackPhase.Playing ? AskFailure.Other : AskFailure.Position);
            return;
        }
        if (Math.Abs(report.Position - now) > SeekSeconds)
        {
            Fail(requests, AskFailure.Position);
            return;
        }
        // Never a later second than the line beside Send named.
        Take(_exchange with { At = Math.Floor(report.Position) > Math.Floor(now) ? now : report.Position });
        await RequestAsync(requests);
    }

    /// <summary>Back to the moment asked about, after a replay.</summary>
    [RelayCommand]
    private void BackToAsked()
    {
        if (_exchange is { } asked)
        {
            _seek(asked.At, null);
        }
    }

    /// <summary>A number in the answer was chosen: its source lights up.</summary>
    public void Light(int number)
    {
        _lit = number;
        MarkSources();
    }

    private void Follow(Exchange asked, double now)
    {
        double shownAt = Math.Min(now, asked.At);
        double furthest = Math.Min(asked.Seen, asked.At);
        bool hasArrived = asked.ReplayTo is { } target && Math.Abs(now - target) <= SeekSeconds;
        if (now < asked.At && !hasArrived && furthest - shownAt > SettleSeconds)
        {
            Forget();
            return;
        }
        var next = asked with { Seen = hasArrived ? shownAt : Math.Max(furthest, shownAt) };
        if (now >= asked.At)
        {
            next = next with { Replayed = null, ReplayTo = null };
        }
        else if (hasArrived)
        {
            next = next with { ReplayTo = null };
        }
        if (next.Phase == AskPhase.Preparing && !next.IsLastPoll
            && (!_isShown || next.Polls >= MaxPolls || now > next.At + PollLapseSeconds))
        {
            // A poll that is out may bring the paid answer, so it is still read.
            next = next.IsPolling ? next with { IsLastPoll = true } : next with { Phase = AskPhase.Stopped };
        }
        if (next != asked)
        {
            Take(next);
        }
    }

    private async Task RequestAsync(CancellationTokenSource requests)
    {
        if (_exchange is not { } asked || asked.Requests != requests)
        {
            return;
        }
        AskResponse response;
        try
        {
            response = await _scope.AskAsync(asked.Attempt, asked.At, asked.Question, requests.Token);
        }
        catch (Exception ex) when (CompanionRetry.IsExpected(ex))
        {
            Fail(requests, FailureOf(ex), (ex as SiloApiException)?.RetryAfter);
            return;
        }
        // A question that was forgotten or replaced takes no late answer.
        if (_exchange is not { } current || current.Requests != requests)
        {
            return;
        }
        if (response.State != CompanionStates.Preparing)
        {
            if (Trimmed(Draft) == current.Question)
            {
                Draft = "";
            }
            Take(current with { Phase = AskPhase.Answered, IsPolling = false, Response = response });
            return;
        }
        Take(current with
        {
            Phase = current.IsLastPoll ? AskPhase.Stopped : AskPhase.Preparing,
            IsPolling = false,
            Polls = current.Phase == AskPhase.Preparing ? current.Polls + 1 : 0,
        });
        Follow();
        if (_exchange is { Phase: AskPhase.Preparing } waiting && waiting.Requests == requests)
        {
            _ = PollAsync(requests, TimeSpan.FromSeconds(Math.Max(1, response.RetryAfterSeconds ?? DefaultRetrySeconds)));
        }
    }

    // A poll keeps the moment asked about: the line beside Send named it.
    private async Task PollAsync(CancellationTokenSource requests, TimeSpan delay)
    {
        try
        {
            await Task.Delay(delay, _scope.Time, requests.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (_exchange is { Phase: AskPhase.Preparing } asked && asked.Requests == requests)
        {
            Take(asked with { IsPolling = true });
            await RequestAsync(requests);
        }
    }

    private static AskFailure FailureOf(Exception ex) => ex switch
    {
        SiloApiException { Status: 429, RetryAfter: not null } => AskFailure.RateLimited,
        SiloApiException { Status: 422 } => AskFailure.Position,
        SiloApiException { Status: 409 } => AskFailure.Off,
        _ => AskFailure.Other,
    };

    private void Fail(CancellationTokenSource requests, AskFailure failure, TimeSpan? retryAfter = null)
    {
        if (_exchange is { } asked && asked.Requests == requests)
        {
            Take(asked with { Phase = AskPhase.Failed, IsPolling = false, Failure = failure, RetryAfter = retryAfter });
        }
    }

    private void Replay(AskSource source)
    {
        double target = ReplayStart(source);
        if (_exchange is not { } asked)
        {
            return;
        }
        // Marked before the seek, so the playhead's move is never read alone.
        Take(asked with { Replayed = source.N, ReplayTo = target });
        if (!_seek(target, source.StartSeconds))
        {
            Take(asked);
        }
    }

    private void Take(Exchange? next)
    {
        var before = _exchange;
        _exchange = next;
        if (before?.Requests != next?.Requests || before?.Response != next?.Response)
        {
            _lit = null;
            ShowAnswer();
        }
        Question = next?.Question ?? "";
        Notice = NoticeOf(next);
        MarkSources();
        ShowPlace(_player.Position);
        OnPropertyChanged(nameof(CanSend));
    }

    private void ShowPlace(double now)
    {
        string time = _clock = Clock(now);
        Scope = _exchange is not null ? ""
            : AppText.Get(Worded("web.player.companion.ask.emptyEpisode", "web.player.companion.ask.emptyPart", "web.player.companion.ask.emptyMovie"),
                "time", time);
        Skipped = _isMovie || (_exchange is not null && Answer.Count == 0) ? "" : AppText.Get("web.player.companion.ask.skippedEpisodes");
        Disclosure = AppText.Get("web.player.companion.ask.disclosure", "time", time);
    }

    private static string Clock(double now) => DetailFacts.Clock(double.IsFinite(now) ? Math.Max(0, now) : 0);

    private string Worded(string episode, string laterPart, string movie) => !_isMovie ? episode : _isLaterPart ? laterPart : movie;

    private static string Trimmed(string text) => text.Trim();

    private static int Length(string text) => text.EnumerateRunes().Count();
}
