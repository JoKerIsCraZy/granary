using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Tests.Fakes;
using Granary.Tests.Settings;

namespace Granary.Tests.ViewModels;

/// <summary>The next episode in the player page: the screen, the countdown, and a movie's end.</summary>
public sealed class PlayerViewModelNextUpTests
{
    private const double Length = 2100;
    private static readonly PlaybackMarker Credits = new(WatchMarkerKinds.Credits, 2040, 2100);
    private static readonly MarkerSettings AtCredits = MarkerSettings.Default with { NextUpAtCredits = true };
    private static readonly PlayingEpisode Ted = new("episode-1-3", "series-ted", "ted", 1, 3);
    private static readonly NextEpisode Next = new("episode-1-4", 1, 4, "Schrei der Verlorenen")
    {
        AirDate = "2024-01-11",
        RuntimeMinutes = 37,
        Overview = "Ted and John.",
    };

    private readonly FakePlaybackEngine _engine = new();
    private readonly ManualTimeProvider _time = new();
    private readonly RecordingNavigation _navigation = new();
    private readonly FakeUpNextSource _source = new();
    private readonly AutoPlayStreak _streak = new();
    private readonly List<FakeServerPlayback> _playbacks = [];
    private readonly PlaybackStops _stops = new();
    private readonly InMemoryPlaybackDevicePreferences _device = new();
    private EpisodeSpoilerSettings? _spoilers;
    private double _position;
    private double _stillWidth;

    private FakeServerPlayback Playback => _playbacks[^1];

    private async Task<PlayerViewModel> PlayingAsync(PlayingEpisode? episode, MarkerSettings? settings = null, PlayRequest? request = null)
    {
        var viewModel = new PlayerViewModel(_engine, new ImmediateDispatcher(), _navigation, () =>
        {
            var playback = new FakeServerPlayback
            {
                DurationSeconds = Length,
                Episode = episode,
                Preferences = PlaybackPreferences.Default with { Markers = settings ?? MarkerSettings.Default },
            };
            _playbacks.Add(playback);
            return playback;
        }, _stops, _time, _source, _streak, spoilers: _spoilers, devicePreferences: _device);
        viewModel.NextUpStillWidth = _stillWidth;
        _navigation.NavigateTo(AppRoute.Item, "detail");
        _navigation.NavigateTo(AppRoute.Player);
        await viewModel.StartAsync(request ?? PlayRequest.Resume(episode?.ContentId ?? "movie-1"));
        Playback.RaiseMarkers([Credits]);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        return viewModel;
    }

    private void PlayTo(double seconds)
    {
        _position = _position == 0 ? seconds - 10 : _position;
        for (; _position <= seconds; _position += 0.25)
        {
            _time.Advance(TimeSpan.FromSeconds(0.25));
            _engine.RaiseState(new PlaybackSnapshot(true, false, TimeSpan.FromSeconds(_position), TimeSpan.FromSeconds(Length), null, HasStarted: true));
        }
    }

    [Fact]
    public async Task TheEpisodesAround_AreAskedForWithStillsAsWideAsThePlayingNextScreenDrawsThem()
    {
        _stillWidth = 1066.7;

        await PlayingAsync(Ted);

        Assert.Equal(new ImageSizes(Still: 1067), _source.NextImages);
        Assert.Equal(new ImageSizes(Still: 1067), _source.PreviousImages);
    }

    [Fact]
    public async Task BeforeThePageSaysHowWide_TheEpisodesAroundComeAtTheServersSizes()
    {
        await PlayingAsync(Ted);

        Assert.Null(_source.NextImages);
        Assert.Null(_source.PreviousImages);
    }

    [Fact]
    public async Task AnEpisode_HasPreviousAndNextButtons_ThatStartThemFromWhereTheProfileLeftThem()
    {
        _source.Previous = Next with { ContentId = "episode-1-2", EpisodeNumber = 2 };
        var viewModel = await PlayingAsync(Ted);

        Assert.True(viewModel.ShowsEpisodeSlots);
        Assert.True(viewModel.HasPreviousEpisode);
        Assert.True(viewModel.HasNextEpisode);

        await viewModel.PlayPreviousEpisodeCommand.ExecuteAsync(null);
        // A change of episode is never rewound, as Android's (suppressResumeRewind).
        Assert.Equal(PlayRequest.ResumeWithoutRewind("episode-1-2"), Playback.Started);
        Assert.Equal(1, _playbacks[0].Stops);
    }

