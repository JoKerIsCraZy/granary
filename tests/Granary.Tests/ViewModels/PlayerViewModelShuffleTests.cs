using System.Net;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Granary.Tests.Settings;

namespace Granary.Tests.ViewModels;

/// <summary>A shuffle owns what comes next until the viewer leaves it or starts a title from On Deck.</summary>
public sealed class PlayerViewModelShuffleTests
{
    private const string Path = "api/v2/shuffles/17";
    private const string Advance = Path + "/advance";
    private const string Skip = Path + "/skip";
    private const string Movie = """
        {"type":"movie","content_id":"film","title":"Heat","poster_url":"/poster","backdrop_url":"/wide","overview":"A detective."}
        """;
    private const string Episode = """
        {"type":"episode","content_id":"e1","title":"Chapter 1","series_title":"Lupin","season_number":2,"episode_number":1,
         "poster_url":"/still","backdrop_url":"/series","overview":"A surprise.","air_date":"2026-10-23","runtime":52}
        """;
    private const string Another = """{"type":"movie","content_id":"other","title":"Alien"}""";
    private static readonly PlayingEpisode Playing = new("e1", "series", "Lupin", 2, 1);
    private readonly LibraryHarness _harness = new();
    private readonly FakePlaybackEngine _engine = new();
    private readonly List<FakeServerPlayback> _playbacks = [];
    private readonly AutoPlayStreak _streak = new();
    private readonly Episodes _episodes = new();

    private FakeServerPlayback Playback => _playbacks[^1];

    private static string Shuffle(string current, string next) => $$$"""
        { "id":"17","scope":{"kind":"season","id":"season-2","title":"Partie 2","parent_title":"Lupin"},
          "current":{{{current}}},"next":{{{next}}} }
        """;

    private async Task<PlayerViewModel> StartAsync(bool movie = false, bool spoilers = false, bool multipart = false)
    {
        var shuffle = movie ? Shuffle(Movie, Episode) : Shuffle(Episode, Movie);
        _harness.Silo.On(HttpMethod.Post, "api/v2/shuffles", ScriptedSilo.Json(HttpStatusCode.Created, shuffle));
        _harness.Answer(Path, shuffle);
        var api = new LibraryPageApi(_harness.Silo.Http);
        var started = await api.StartShuffleAsync(ScriptedSilo.Base, "7", new LibraryShuffleScope("season", "season-2"),
            TestContext.Current.CancellationToken);
        var player = new PlayerViewModel(_engine, new ImmediateDispatcher(), _harness.Navigation, () =>
        {
            var playback = new FakeServerPlayback { DurationSeconds = 600, Episode = movie ? null : Playing };
            _playbacks.Add(playback);
            return playback;
        }, new PlaybackStops(), _harness.Clock, _episodes, _streak,
            spoilers: spoilers ? await SpoilerSwitches.StartedAsync(images: true, overviews: true) : null,
            shuffles: api, session: _harness.Session);
        await player.StartAsync(PlayRequest.Shuffled(started, "srv1", "7"));
        if (multipart)
        {
            var first = new WatchFileVersion
            {
                FileId = "1", PresentationKind = "split_episode", PresentationGroupKey = "g", PresentationPartIndex = 1,
                PresentationPartTotal = 2, Resolution = "1080p",
            };
            Playback.PlayingFileId = "1";
            Playback.Versions =
            [
                first, first with { FileId = "other", EditionKey = "director", PresentationPartIndex = 2 },
                first with { FileId = "small", Resolution = "480p", PresentationPartIndex = 2 },
                first with { FileId = "2", PresentationPartIndex = 2 },
            ];
        }
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        return player;
    }

