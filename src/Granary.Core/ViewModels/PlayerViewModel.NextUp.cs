using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels;

// The next episode (docs/api-contract.md, 10.7; NextUpFlow): the "Playing Next" screen before the end with On Deck under
// it, and the countdown at the end, or from the credits' start where this PC asks for it.
public sealed partial class PlayerViewModel
{
    // The countdown's ring moves this often.
    private static readonly TimeSpan CountdownTick = TimeSpan.FromMilliseconds(100);

    private NextUpFlow _nextUp = new();
    private bool _nextUpStarted;
    private bool _onDeckRequested;
    private CancellationTokenSource? _nextUpLoad;
    private ITimer? _countdown;

    [ObservableProperty]
    public partial bool IsNextUpScreenShown { get; private set; }

    /// <summary>The prompt has a title to play, including a shuffle's pick.</summary>
    [ObservableProperty]
    public partial bool HasNextItem { get; private set; }

    /// <summary>The sequential Next button, including on the taskbar and phone remote. Never a shuffle pick.</summary>
    [ObservableProperty]
    public partial bool HasNextEpisode { get; private set; }

    [ObservableProperty]
    public partial string NextUpSeriesTitle { get; private set; } = "";

    /// <summary>"S1:E4".</summary>
    [ObservableProperty]
    public partial string NextUpCode { get; private set; } = "";

    /// <summary>The episode's own title; empty while it only has the "Episode 4" the server gives an untitled one.</summary>
    [ObservableProperty]
    public partial string NextUpTitle { get; private set; } = "";

    /// <summary>What screen readers call the still: the title, or "Episode 4".</summary>
    [ObservableProperty]
    public partial string NextUpName { get; private set; } = "";

    /// <summary>The screen's small heading: what comes, nothing more to come, or that it waits for the viewer.</summary>
    [ObservableProperty]
    public partial string NextUpScreenLabel { get; private set; } = AppText.Upper(AppText.Get("web.player.upNext.heading"));

    /// <summary>"January 11, 2024"; empty when the server does not say.</summary>
    [ObservableProperty]
    public partial string NextUpAirDate { get; private set; } = "";

    /// <summary>"37m".</summary>
    [ObservableProperty]
    public partial string NextUpRuntime { get; private set; } = "";

    /// <summary>Empty for an unwatched episode while the profile hides their descriptions.</summary>
    [ObservableProperty]
    public partial string NextUpOverview { get; private set; } = "";

    [ObservableProperty]
    public partial Uri? NextUpStill { get; private set; }

    /// <summary>
    /// How wide the Playing Next screen draws the still at most, in device pixels; 0 until the page says. The episodes
    /// around are read with stills that wide, as the web reads them for its Playing Next screen (its <c>upNext</c> in
    /// <c>lib/artworkWidths.ts</c>): the server's own size for a season's episodes is a card's, too small to be sharp there.
    /// </summary>
    public double NextUpStillWidth { get; set; }

    // The still's width for the read, or null for the server's own sizes while the page has not said.
    private ImageSizes? NextUpStillSizes =>
        double.IsFinite(NextUpStillWidth) && NextUpStillWidth > 0 ? new ImageSizes(Still: (int)Math.Ceiling(NextUpStillWidth)) : null;

    /// <summary>
    /// The still is an unwatched episode's own and the profile hides those: the screen blurs it, as the web's
    /// <c>PlayingNextScreen</c>; the title and the details stay.
    /// </summary>
    [ObservableProperty]
    public partial bool NextUpBlursStill { get; private set; }

