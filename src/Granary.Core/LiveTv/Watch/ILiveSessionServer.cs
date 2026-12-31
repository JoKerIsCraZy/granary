using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Watch;

/// <summary>What a <see cref="LiveSessionController"/> asks of the server, for the profile that opened the player.</summary>
public interface ILiveSessionServer
{
    /// <summary>The installation the start is checked against.</summary>
    Task<string> GetInstallationIdAsync(CancellationToken cancellationToken);

    /// <summary>What the player takes of this channel beyond H.264, asked once per start.</summary>
    Task<TvClientCapabilities> GetCapabilitiesAsync(string channelId, CancellationToken cancellationToken);

    Task<TvLiveSession> StartAsync(string channelId, TvLiveSessionStart start, CancellationToken cancellationToken);

    Task<TvLiveSession> ReadAsync(string sessionId, CancellationToken cancellationToken);

    Task<TvLiveSession> SendHeartbeatAsync(string sessionId, bool isPaused, LiveStalls stalls, CancellationToken cancellationToken);

    /// <summary>The stops on their way: the app waits for them before it closes.</summary>
    Task Stopping { get; }

    /// <summary>Stops a session without waiting for it or failing.</summary>
    void Stop(string sessionId);

    /// <summary>The channel's HEVC gave no picture here: <see cref="GetCapabilitiesAsync"/> leaves it out from now on.</summary>
    void HevcFailed(string channelId);

    /// <summary>What follows a refusal: the same, another, or null to ask at once for what the capabilities say now.</summary>
    /// <param name="tookHevc">The start said the player takes HEVC.</param>
    LiveRefusal? AfterRefusal(string channelId, LiveRefusal refusal, bool tookHevc);
}

/// <summary>How often a session's picture stopped to wait for more, and for how long in all.</summary>
public readonly record struct LiveStalls(int Count, TimeSpan Length)
{
    public LiveStalls With(TimeSpan stall) => new(Count + 1, Length + stall);
}
