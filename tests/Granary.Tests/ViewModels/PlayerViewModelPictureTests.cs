using Granary.Core.Abstractions;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Granary.Tests.Fakes;

namespace Granary.Tests.ViewModels;

/// <summary>The player page's Fill screen and Playback info.</summary>
public sealed class PlayerViewModelPictureTests
{
    private readonly FakePlaybackEngine _engine = new();
    private readonly ManualTimeProvider _time = new();
    private readonly List<FakeServerPlayback> _playbacks = [];

    private FakeServerPlayback Playback => _playbacks[^1];

    private async Task<PlayerViewModel> PlayingAsync()
    {
        var viewModel = new PlayerViewModel(_engine, new ImmediateDispatcher(), new RecordingNavigation(), () =>
        {
            var playback = new FakeServerPlayback { DurationSeconds = 2700 };
            _playbacks.Add(playback);
            return playback;
        }, new PlaybackStops(), _time);
        await viewModel.StartAsync(PlayRequest.Resume("episode-1"));
        Playback.Raise(new ServerPlaybackStatus(ServerPlaybackPhase.Playing));
        return viewModel;
    }

    [Fact]
    public async Task FillScreen_FillsThePicture_UntilAnotherTitleStarts()
    {
        var viewModel = await PlayingAsync();

        viewModel.ToggleFillCommand.Execute(null);
        Assert.True(viewModel.IsFillingScreen);
        Assert.True(_engine.Fill);

        await viewModel.StartAsync(PlayRequest.Resume("episode-2"));
        Assert.False(viewModel.IsFillingScreen);
        Assert.False(_engine.Fill);
    }

    [Fact]
    public async Task PlaybackInfo_IsReadAgainEverySecond_WhileItShows()
    {
        var viewModel = await PlayingAsync();
        viewModel.SetPictureSize(1920, 1080);
        _engine.Stats = new PlaybackStats(1280, 720, 0, 0, "d3d11va");

        viewModel.TogglePlaybackInfoCommand.Execute(null);
        Assert.True(viewModel.IsPlaybackInfoShown);
        Assert.Equal("1920x1080", Row(viewModel, "Player dimensions"));
        Assert.Equal("0", Row(viewModel, "Dropped frames"));
        var shown = viewModel.PlaybackInfoSections;

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Same(shown, viewModel.PlaybackInfoSections);
        _engine.Stats = _engine.Stats with { DroppedFrames = 4 };
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("4", Row(viewModel, "Dropped frames"));

        viewModel.TogglePlaybackInfoCommand.Execute(null);
        _engine.Stats = _engine.Stats with { DroppedFrames = 9 };
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(viewModel.IsPlaybackInfoShown);
        Assert.Equal("4", Row(viewModel, "Dropped frames"));
    }

    private static PlaybackStreamInfo Stream(string delivery, string reason) => new(
        new PlaybackPlan { Delivery = delivery, DecisionReason = reason },
        new Uri("https://private.example/stream?ticket=private"),
        new WatchFileVersion { AudioTracks = [new WatchAudioTrack { Title = "private" }] }, null, AudioOrdinal: 0);

    [Fact]
    public async Task TheExplanationAndPreview_FollowOnlyTheStreamThatLoaded()
    {
        var player = await PlayingAsync();
        Playback.TakePlan(Stream(PlaybackDeliveries.OriginalHttp, "validated_original_playback"));
        Playback.PlayStream();
        player.TogglePlaybackInfoCommand.Execute(null);
        Assert.Equal("Direct Play", player.PlaybackExplanation.Heading);
        player.TogglePlaybackPreviewCommand.Execute(null);
        Assert.Contains("Direct Play", player.PlaybackPreview, StringComparison.Ordinal);
        Assert.DoesNotContain("private", player.PlaybackPreview, StringComparison.OrdinalIgnoreCase);

        Playback.TakePlan(Stream(PlaybackDeliveries.ServerTranscodeHls, "quality_fixed_rung"));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("Direct Play", player.PlaybackExplanation.Heading);
        Assert.True(player.IsPlaybackPreviewShown);

        Playback.PlayStream();
        Assert.Equal("Why is it transcoding?", player.PlaybackExplanation.Heading);
        Assert.False(player.IsPlaybackPreviewShown);
        Assert.Equal("Transcode", Row(player, "Play method"));
        player.TogglePlaybackPreviewCommand.Execute(null);
        Assert.Contains("selected quality", player.PlaybackPreview, StringComparison.Ordinal);

        await player.StartAsync(PlayRequest.Resume("episode-2"));
        Assert.Empty(player.PlaybackExplanation.Heading);
        Assert.False(player.IsPlaybackPreviewShown);
    }

    [Fact]
    public async Task Copy_BetweenALoadAndTheNextRefresh_DiscardsTheOldPreview()
    {
        var player = await PlayingAsync();
        Playback.StreamInfo = Stream(PlaybackDeliveries.ServerTranscodeHls, "quality_fixed_rung");
        player.TogglePlaybackInfoCommand.Execute(null);
        player.TogglePlaybackPreviewCommand.Execute(null);
        Assert.True(player.IsPlaybackPreviewShown);

        Playback.StreamInfo = Stream(PlaybackDeliveries.ServerTranscodeHls, "quality_device_limit");
        player.CopyPlaybackInfo(_ => throw new InvalidOperationException());

        Assert.False(player.IsPlaybackPreviewShown);
        Assert.Empty(player.PlaybackCopyStatus);
    }

    [Fact]
    public async Task Copy_UsesExactlyThePreview_UntilItCloses_AndReportsFailureOrSuccess()
    {
        var player = await PlayingAsync();
        _engine.Stats = new PlaybackStats(1920, 1080, 2, 1, "no");
        player.TogglePlaybackInfoCommand.Execute(null);
        player.CopyPlaybackInfo(_ => throw new InvalidOperationException());
        player.TogglePlaybackPreviewCommand.Execute(null);
        string preview = player.PlaybackPreview;
        Assert.Contains("Dropped frames · 2", preview, StringComparison.Ordinal);
        _engine.Stats = _engine.Stats with { DroppedFrames = 7 };
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(preview, player.PlaybackPreview);
        Assert.Equal("7", Row(player, "Dropped frames"));

        player.CopyPlaybackInfo(_ => false);
        Assert.Equal("Failed to copy to clipboard", player.PlaybackCopyStatus);
        string? copied = null;
        player.CopyPlaybackInfo(text =>
        {
            copied = text;
            return true;
        });
        Assert.Equal(preview, copied);
        Assert.Equal("Copied to clipboard", player.PlaybackCopyStatus);

        player.TogglePlaybackPreviewCommand.Execute(null);
        Assert.Empty(player.PlaybackCopyStatus);
        Assert.Empty(player.PlaybackPreview);
        player.TogglePlaybackPreviewCommand.Execute(null);
        Assert.Contains("Dropped frames · 7", player.PlaybackPreview, StringComparison.Ordinal);
        player.TogglePlaybackInfoCommand.Execute(null);
        Assert.Empty(player.PlaybackPreview);
        player.TogglePlaybackPreviewCommand.Execute(null);
        player.CopyPlaybackInfo(_ => throw new InvalidOperationException());
    }

    private static string Row(PlayerViewModel viewModel, string label) =>
        viewModel.PlaybackInfoSections.SelectMany(s => s.Rows).First(r => r.Label == label).Value;
}