    private void End() => Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Ended));

    private void PlayTo(int seconds) => _engine.RaiseState(new PlaybackSnapshot(true, false,
        TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(600), null, HasStarted: true));

    private void Post(string path, string body) => _harness.Silo.On(HttpMethod.Post, path, ScriptedSilo.Json(HttpStatusCode.OK, body));

    [Fact]
    public async Task AnEpisodeHasNoSequentialTransport_AndTheMovieOnOfferHasNoEpisodeLabel()
    {
        using var player = await StartAsync(spoilers: true);
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Get, Path));
        Assert.False(player.HasNextEpisode);
        Assert.False(player.ShowsEpisodeSlots);
        await player.PlayNextEpisodeCommand.ExecuteAsync(null);
        await player.PlayPreviousEpisodeCommand.ExecuteAsync(null);
        Assert.Single(_playbacks);
        Assert.Equal(0, _episodes.Lookups);

        End();

        Assert.Single(_harness.Silo.SentTo(HttpMethod.Get, Path));
        Assert.True(player.IsNextUpScreenShown);
        Assert.True(player.HasNextItem);
        Assert.True(player.CanPickAnother);
        Assert.Equal("Shuffling Lupin · Season 2", player.ShuffleLabel);
        Assert.Equal("UP NEXT AT RANDOM", player.NextUpScreenLabel);
        Assert.Equal("Heat", player.NextUpSeriesTitle);
        Assert.Empty(player.NextUpCode);
        Assert.Equal("Heat", player.NextUpEpisodeText);
        Assert.Equal("A detective.", player.NextUpOverview);
        Assert.False(player.NextUpBlursStill);
        Assert.Equal(ScriptedSilo.Url("wide"), player.NextUpStill);
    }

    [Fact]
    public async Task AShuffledMovie_OffersTheEpisodeWithItsOwnSpoilerState()
    {
        using var player = await StartAsync(movie: true, spoilers: true);
        End();

        Assert.True(player.IsNextUpScreenShown);
        Assert.False(player.HasLeft);
        Assert.Equal("Lupin", player.NextUpSeriesTitle);
        Assert.Equal("S2:E1", player.NextUpCode);
        Assert.Equal("Chapter 1", player.NextUpTitle);
        Assert.Equal(ScriptedSilo.Url("still"), player.NextUpStill);
        Assert.True(player.NextUpBlursStill);
        Assert.Empty(player.NextUpOverview);

        string started = Episode.Replace("\"type\"", "\"position_seconds\": 35, \"type\"", StringComparison.Ordinal);
        Post(Skip, Shuffle(Movie, started));
        await player.PickAnotherCommand.ExecuteAsync(null);
        Assert.False(player.NextUpBlursStill);
        Assert.Equal("A surprise.", player.NextUpOverview);
    }

    [Fact]
    public async Task PlayNow_PlaysTheCurrentTheServerReturns_AndCarriesTheSameShuffleIntoTheNextCountdown()
    {
        using var player = await StartAsync();
        End();
        Post(Advance, Shuffle(Another, Episode));

        await player.PlayNextNowCommand.ExecuteAsync(null);

        Assert.Equal("""{"from_content_id":"e1"}""", Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, Advance)).Body);
        Assert.True(Playback.Started!.FromBeginning);
        Assert.Equal("other", Playback.Started.ContentId);
        Assert.Equal("17", Playback.Started.Shuffle?.Id);
        Assert.Equal("7", Playback.Started.OnlyForProfile);
        Assert.Equal("srv1", Playback.Started.OnlyForServer);
        Assert.Equal(1, _playbacks[0].Stops);
        Assert.Equal(0, _streak.Count);
        Assert.Empty(_harness.Navigation.Navigations);

        _harness.Answer(Path, Shuffle(Another, Episode));
        Post(Advance, Shuffle(Episode, Movie));
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        End();
        _harness.Clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("e1", Playback.Started!.ContentId);
        Assert.True(Playback.Started.FromBeginning);
        Assert.Equal(1, _streak.Count);
        Assert.Equal("""{"from_content_id":"other"}""", _harness.Silo.SentTo(HttpMethod.Post, Advance)[1].Body);
    }

    [Fact]
    public async Task PickAnother_ReplacesTheAnnouncedPick_AndRestartsItsCountdown()
    {
        using var player = await StartAsync();
        _harness.Answer(Path, Shuffle(Episode, Another));
        End();
        _harness.Clock.Advance(TimeSpan.FromSeconds(8));
        Assert.Equal("Alien", player.NextUpTitle);
        Post(Skip, Shuffle(Episode, Movie));
        Post(Advance, Shuffle(Movie, Episode));

        await player.PickAnotherCommand.ExecuteAsync(null);

        Assert.Equal("""{"next_content_id":"other"}""", Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, Skip)).Body);
        Assert.Equal("Heat", player.NextUpTitle);
        _harness.Clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Single(_playbacks);
        _harness.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("film", Playback.Started!.ContentId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASinglePickOrAnExhaustedScope_ShowsFinishedWithoutACountdown(bool conflict)
    {
        using var player = await StartAsync();
        _harness.Answer(Path, conflict ? ScriptedSilo.Problem(409, ProblemCodes.Conflict) : ScriptedSilo.Json(HttpStatusCode.OK, Shuffle(Episode, Episode)));
        End();

        Assert.True(player.IsNextUpScreenShown);
        Assert.False(player.HasNextItem);
        Assert.False(player.CanPickAnother);
        Assert.False(player.IsNextUpCountingDown);
        Assert.Null(player.NextUpStill);
        _harness.Clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Post, Advance));
        Assert.Single(_playbacks);
    }

    [Fact]
    public async Task AFailedReadKeepsThePick_AndFailedChangesCanBeRetriedWithoutCountingAnAdvance()
    {
        using var player = await StartAsync();
        _harness.Answer(Path, ScriptedSilo.NetworkError());
        _harness.Silo.On(HttpMethod.Post, Skip, ScriptedSilo.NetworkError());
        _harness.Silo.On(HttpMethod.Post, Advance, ScriptedSilo.NetworkError());
        End();
        Assert.Equal("Heat", player.NextUpTitle);

        await player.PickAnotherCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't pick another.", player.ShuffleError);
        Assert.Equal("Heat", player.NextUpTitle);
        await player.PlayNextNowCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't continue the shuffle.", player.ShuffleError);
        Assert.False(player.IsNextUpCountingDown);
        Assert.Equal(0, _streak.Count);
        Post(Advance, Shuffle(Movie, Episode));
        await player.PlayNextNowCommand.ExecuteAsync(null);
        Assert.Equal("film", Playback.Started!.ContentId);
        Assert.Empty(player.ShuffleError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RetryingPickAnotherAfterAnError_GivesTheOfferAFullCountdown(bool replaced)
    {
        using var player = await StartAsync();
        End();
        _harness.Clock.Advance(TimeSpan.FromSeconds(8));
        _harness.Silo.On(HttpMethod.Post, Skip, ScriptedSilo.NetworkError());
        await player.PickAnotherCommand.ExecuteAsync(null);
        Assert.False(player.IsNextUpCountingDown);
        _harness.Clock.Advance(TimeSpan.FromSeconds(12));
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Post, Advance));

        // The server can keep the same offer if it is the only title left in this cycle.
        var pick = replaced ? Another : Movie;
        Post(Skip, Shuffle(Episode, pick));
        Post(Advance, Shuffle(pick, Episode));
        await player.PickAnotherCommand.ExecuteAsync(null);

        Assert.Empty(player.ShuffleError);
        Assert.Equal(replaced ? "Alien" : "Heat", player.NextUpTitle);
        Assert.True(player.IsNextUpCountingDown);
        Assert.Equal(1, player.NextUpCountdownLeft);
        _harness.Clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Single(_playbacks);
        _harness.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(replaced ? "other" : "film", Playback.Started!.ContentId);
        Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, Advance));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("stop")]
    [InlineData("profile")]
    public async Task ADelayedRetry_CannotOverrideTurningOffAutoPlayOrLeaving(string action)
    {
        using var player = await StartAsync();
        End();
        _harness.Silo.On(HttpMethod.Post, Skip, ScriptedSilo.NetworkError());
        await player.PickAnotherCommand.ExecuteAsync(null);
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, Skip, LibraryHarness.Held(release, Shuffle(Episode, Another)));
        var retry = player.PickAnotherCommand.ExecuteAsync(null);
        switch (action)
        {
            case "off":
                player.ToggleAutoPlayCommand.Execute(null);
                break;
            case "stop":
                _harness.Silo.On(HttpMethod.Delete, Path, ScriptedSilo.NoContent());
                player.StopShufflingCommand.Execute(null);
                break;
            case "profile":
                _harness.Session.ProfileId = "8";
                _harness.Session.RaiseChanged();
                break;
        }
        release.SetResult();
        await retry;

        Assert.Equal(action == "off" ? "Alien" : "", player.NextUpTitle);
        Assert.Equal(action != "off", player.HasLeft);
        Assert.False(player.IsNextUpCountingDown);
        _harness.Clock.Advance(TimeSpan.FromSeconds(12));
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Post, Advance));
        Assert.Single(_playbacks);
    }

    [Fact]
    public async Task ARefreshAfterALostAdvance_OffersTheUnplayedCurrentBeforeTheServersNext()
    {
        using var player = await StartAsync();
        _harness.Answer(Path, Shuffle(Movie, Another));
        End();

        Assert.Equal("Heat", player.NextUpTitle);
        Assert.False(player.CanPickAnother);
        Post(Advance, Shuffle(Movie, Another));
        await player.PlayNextNowCommand.ExecuteAsync(null);

        Assert.Equal("""{"from_content_id":"e1"}""", Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, Advance)).Body);
        Assert.Equal("film", Playback.Started!.ContentId);
    }

    [Fact]
    public async Task TurningOffAutoPlayDuringAnAdvance_KeepsThePickForPlayNow()
    {
        using var player = await StartAsync();
        End();
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, Advance, LibraryHarness.Held(release, Shuffle(Another, Episode)));
        _harness.Clock.Advance(TimeSpan.FromSeconds(10));
        var automatic = player.UpdatingShuffle;
        Assert.True(player.IsChangingShuffle);
        player.ToggleAutoPlayCommand.Execute(null);

        release.SetResult();
        await automatic;

        Assert.Single(_playbacks);
        Assert.Equal(0, _streak.Count);
        Assert.Equal("Alien", player.NextUpTitle);
        Assert.False(player.CanPickAnother);
        Assert.False(player.IsNextUpCountingDown);
        await player.PlayNextNowCommand.ExecuteAsync(null);
        Assert.Equal("other", Playback.Started!.ContentId);
    }

    [Fact]
    public async Task AProfileChange_ClosesTheShuffleAndRejectsAnOldStartEvenIfThePlayerWasHidden()
    {
        using var player = await StartAsync();
        var request = Playback.Started!;
        _harness.Session.ProfileId = "8";
        _harness.Session.RaiseChanged();

        Assert.True(player.HasLeft);
        Assert.False(player.IsShuffling);
        Assert.Equal(1, _harness.Navigation.PlayerLeaves);
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Delete, Path));

        await player.StartAsync(request);
        Assert.True(player.IsFailed);
        Assert.False(player.IsShuffling);
        Assert.Single(_playbacks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReadThatArrivesAfterPickAnother_CannotChangeTheOfferOrItsCountdown(bool failed)
    {
        using var player = await StartAsync();
        var release = new TaskCompletionSource();
        _harness.Answer(Path, LibraryHarness.Held(release, Shuffle(Episode, Movie)));
        End();
        var refresh = player.UpdatingShuffle;
        _harness.Silo.On(HttpMethod.Post, Skip, failed ? ScriptedSilo.NetworkError() : ScriptedSilo.Json(HttpStatusCode.OK, Shuffle(Episode, Another)));
        await player.PickAnotherCommand.ExecuteAsync(null);

        release.SetResult();
        await refresh;

        Assert.Equal(failed ? "Heat" : "Alien", player.NextUpTitle);
        Assert.Equal(!failed, player.IsNextUpCountingDown);
    }

    [Theory]
    [InlineData("close")]
    [InlineData("stop")]
    [InlineData("server")]
    [InlineData("profile")]
    [InlineData("onDeck")]
    public async Task ADelayedAdvance_CannotRestartThePlayerAfterLeaving(string leave)
    {
        using var player = await StartAsync();
        End();
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, Advance, LibraryHarness.Held(release, Shuffle(Movie, Episode)));
        _harness.Silo.On(HttpMethod.Delete, Path, ScriptedSilo.NetworkError());
        var advance = player.PlayNextNowCommand.ExecuteAsync(null);
        // Neither another Play nor the countdown may start a second request.
        player.PlayNextNowCommand.Execute(null);
        _harness.Clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Single(_harness.Silo.SentTo(HttpMethod.Post, Advance));
        switch (leave)
        {
            case "stop":
                player.StopShufflingCommand.Execute(null);
                Assert.True(player.HasLeft);
                Assert.Equal(1, _harness.Navigation.PlayerLeaves);
                break;
            case "close":
                player.CloseCommand.Execute(null);
                break;
            case "server":
                _harness.Session.ActiveServer = ScriptedSilo.Entry("srv2", new Uri("https://elsewhere.test/"));
                break;
            case "profile":
                _harness.Session.ProfileId = "8";
                break;
            case "onDeck":
                await player.PlayOnDeckCommand.ExecuteAsync(new MediaCard("other", CatalogItemTypes.Movie, "Alien"));
                break;
        }
        release.SetResult();
        await advance;

        Assert.Equal(leave == "stop" ? 1 : 0, _harness.Silo.SentTo(HttpMethod.Delete, Path).Count);
        if (leave == "onDeck")
        {
            Assert.Equal(PlayRequest.Resume("other"), Playback.Started);
        }
        else
        {
            Assert.Single(_playbacks);
        }
    }

    [Fact]
    public async Task CancellingTheCard_DisarmsTheEndAndDropsAnAdvanceInFlight()
    {
        using var player = await StartAsync();
        Playback.RaiseMarkers([new PlaybackMarker(WatchMarkerKinds.Credits, 540, 600)]);
        PlayTo(539);
        PlayTo(541);
        Assert.True(player.IsNextUpCardShown);
        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Post, Advance, LibraryHarness.Held(release, Shuffle(Movie, Episode)));
        var advance = player.PlayNextNowCommand.ExecuteAsync(null);
        player.CancelNextUpCommand.Execute(null);
        release.SetResult();
        await advance;

        End();

        Assert.True(player.IsNextUpScreenShown);
        Assert.False(player.IsNextUpCountingDown);
        Assert.Single(_playbacks);
    }

    [Fact]
    public async Task EveryPartPlaysBeforeTheShuffleMovesOn()
    {
        using var player = await StartAsync(multipart: true);
        PlayTo(569);
        PlayTo(571);
        Assert.False(player.IsNextUpScreenShown);
        End();

        Assert.Equal("2", Playback.Started!.PinnedFileId);
        Assert.Equal("e1", Playback.Started.ContentId);
        Assert.True(Playback.Started.FromBeginning);
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Get, Path));
        Assert.Empty(_harness.Silo.SentTo(HttpMethod.Post, Advance));
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        End();
        Assert.True(player.IsNextUpScreenShown);
    }

    private sealed class Episodes : IUpNextSource
    {
        public int Lookups { get; private set; }

        public Task<NextEpisode?> NextEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken)
        {
            Lookups++;
            return Task.FromResult<NextEpisode?>(new NextEpisode("sequential", 2, 2, "Wrong"));
        }

        public Task<NextEpisode?> PreviousEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken)
        {
            Lookups++;
            return Task.FromResult<NextEpisode?>(null);
        }

        public Task<IReadOnlyList<MediaCard>> OnDeckAsync(string? exceptSeriesId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaCard>>([]);
    }
}