    [Fact]
    public async Task TheEpisodesAroundATitleAPhoneStarted_PlayOnlyForItsSignInToo()
    {
        // A phone's launch plays only for the server entry and profile its offer was ready for; so do the episodes it leads to.
        _source.Previous = Next with { ContentId = "episode-1-2", EpisodeNumber = 2 };
        var phones = PlayRequest.At(Ted.ContentId, 120).OnlyFor("srv1", "7");
        var viewModel = await PlayingAsync(Ted, request: phones);

        await viewModel.PlayPreviousEpisodeCommand.ExecuteAsync(null);
        Assert.Equal(PlayRequest.ResumeWithoutRewind("episode-1-2").OnlyFor("srv1", "7"), Playback.Started);
        viewModel = await PlayingAsync(Ted, request: phones);
        await viewModel.PlayNextEpisodeCommand.ExecuteAsync(null);
        Assert.Equal(PlayRequest.ResumeWithoutRewind("episode-1-4").OnlyFor("srv1", "7"), Playback.Started);
        viewModel = await PlayingAsync(Ted, request: phones);
        PlayTo(2071);
        viewModel.PlayNextNowCommand.Execute(null);
        Assert.Equal(PlayRequest.FromStart("episode-1-4").OnlyFor("srv1", "7"), Playback.Started);
    }

    [Fact]
    public async Task AnOnDeckPickAfterATitleAPhoneStarted_IsTheViewersOwn()
    {
        var viewModel = await PlayingAsync(Ted, request: PlayRequest.At(Ted.ContentId, 120).OnlyFor("srv1", "7"));

        await viewModel.PlayOnDeckCommand.ExecuteAsync(new MediaCard("movie-9", CatalogItemTypes.Movie, "Alles Routine"));

        Assert.Equal(PlayRequest.Resume("movie-9"), Playback.Started);
    }

    [Fact]
    public async Task AnOnDeckPick_ResumesAsAnyResume_RewindIncluded()
    {
        // Android's On Deck tap is a normal resume, which its Rewind on resume applies to.
        var viewModel = await PlayingAsync(Ted);

        await viewModel.PlayOnDeckCommand.ExecuteAsync(new MediaCard("movie-9", CatalogItemTypes.Movie, "Alles Routine"));

        Assert.Equal(PlayRequest.Resume("movie-9"), Playback.Started);
    }

    [Fact]
    public async Task APlayback_CountsAsPlaying_UntilItsStopEnded()
    {
        var viewModel = await PlayingAsync(Ted);
        Assert.True(_stops.IsPlaying);

        viewModel.Leave();

        Assert.True(await _stops.WhenStoppedAsync(TimeSpan.FromSeconds(5)));
        Assert.False(_stops.IsPlaying);
    }

    [Fact]
    public async Task TheSeasonsFirstEpisode_KeepsBothSlots_WithOnlyNext()
    {
        var viewModel = await PlayingAsync(Ted);

        Assert.True(viewModel.ShowsEpisodeSlots);
        Assert.False(viewModel.HasPreviousEpisode);

        await viewModel.PlayNextEpisodeCommand.ExecuteAsync(null);
        Assert.Equal(PlayRequest.ResumeWithoutRewind("episode-1-4"), Playback.Started);
    }

    [Fact]
    public async Task AMovie_HasNoEpisodeSlots()
    {
        var viewModel = await PlayingAsync(null);

        Assert.False(viewModel.ShowsEpisodeSlots);
    }

    [Fact]
    public async Task TheScreensWords_FollowTheLanguageShown()
    {
        using var german = AppText.Use(TextLanguage.Load("de"));
        var viewModel = await PlayingAsync(Ted);

        PlayTo(2071);

        Assert.Equal("S1:F4", viewModel.NextUpCode);
        Assert.Equal("ALS NÄCHSTES", viewModel.NextUpScreenLabel);
    }

