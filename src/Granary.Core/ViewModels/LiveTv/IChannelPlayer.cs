using Granary.Core.Abstractions;
using Granary.Core.Playback;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>The player as a watched channel sees it.</summary>
public interface IChannelPlayer
{
    /// <summary>Plays <paramref name="playback"/> in place of whatever plays.</summary>
    void Play(IServerPlayback playback, PlayRequest request);

    /// <summary>Ends what plays: the channel has no picture.</summary>
    void StopPicture();

    /// <summary>Moves a scheduled program's picture to where the channel is, and plays on.</summary>
    void PlayFrom(double seconds);

    void Say(PlaybackNotice notice);

    /// <summary>Minimizes the player and opens Live TV's guide, at one program or at now.</summary>
    void ShowGuide(LiveTvGuideRouteParameter guide);

    /// <summary>Leaves the player for Live TV's page.</summary>
    void Close();
}
