using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv.Watch;

/// <summary>What a watched channel is made of: one of each per session, stream or program.</summary>
public interface IChannelParts
{
    /// <summary>The live sessions of one profile on one server.</summary>
    /// <param name="maxBitrateKbps">The viewer's bitrate limit; null for none.</param>
    ILiveSessionServer Sessions(Uri server, string profileId, Func<Task<int?>> maxBitrateKbps);

    /// <summary>The picture of a live channel's session.</summary>
    LiveChannelPlayback Live(LiveChannelSource source);

    /// <summary>The picture of a scheduled channel's program: a library title's, played by the channel's clock.</summary>
    IServerPlayback Program();
}

/// <summary>The app's own <see cref="IChannelParts"/>.</summary>
public sealed class ChannelParts(LiveTvApi api, PlaybackApi playback, IPlaybackDeviceProbe device, LiveHevcMarks hevc, LiveTvFeature feature, LiveTvClock clock,
    IPlaybackEngine engine, IMediaProxy proxy, LivePlaylistReader playlists, Func<IServerPlayback> programs, IUiDispatcher dispatcher, TimeProvider time,
    ILoggerFactory loggers) : IChannelParts
{
    public ILiveSessionServer Sessions(Uri server, string profileId, Func<Task<int?>> maxBitrateKbps) =>
        new LiveSessionServer(api, playback, device, hevc, feature, loggers.CreateLogger<LiveSessionServer>(), server, profileId, maxBitrateKbps);

    public LiveChannelPlayback Live(LiveChannelSource source) =>
        new(source, engine, proxy, playlists, clock, dispatcher, time, loggers.CreateLogger<LiveChannelPlayback>());

    public IServerPlayback Program() => programs();
}
