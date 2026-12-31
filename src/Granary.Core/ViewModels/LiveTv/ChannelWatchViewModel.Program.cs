using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

// A scheduled channel: its program is a library title, played from where the channel is. Pausing and going back are the
// viewer's; no further than where the channel is.
public sealed partial class ChannelWatchViewModel
{
    /// <summary>A picture further behind the channel than this, over what its start took, is behind live.</summary>
    internal const double BehindLiveSeconds = 5;

    /// <summary>What a start may take without the picture counting as behind.</summary>
    internal const double StartAllowanceSeconds = 15;

    /// <summary>A step longer than this is a jump, not a moving picture.</summary>
    private const double PlayedStepSeconds = 2;

    /// <summary>A stream that ends this far before the file does broke off.</summary>
    private const double EarlyEndSeconds = 10;

    /// <summary>After playing this long, earlier failed starts stop counting.</summary>
    internal static readonly TimeSpan StartSettled = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan[] StartRetry =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    private ProgramPlay? _program;
    private StartFailure? _failure;
    private int _failures;

    /// <summary>The picture is where the channel is; the viewer may be behind after a pause or a skip back.</summary>
    [ObservableProperty]
    public partial bool IsAtLive { get; private set; } = true;

    /// <summary>Where the channel is in the program's file, in seconds; nobody watches further. Null for a live channel.</summary>
    [ObservableProperty]
    public partial double? LivePosition { get; private set; }

    // Plays the program the tuner names, and only that one.
    private void FollowProgram()
    {
        if (_tuner!.State is not ChannelTune.OnAir onAir)
        {
            // What failed is kept: the wait counts also when the channel is on air again before it is over.
            _startWait.Clear();
            StopProgram();
            return;
        }
        if (_program is { } playing && playing.PlayKey == onAir.PlayKey)
        {
            playing.Tune = onAir.Tune;
            return;
        }
        StopProgram();
        bool mayTry = _failure is not { } failed || failed.IsPassing || failed.PlayKey != onAir.PlayKey;
        if (_failure is not { } failure || (mayTry && failure.NotBefore <= Now))
        {
            _failure = null;
            StartProgram(onAir);
        }
        else if (mayTry)
        {
            // Neither the same program nor the next one is tried sooner than the wait.
            _startWait.Set(failure.NotBefore - Now, () =>
            {
                _failure = null;
                FollowProgram();
                Refresh();
            });
        }
    }

    private async void StartProgram(ChannelTune.OnAir onAir)
    {
        var play = new ProgramPlay(onAir.PlayKey, onAir.Tune);
        _program = play;
        string? title = onAir.Tune.MediaItemId ?? onAir.Tune.Program.MediaItemId;
        if (title is null)
        {
            try
            {
                title = (await _api.GetProgramAsync(_server, onAir.Tune.Program.Id, _closing.Token)).MediaItemId;
            }
            catch (Exception ex) when (ex is OperationCanceledException or ProfileChangedException || LibraryErrors.IsExpected(ex))
            {
                if (play == _program && !_isClosed)
                {
                    _logger.LogWarning(ex, "Could not read the program on the channel");
                    StartFailed(play, "", isPassing: ex is not SiloApiException { Status: 404 }, wait: null);
                }
                return;
            }
            if (play != _program || _isClosed)
            {
                return;
            }
        }
        if (title is null)
        {
            StartFailed(play, "", isPassing: false, wait: null);
            return;
        }
        var playback = _parts.Program();
        play.Playback = playback;
        playback.StatusChanged += OnProgramStatus;
        _player!.Play(playback, PlayRequest.OnChannel(title, new ChannelProgram(onAir.Tune.FileId, () => play.Tune.LivePosition(Now))));
    }

    private void OnProgramStatus(object? sender, ServerPlaybackStatus status)
    {
        if (_program is not { } play || sender != play.Playback)
        {
            return;
        }
        switch (status.Phase)
        {
            case ServerPlaybackPhase.Playing or ServerPlaybackPhase.Reconnecting:
                play.HasPicture = true;
                GotPicture();
                Refresh();
                break;
            case ServerPlaybackPhase.Failed:
                StartFailed(play, status.Message, status.CanRetry, status.RetryAfter);
                break;
            case ServerPlaybackPhase.Ended when play.Length > 0 && play.Position < play.Length - EarlyEndSeconds:
                // The stream stopped short: the program is not over, it starts again from where the channel is.
                StartFailed(play, "", isPassing: true, wait: null);
                break;
            case ServerPlaybackPhase.Ended:
                _tuner!.ProgramEnded(play.PlayKey);
                break;
        }
    }