    [Fact]
    public async Task PlayNow_StartsTheNextEpisodeFromItsStart()
    {
        var viewModel = await PlayingAsync(Ted);
        // Credits do not bring the screen: only the viewer's time before the end does.
        PlayTo(2069);
        Assert.False(viewModel.IsNextUpScreenShown);

        PlayTo(2071);
        Assert.True(viewModel.IsNextUpScreenShown);

        viewModel.PlayNextNowCommand.Execute(null);

        Assert.Equal(PlayRequest.FromStart("episode-1-4"), Playback.Started);
        Assert.Equal(1, _playbacks[0].Stops);
        Assert.False(viewModel.IsNextUpScreenShown);
    }

    [Fact]
    public async Task AtCredits_TheScreenComesWithTheLastOnesOfTheFile_WhateverTheStoredTime()
    {
        var viewModel = await PlayingAsync(Ted, AtCredits);
        // The file's own opening, and the first of two episodes in one file: neither ends it.
        Playback.RaiseMarkers([new(WatchMarkerKinds.Credits, 60, 90), new(WatchMarkerKinds.Credits, 1700, 1730), Credits]);

        PlayTo(1705);
        _position = 2030;
        PlayTo(2039);
        Assert.False(viewModel.IsNextUpScreenShown);

        PlayTo(2041);
        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.True(viewModel.StartsAfterCredits);
        // Skip Credits gives way to the screen, as ever.
        Assert.False(viewModel.HasSkipPrompt);
    }

    [Fact]
    public async Task CountingDownAtCredits_TheNextEpisodeStartsByItself_TenSecondsIntoThem()
    {
        _device.CountsDownAtCredits = true;
        var viewModel = await PlayingAsync(Ted, AtCredits);

        PlayTo(2040);
        Assert.True(viewModel.IsNextUpCountingDown);
        Assert.Equal("Starts in 10s", viewModel.NextUpCountdownText);
        Assert.False(viewModel.StartsAfterCredits);

        PlayTo(2051);
        Assert.Equal(2, _playbacks.Count);
        Assert.Equal(PlayRequest.FromStart("episode-1-4"), Playback.Started);
        Assert.Equal(1, _playbacks[0].Stops);
        // Nobody asked for it, so it counts towards Still watching.
        Assert.Equal(1, _streak.Count);
    }

    [Fact]
    public async Task TheCountdownLengthOfThisPC_CountsFromTheNextTitle()
    {
        _device.CountsDownAtCredits = true;
        _device.NextUpCountdownSeconds = 20;
        var viewModel = await PlayingAsync(Ted, AtCredits);
        // Changed while it plays: this title keeps the length it began with.
        _device.NextUpCountdownSeconds = 5;

        PlayTo(2040);
        Assert.Equal("Starts in 20s", viewModel.NextUpCountdownText);
        Assert.Equal(20, viewModel.NextUpCountdownLength);

        PlayTo(2051);
        Assert.Single(_playbacks);

        PlayTo(2061);
        Assert.Equal(2, _playbacks.Count);
    }

    [Fact]
    public async Task CountingDownAtCredits_WhilePaused_NothingStarts()
    {
        _device.CountsDownAtCredits = true;
        var viewModel = await PlayingAsync(Ted, AtCredits);
        PlayTo(2042);

        _engine.RaiseState(new PlaybackSnapshot(true, true, TimeSpan.FromSeconds(2042), TimeSpan.FromSeconds(Length), null, HasStarted: true));
        _time.Advance(TimeSpan.FromSeconds(60));

        Assert.False(viewModel.IsNextUpCountingDown);
        Assert.Single(_playbacks);

        PlayTo(2043);
        Assert.True(viewModel.IsNextUpCountingDown);
    }