    /// <summary>"You've finished ted", when no episode follows.</summary>
    [ObservableProperty]
    public partial string NextUpFinishedHeading { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsNextUpCountingDown { get; private set; }

    /// <summary>The next episode starts by itself once this one has ended; the countdown then says when.</summary>
    [ObservableProperty]
    public partial bool StartsAfterCredits { get; private set; }

    /// <summary>"Starts in 8s".</summary>
    [ObservableProperty]
    public partial string NextUpCountdownText { get; private set; } = "";

    /// <summary>How many seconds the whole countdown runs, for the ring.</summary>
    [ObservableProperty]
    public partial int NextUpCountdownLength { get; private set; } = NextUpFlow.DefaultCountdownSeconds;

    /// <summary>1 to 0 while the countdown runs, for the ring.</summary>
    [ObservableProperty]
    public partial double NextUpCountdownLeft { get; private set; }

    /// <summary>The screen's Auto-play switch, the profile's setting.</summary>
    [ObservableProperty]
    public partial bool IsAutoPlayOn { get; private set; }

    /// <summary>"Auto-play is on", the switch's name for screen readers.</summary>
    [ObservableProperty]
    public partial string AutoPlayText { get; private set; } = "";

    /// <summary>The profile's Continue Watching, without this series.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<MediaCard> OnDeck { get; private set; } = [];

    private TimeSpan Now => _time.GetElapsedTime(_created);

    /// <summary>Play Now on the screen (or Enter there): the viewer's own choice.</summary>
    [RelayCommand(CanExecute = nameof(CanPlayNextNow))]
    private Task PlayNextNowAsync() => PlayNextAsync(automatic: false);

    /// <summary>The video in the screen's corner: back to it until the end, which then waits for the viewer.</summary>
    [RelayCommand]
    private void KeepWatching()
    {
        if (!_nextUp.HasEnded)
        {
            _streak.Reset();
            _nextUp.Dismiss(Now);
            ShowNextUp();
        }
    }

    [RelayCommand]
    private void ToggleAutoPlay()
    {
        _streak.Reset();
        bool enabled = !_nextUp.AutoPlayNext;
        _playback?.SetAutoPlayNext(enabled);
        _nextUp.SetAutoPlayNext(enabled, Now);
        ShowNextUp();
    }

    /// <summary>A card of On Deck: a movie or episode plays from where the profile left it, anything else opens.</summary>
    [RelayCommand]
    private Task PlayOnDeckAsync(MediaCard? card)
    {
        if (card is null || (_shuffle is not null && !OwnsShuffle))
        {
            return Task.CompletedTask;
        }
        _streak.Reset();
        if (card.Type is CatalogItemTypes.Movie or CatalogItemTypes.Episode)
        {
            return StartAsync(PlayRequest.Resume(card.Id));
        }
        Leave();
        _navigation.NavigateTo(AppRoute.Item, card.Id);
        return Task.CompletedTask;
    }

    // A new start: nothing of the title before carries over.
    private void ResetNextUp()
    {
        StopCountdown();
        _nextUpLoad?.Cancel();
        _nextUpLoad?.Dispose();
        _nextUpLoad = null;
        ResetShuffle();
        _nextUp = new NextUpFlow();
        ResetPreviousEpisode();
        _nextUpStarted = false;
        _onDeckRequested = false;
        OnDeck = [];
        ShowNextUp();
    }

    // Once per playback, when it first plays: its settings and title are known by then.
    private void BeginNextUp(IServerPlayback playback)
    {
        // In a Watch Party the room decides what plays next.
        if (_nextUpStarted || IsWatchParty)
        {
            return;
        }
        _nextUpStarted = true;
        var episode = playback.Episode;
        if (_shuffle is not null && ShuffleParts.Next(playback) is not null)
        {
            // The next file belongs to this pick. Only the last one gets a prompt.
            return;
        }
        _nextUp.Start(episode is not null, playback.Preferences.Markers, _streak.IsGated, isShuffle: _shuffle is not null,
            countsDownAtCredits: _devicePreferences?.CountsDownAtCredits == true,
            countdownSeconds: _devicePreferences?.NextUpCountdownSeconds ?? NextUpFlow.DefaultCountdownSeconds);
        // The sleep timer's "End of episode" is for whatever plays when it comes.
        if (_sleepAtEnd)
        {
            _nextUp.Hold(true, Now);
        }
        if (_shuffle is not null)
        {
            _nextUpLoad = new CancellationTokenSource();
            OfferShuffle();
            return;
        }
        if (episode is null || _upNext is null)
        {
            _nextUp.TakeNext(null, Now);
            return;
        }
        _nextUpLoad = new CancellationTokenSource();
        var stills = NextUpStillSizes;
        _ = ResolveNextAsync(_upNext, episode, stills, _nextUpLoad.Token);
        _ = ResolvePreviousAsync(_upNext, episode, stills, _nextUpLoad.Token);
    }

    private async Task ResolveNextAsync(IUpNextSource source, PlayingEpisode episode, ImageSizes? stills, CancellationToken cancellationToken)
    {
        NextEpisode? next;
        try
        {
            next = await source.NextEpisodeAsync(episode, stills, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        _dispatcher.Post(() =>
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                _nextUp.TakeNext(next, Now);
                ShowNextUp();
            }
        });
    }

    private void FollowNextUp()
    {
        if (_playback is { } playback && CanSeek && Phase == PlayerPhase.Playing)
        {
            // Read anew each time: markers can be found, or edited, while the title plays.
            double? credits = EndCredits.Start(Markers.Select(m => (m.Kind, m.StartSeconds)), DurationSeconds, playback.Episode is not null);
            _nextUp.Update(PositionSeconds, DurationSeconds, Now, credits, IsPaused);
            ShowNextUp();
        }
    }

    private void EndNextUp()
    {
        var step = _nextUp.End(Now);
        ShowNextUp();
        if (step == NextUpStep.Leave)
        {
            CloseCommand.Execute(null);
        }
    }

    private void OnCountdownTick()
    {
        if (_nextUp.Tick(Now) == NextUpStep.PlayNext)
        {
            _ = PlayNextAsync(automatic: true);
            return;
        }
        ShowNextUp();
    }

    private Task PlayNextAsync(bool automatic)
    {
        if (_nextUp.Next is not { } next || IsChangingShuffle)
        {
            return Task.CompletedTask;
        }
        StopCountdown();
        if (_shuffle is not null)
        {
            UpdatingShuffle = ChangeShuffleAsync(ShuffleChange.Advance, automatic);
            return UpdatingShuffle;
        }
        CountStart(automatic);
        return PlayAsync(Following(PlayRequest.FromStart(next.ContentId)));
    }

    // Only a start of the countdown's own counts towards the pass-out gate. A failed shuffle advance starts nothing.
    private void CountStart(bool automatic)
    {
        if (automatic)
        {
            _streak.RecordAutomatic();
        }
        else
        {
            _streak.Reset();
        }
    }

    private void ShowNextUp()
    {
        bool isShown = _nextUp.IsShown;
        var next = _nextUp.Next;
        HasNextItem = next is not null;
        HasNextEpisode = next is not null && _shuffle is null;
        if (next is not null)
        {
            string? date = next.LabelsByDate && DateOnly.TryParseExact(next.AirDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var day) ? DateText.MediumDate(day.ToDateTime(TimeOnly.MinValue)) : null;
            NextUpCode = next.IsMovie ? "" : date ?? AppText.Get("web.player.episode.code", ("season", next.SeasonNumber), ("episode", next.EpisodeNumber));
            NextUpTitle = next.IsMovie ? next.Title : DetailText.OwnEpisodeTitle(next.EpisodeNumber, next.Title) ?? "";
            NextUpName = NextUpTitle.Length > 0 ? NextUpTitle : AppText.Get("web.detail.episodes.numbered", ("episode", next.EpisodeNumber));
            NextUpAirDate = LongDate(next.AirDate) ?? "";
            NextUpRuntime = DetailText.Runtime(next.RuntimeMinutes) ?? "";
            // The profile's switches as they are now: the screen is shown again with every step of the playback.
            var spoilers = _spoilers?.Shown ?? EpisodeSpoilers.Off;
            NextUpOverview = spoilers.HidesOverview(next.IsUnwatched) ? "" : next.Overview ?? "";
            NextUpBlursStill = spoilers.HidesImage(next.IsUnwatched, next.StillIsEpisodeStill);
            NextUpStill = next.StillUrl;
        }
        else
        {
            NextUpTitle = NextUpName = NextUpCode = NextUpAirDate = NextUpRuntime = NextUpOverview = "";
            NextUpStill = null;
            NextUpBlursStill = false;
        }
        NextUpSeriesTitle = _shuffle is null ? _playback?.Episode?.SeriesTitle ?? "" : next?.SeriesTitle ?? next?.Title ?? "";
        NextUpFinishedHeading = _shuffle is null && NextUpSeriesTitle.Length > 0
            ? AppText.Get("web.player.upNext.finishedSeries", ("series", NextUpSeriesTitle))
            : AppText.Get("upNext.endOfPlayback");
        // The web writes these in mixed case and shows them in capitals.
        NextUpScreenLabel = AppText.Upper(next is null ? AppText.Get("upNext.headingFinished")
            : _nextUp.IsAskingStillWatching ? AppText.Get("granary.player.nextUp.stillWatching")
            : _shuffle is not null ? AppText.Get("web.player.upNext.headingShuffle")
            : AppText.Get("web.player.upNext.heading"));
        StartsAfterCredits = _nextUp.WillCountDown && !IsChangingShuffle;
        NextUpCountdownText = _nextUp.Seconds is { } left ? AppText.Get("web.player.upNext.startsIn", ("count", left)) : "";
        IsNextUpCountingDown = isShown && _nextUp.IsCountingDown && !IsChangingShuffle;
        // The length first: the ring starts from what is left.
        NextUpCountdownLength = _nextUp.CountdownSeconds;
        NextUpCountdownLeft = _nextUp.CountdownLeft;
        IsAutoPlayOn = _nextUp.AutoPlayNext;
        AutoPlayText = _nextUp.AutoPlayNext ? AppText.Get("web.player.upNext.autoplayOn") : AppText.Get("web.player.upNext.autoplayOff");
        IsNextUpScreenShown = isShown;
        if (isShown)
        {
            LoadOnDeck();
        }
        if (_nextUp.IsCountingDown && !IsChangingShuffle)
        {
            StartCountdown();
        }
        else
        {
            StopCountdown();
        }
        FollowShufflePrompt(isShown);
        // The skip pill gives way to the screen, as on the web player.
        ShowSkipPrompt();
    }

    private void LoadOnDeck()
    {
        if (_onDeckRequested || _upNext is null || _nextUpLoad is null)
        {
            return;
        }
        _onDeckRequested = true;
        var source = _upNext;
        var token = _nextUpLoad.Token;
        string? series = _playback?.Episode?.SeriesId;
        _ = LoadAsync();

        async Task LoadAsync()
        {
            IReadOnlyList<MediaCard> cards;
            try
            {
                cards = await source.OnDeckAsync(series, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            _dispatcher.Post(() =>
            {
                if (!token.IsCancellationRequested && (_shuffle is null || OwnsShuffle))
                {
                    OnDeck = cards;
                }
            });
        }
    }

    private void StartCountdown() =>
        _countdown ??= _time.CreateTimer(_ => _dispatcher.Post(OnCountdownTick), null, CountdownTick, CountdownTick);

    private void StopCountdown()
    {
        _countdown?.Dispose();
        _countdown = null;
    }

    // "January 11, 2024", as the web player's PlayingNextScreen writes the air date ({ year, month: "long", day }).
    private static string? LongDate(string? isoDate) =>
        DateOnly.TryParseExact(isoDate?.Length >= 10 ? isoDate[..10] : isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? DateText.Format(date.ToDateTime(TimeOnly.MinValue), DateText.LongDay)
            : null;
}