    // The channel stays usable and goes on by itself: with the same program after a wait, or only with the next one.
    private void StartFailed(ProgramPlay play, string message, bool isPassing, TimeSpan? wait)
    {
        var next = StartRetry[Math.Min(_failures++, StartRetry.Length - 1)];
        _failure = new StartFailure(play.PlayKey, isPassing, message, Now + (wait is { } asked && asked > next ? asked : next));
        StopProgram();
        if (!isPassing)
        {
            // A refusal can mean that the schedule no longer holds this program.
            _tuner!.Recheck();
        }
        FollowProgram();
        Refresh();
    }

    private void StopProgram()
    {
        if (_program is not { } play)
        {
            return;
        }
        _program = null;
        LivePosition = null;
        IsAtLive = true;
        if (play.Playback is { } playback)
        {
            playback.StatusChanged -= OnProgramStatus;
            _player!.StopPicture();
        }
    }

    /// <summary>The player's picture is at <paramref name="position"/> of a program <paramref name="length"/> long.</summary>
    public void PictureMoved(double position, double length, bool isPlaying)
    {
        if (_program is not { HasPicture: true } play)
        {
            return;
        }
        double step = position - play.Position;
        // Paused at its first picture, it has come to where it was sent as well.
        bool moved = isPlaying ? step > 0 : play.IsPlaying && step >= 0;
        if (play.Joined is null && moved && position >= play.JoinsFrom && step < PlayedStepSeconds)
        {
            play.Joined = Math.Clamp(play.LivePosition(Now) - position, 0, StartAllowanceSeconds);
        }
        (play.Position, play.Length, play.IsPlaying) = (position, length, isPlaying);
        FollowClock();
        FollowLogo();
    }

    // The player reports only as its own position moves; the channel moves on while it is paused too.
    private void FollowClock()
    {
        if (_program is not { HasPicture: true } play)
        {
            return;
        }
        double live = play.LivePosition(Now);
        LivePosition = Math.Floor(live);
        IsAtLive = play.Joined is not { } joined || live - play.Position <= joined + BehindLiveSeconds;
        if (!play.IsPlaying)
        {
            play.PlayingSince = null;
        }
        else if (Now - (play.PlayingSince ??= Now) >= StartSettled)
        {
            _failures = 0;
        }
    }

    // A program has no other way to where the channel is than a seek there.
    private void ProgramToLive(ProgramPlay play)
    {
        double live = play.LivePosition(Now);
        play.Joined = null;
        play.JoinsFrom = live;
        IsAtLive = true;
        _player!.PlayFrom(live);
    }

    /// <summary>One play of one program.</summary>
    private sealed class ProgramPlay(string playKey, OnAirTune tune)
    {
        private double _lead;

        public string PlayKey { get; } = playKey;

        public OnAirTune Tune { get; set; } = tune;

        public IServerPlayback? Playback { get; set; }

        public bool HasPicture { get; set; }

        public double Position { get; set; } = double.MaxValue;

        public bool HasPosition => Position < double.MaxValue;

        public double Length { get; set; }

        public bool IsPlaying { get; set; }

        public DateTimeOffset? PlayingSince { get; set; }

        /// <summary>How far behind the channel the picture was as it started or came back to live; null until it moved there.</summary>
        public double? Joined { get; set; }

        /// <summary>Where the picture was sent: one that is still before it has not come there.</summary>
        public double JoinsFrom { get; set; }

        // The server plays another version of the title when this PC cannot take the scheduled one, and has every version end
        // with the slot: in one of another length the channel is at another second.
        private double Shift => LengthOf(Playback?.PlayingFileId) is > 0 and var playing && LengthOf(Tune.FileId) is > 0 and var scheduled
            ? playing - scheduled : 0;

        /// <summary>Where the channel is in the file that plays, in seconds.</summary>
        public double LivePosition(DateTimeOffset now)
        {
            double position = Tune.LivePosition(now) + Shift;
            // A shorter version joined before its beginning is due starts at once, and stays that far ahead.
            _lead = Math.Max(_lead, -position);
            return position + _lead;
        }

        private double LengthOf(string? fileId) => Playback?.Versions.FirstOrDefault(version => version.FileId == fileId)?.DurationSeconds ?? 0;
    }

    /// <param name="IsPassing">It is worth another try with the same program.</param>
    private sealed record StartFailure(string PlayKey, bool IsPassing, string Message, DateTimeOffset NotBefore);
}