    [Fact]
    public async Task CountingDownAtCredits_APlaybackThatFails_StartsNothing()
    {
        _device.CountsDownAtCredits = true;
        var viewModel = await PlayingAsync(Ted, AtCredits);
        PlayTo(2042);

        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Failed));
        _time.Advance(TimeSpan.FromSeconds(60));

        Assert.True(viewModel.IsFailed);
        Assert.False(viewModel.IsNextUpCountingDown);
        Assert.Single(_playbacks);
    }

    [Fact]
    public async Task AtCredits_MarkersThatComeWhileItPlays_BringTheScreen()
    {
        var viewModel = await PlayingAsync(Ted, AtCredits);
        Playback.RaiseMarkers([]);
        PlayTo(2035);

        Playback.RaiseMarkers([Credits]);
        PlayTo(2041);

        Assert.True(viewModel.IsNextUpScreenShown);
    }

    [Fact]
    public async Task AtCredits_AnEpisodeWithoutTheirMarker_ShowsTheScreenAtTheStoredTime()
    {
        var viewModel = await PlayingAsync(Ted, AtCredits);
        Playback.RaiseMarkers([]);

        PlayTo(2069);
        Assert.False(viewModel.IsNextUpScreenShown);

        PlayTo(2071);
        Assert.True(viewModel.IsNextUpScreenShown);
    }

    [Fact]
    public async Task AtCredits_CreditsThatSkipThemselves_BringNoScreen()
    {
        var viewModel = await PlayingAsync(Ted, AtCredits with { AutoSkipCredits = true });
        PlayTo(2039.75);

        PlayTo(2040.5);

        Assert.False(viewModel.IsNextUpScreenShown);
    }

    [Fact]
    public async Task WithShowNextUpOff_AnEpisodesEndLeavesThePlayer_AndNextStaysOnTheBar()
    {
        var viewModel = await PlayingAsync(Ted, MarkerSettings.Default with { NextUpEnabled = false });
        PlayTo(2099);
        Assert.False(viewModel.IsNextUpScreenShown);
        Assert.True(viewModel.HasNextEpisode);

        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

        Assert.False(viewModel.IsNextUpScreenShown);
        Assert.Equal(1, _navigation.PlayerLeaves);
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Single(_playbacks);
    }

    [Fact]
    public async Task ThirtySecondsBeforeTheEnd_TheScreenShows_WithTheEpisodeAndOnDeck()
    {
        _source.OnDeck = [new MediaCard("movie-9", CatalogItemTypes.Movie, "Alles Routine")];
        var viewModel = await PlayingAsync(Ted);

        PlayTo(2071);

        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.Equal("ted", viewModel.NextUpSeriesTitle);
        Assert.Equal("S1:E4", viewModel.NextUpCode);
        Assert.Equal("UP NEXT", viewModel.NextUpScreenLabel);
        Assert.Equal("January 11, 2024", viewModel.NextUpAirDate);
        Assert.Equal("37m", viewModel.NextUpRuntime);
        Assert.Equal("series-ted", _source.OnDeckExcept);
        Assert.Equal("Alles Routine", Assert.Single(viewModel.OnDeck).Title);
        Assert.False(viewModel.IsNextUpCountingDown);
        Assert.True(viewModel.StartsAfterCredits);
        Assert.True(viewModel.IsAutoPlayOn);
    }

    [Fact]
    public async Task AnEpisodeWithoutATitleOfItsOwn_ShowsOnlyItsCode()
    {
        _source.NextOne = Next with { Title = "Episode 4" };
        var viewModel = await PlayingAsync(Ted);

        PlayTo(2071);

        Assert.Equal("S1:E4", viewModel.NextUpCode);
        Assert.Empty(viewModel.NextUpTitle);
        Assert.Equal("Episode 4", viewModel.NextUpName);
    }

    [Fact]
    public async Task TheScreen_SaysNothingOfAStart_WhenTheNextEpisodeWaitsForTheViewer()
    {
        var viewModel = await PlayingAsync(Ted, MarkerSettings.Default with { AutoPlayNext = false });

        PlayTo(2071);

        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.False(viewModel.StartsAfterCredits);
        Assert.False(viewModel.IsAutoPlayOn);

        viewModel.ToggleAutoPlayCommand.Execute(null);

        Assert.True(viewModel.StartsAfterCredits);
        Assert.True(viewModel.IsAutoPlayOn);
    }

    [Fact]
    public async Task AtTheEnd_TheCountdownPlaysTheNextEpisode_AndCountsTowardsTheGate()
    {
        var viewModel = await PlayingAsync(Ted);
        PlayTo(2099);

        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
        Assert.True(viewModel.IsNextUpCountingDown);
        Assert.False(viewModel.StartsAfterCredits);
        Assert.Equal("Starts in 10s", viewModel.NextUpCountdownText);
        var ended = Playback;

        _time.Advance(TimeSpan.FromSeconds(10.1));

        Assert.NotSame(ended, Playback);
        Assert.Equal(PlayRequest.FromStart("episode-1-4"), Playback.Started);
        Assert.Equal(1, _streak.Count);
    }

    [Fact]
    public async Task KeepWatching_ReturnsToTheVideo_AndTheEndThenWaits()
    {
        var viewModel = await PlayingAsync(Ted);
        PlayTo(2071);

        viewModel.KeepWatchingCommand.Execute(null);
        Assert.False(viewModel.IsNextUpScreenShown);

        PlayTo(2099);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.False(viewModel.IsNextUpCountingDown);
    }

    [Fact]
    public async Task KeepWatching_ThenSkipCredits_TheEndCountsDown()
    {
        var viewModel = await PlayingAsync(Ted, AtCredits);
        PlayTo(2041);
        viewModel.KeepWatchingCommand.Execute(null);
        PlayTo(2042);
        Assert.Equal("Skip Credits", viewModel.SkipLabel);

        viewModel.SkipCommand.Execute(null);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.True(viewModel.IsNextUpCountingDown);
        Assert.Equal("Starts in 10s", viewModel.NextUpCountdownText);
    }

    [Fact]
    public async Task KeepWatching_ThenSkipIntro_TheEndStillWaits()
    {
        var viewModel = await PlayingAsync(Ted, AtCredits);
        Playback.RaiseMarkers([new PlaybackMarker(WatchMarkerKinds.Intro, 30, 90), Credits]);
        PlayTo(2041);
        viewModel.KeepWatchingCommand.Execute(null);

        // Back to the start for another look.
        viewModel.SeekTo(25);
        _position = 25;
        PlayTo(31);
        Assert.Equal("Skip Intro", viewModel.SkipLabel);
        viewModel.SkipCommand.Execute(null);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.False(viewModel.IsNextUpCountingDown);
    }

    [Fact]
    public async Task TheAutoPlaySwitch_IsSaved_AndStopsTheCountdown()
    {
        var viewModel = await PlayingAsync(Ted);
        PlayTo(2099);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

        viewModel.ToggleAutoPlayCommand.Execute(null);

        Assert.Equal([false], Playback.AutoPlaySwitches);
        Assert.Equal("Auto-play is off", viewModel.AutoPlayText);
        Assert.False(viewModel.IsNextUpCountingDown);
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Single(_playbacks);
    }

    [Fact]
    public async Task TheCreditsPillsTime_StandsWhileTheScreenCoversIt()
    {
        var viewModel = await PlayingAsync(Ted, MarkerSettings.Default with { NextUpPromptSeconds = 60 });
        PlayTo(2045);
        Assert.True(viewModel.IsNextUpScreenShown);

        PlayTo(2065);
        viewModel.KeepWatchingCommand.Execute(null);
        PlayTo(2066);

        Assert.True(viewModel.HasSkipPrompt);
        Assert.Equal("Skip Credits", viewModel.SkipLabel);
        Assert.InRange(viewModel.SkipProgress, 0, 0.2);
    }

    [Fact]
    public async Task TheSkipPill_GivesWayToTheScreen()
    {
        var viewModel = await PlayingAsync(Ted, MarkerSettings.Default with { NextUpPromptSeconds = 60 });

        PlayTo(2045);

        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.False(viewModel.HasSkipPrompt);
        viewModel.KeepWatchingCommand.Execute(null);
        PlayTo(2046);
        Assert.True(viewModel.HasSkipPrompt);
        Assert.Equal("Skip Credits", viewModel.SkipLabel);
    }

    [Fact]
    public async Task ATitleTheViewerStarts_OpensTheGateAgain_TheCountdownsStartDoesNot()
    {
        var viewModel = await PlayingAsync(Ted);
        PlayTo(2099);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
        _streak.RecordAutomatic();
        _time.Advance(TimeSpan.FromSeconds(10.1));
        Assert.Equal(2, _streak.Count);

        await viewModel.StartAsync(PlayRequest.Resume("episode-1-9"));

        Assert.Equal(0, _streak.Count);
    }

    [Fact]
    public async Task AtTheGate_TheScreenAsksWhetherYouAreStillWatching_AndWaits()
    {
        var viewModel = await PlayingAsync(Ted);
        // Two episodes before this one started by themselves, and this one's countdown makes three.
        _streak.RecordAutomatic();
        _streak.RecordAutomatic();
        PlayTo(2099);
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
        Assert.Equal("UP NEXT", viewModel.NextUpScreenLabel);
        _time.Advance(TimeSpan.FromSeconds(10.1));
        var waiting = Playback;

        waiting.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        _position = 0;
        PlayTo(2099);
        waiting.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));
        _time.Advance(TimeSpan.FromSeconds(10.1));

        Assert.Equal("STILL WATCHING?", viewModel.NextUpScreenLabel);
        Assert.False(viewModel.IsNextUpCountingDown);
        Assert.Same(waiting, Playback);
    }

    [Fact]
    public async Task AMoviesEnd_LeavesThePlayer()
    {
        var viewModel = await PlayingAsync(episode: null);
        PlayTo(2099);

        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

        Assert.Equal(1, _navigation.PlayerLeaves);
        Assert.False(viewModel.IsNextUpScreenShown);
    }

    [Fact]
    public async Task TheScreen_BlursAnUnwatchedNextEpisodesStill_AndLeavesItsDescriptionOut()
    {
        _spoilers = await SpoilerSwitches.StartedAsync();
        var viewModel = await PlayingAsync(Ted);

        PlayTo(2071);

        Assert.True(viewModel.IsNextUpScreenShown);
        Assert.True(viewModel.NextUpBlursStill);
        Assert.Equal("", viewModel.NextUpOverview);
        // The title stays.
        Assert.Equal("Schrei der Verlorenen", viewModel.NextUpTitle);
    }

    [Fact]
    public async Task TheScreen_ShowsANextEpisodeAlreadyStarted()
    {
        _spoilers = await SpoilerSwitches.StartedAsync();
        _source.NextOne = Next with { IsUnwatched = false };
        var viewModel = await PlayingAsync(Ted);

        PlayTo(2071);

        Assert.False(viewModel.NextUpBlursStill);
        Assert.Equal("Ted and John.", viewModel.NextUpOverview);
    }

    [Fact]
    public async Task TheScreen_KeepsTheSeriesArtStandingInForAStill()
    {
        _spoilers = await SpoilerSwitches.StartedAsync();
        _source.NextOne = Next with { StillIsEpisodeStill = false };
        var viewModel = await PlayingAsync(Ted);

        PlayTo(2071);

        Assert.False(viewModel.NextUpBlursStill);
        Assert.Equal("", viewModel.NextUpOverview);
    }

    [Fact]
    public async Task TheScreen_HidesNothing_WhileTheProfileHidesNothing()
    {
        _spoilers = await SpoilerSwitches.StartedAsync(images: false, overviews: false);
        var viewModel = await PlayingAsync(Ted);

        PlayTo(2071);

        Assert.False(viewModel.NextUpBlursStill);
        Assert.Equal("Ted and John.", viewModel.NextUpOverview);
    }

    [Fact]
    public async Task ASwitchChangedWhilePlaying_ShowsOnTheScreen()
    {
        _spoilers = await SpoilerSwitches.StartedAsync(images: false, overviews: false);
        var viewModel = await PlayingAsync(Ted);
        PlayTo(2071);

        await _spoilers.SetHidesImagesAsync(true);
        await _spoilers.SetHidesOverviewsAsync(true);
        PlayTo(2072);

        Assert.True(viewModel.NextUpBlursStill);
        Assert.Equal("", viewModel.NextUpOverview);
    }

    private sealed class FakeUpNextSource : IUpNextSource
    {
        public IReadOnlyList<MediaCard> OnDeck { get; set; } = [];

        public string? OnDeckExcept { get; private set; }

        public NextEpisode NextOne { get; set; } = Next;

        public ImageSizes? NextImages { get; private set; }

        public ImageSizes? PreviousImages { get; private set; }

        public Task<NextEpisode?> NextEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken)
        {
            NextImages = images;
            return Task.FromResult<NextEpisode?>(current == Ted ? NextOne : null);
        }

        public NextEpisode? Previous { get; set; }

        public Task<NextEpisode?> PreviousEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken)
        {
            PreviousImages = images;
            return Task.FromResult(Previous);
        }

        public Task<IReadOnlyList<MediaCard>> OnDeckAsync(string? exceptSeriesId, CancellationToken cancellationToken)
        {
            OnDeckExcept = exceptSeriesId;
            return Task.FromResult(OnDeck);
        }
    }
}
