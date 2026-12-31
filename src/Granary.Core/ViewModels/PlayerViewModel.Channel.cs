using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Playback;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// A Live TV channel (PlayRequest.Channel): the player stays, and the channel it watches says what plays (ChannelWatchViewModel).
// What belongs to a title of the library is off meanwhile: Next Up, the marked parts, speed, versions and reports.
public sealed partial class PlayerViewModel
{
    private readonly Func<ChannelWatchViewModel>? _channels;

    /// <summary>What is watched, while the player is a TV set; null while it plays a title.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChannel))]
    public partial ChannelWatchViewModel? Channel { get; private set; }

    public bool IsChannel => Channel is not null;

    private void StartChannel(PlayRequest request)
    {
        // Nothing plays until the channel says what.
        _engine.Stop();
        Title = "";
        Subtitle = "";
        if (_channels is null)
        {
            Fail(PlaybackUnavailableException.NotOfferedText, canRetry: false);
            return;
        }
        var channel = _channels();
        Channel = channel;
        channel.PropertyChanged += OnChannelChanged;
        channel.Open(request.ChannelId, new ChannelPlayer(this, channel));
    }

    private void EndChannel()
    {
        if (Channel is { } channel)
        {
            Channel = null;
            channel.PropertyChanged -= OnChannelChanged;
            channel.Dispose();
        }
    }

    private void OnChannelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChannelWatchViewModel.PlayerTitle) && sender == Channel)
        {
            NameChannel();
        }
    }

    // The window and Windows' media controls name the channel and what is on it, as the web's tab does.
    private void NameChannel()
    {
        if (Channel is { } channel && _playback is { } playback)
        {
            Title = channel.PlayerTitle;
            Subtitle = "";
            MediaInfo = new PlaybackMediaInfo(channel.Hud.HasProgram ? channel.Hud.Heading : Title, channel.Look?.Label ?? "", playback.MediaInfo.Artwork);
        }
    }

    /// <summary>The player as the channel sees it. One whose channel is over does nothing any more.</summary>
    private sealed class ChannelPlayer(PlayerViewModel player, ChannelWatchViewModel channel) : IChannelPlayer
    {
        private bool IsCurrent => player.Channel == channel;

        public async void Play(IServerPlayback playback, PlayRequest request)
        {
            if (!IsCurrent)
            {
                await playback.DisposeAsync();
                return;
            }
            player.BeginTitle();
            player.TakePlayback(playback);
            player.NameChannel();
            try
            {
                await playback.StartAsync(request, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // A playback says itself that it failed; this one did not get that far.
                player._logger.LogError("A channel's picture could not be started ({Failure})", ex.GetType().Name);
            }
        }

        public void StopPicture()
        {
            if (IsCurrent)
            {
                player.BeginTitle();
                player._engine.Stop();
            }
        }

        public void PlayFrom(double seconds)
        {
            if (IsCurrent && player.IsPlaying)
            {
                player.CancelStep();
                player.SeekLocally(seconds);
                player._engine.SetPaused(false);
            }
        }

        public void Say(PlaybackNotice notice) => player.ShowNotice(notice);

        public void Close()
        {
            if (!IsCurrent)
            {
                return;
            }
            player.Leave();
            player._navigation.LeavePlayer();
            if (player._navigation.Current != Abstractions.AppRoute.LiveTv)
            {
                player._navigation.ShowSection(Abstractions.AppRoute.LiveTv);
            }
        }
    }
}
