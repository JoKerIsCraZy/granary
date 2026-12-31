using System.Collections.Concurrent;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// A live player's requests for the profile that opened it (the web's <c>hooks/useLiveSession.ts</c>): the session belongs to that
/// profile, so every one names it and is not sent once another acts.
/// </summary>
/// <param name="maxBitrateKbps">The viewer's bitrate limit, which is read from their settings; null for none.</param>
public sealed class LiveSessionServer(LiveTvApi api, PlaybackApi playback, IPlaybackDeviceProbe device, LiveHevcMarks hevc, LiveTvFeature feature,
    ILogger<LiveSessionServer> logger, Uri server, string profileId, Func<Task<int?>> maxBitrateKbps) : ILiveSessionServer
{
    /// <summary>A start waits this long for the viewer's limit, then asks for H.264: a 4K channel must not run over a limit nobody read.</summary>
    private static readonly TimeSpan LimitBudget = TimeSpan.FromSeconds(2);

    // One per server: it changes only when the server is installed anew.
    private static readonly ConcurrentDictionary<Uri, string> Installations = new();

    public async Task<string> GetInstallationIdAsync(CancellationToken cancellationToken)
    {
        if (Installations.TryGetValue(server, out string? known))
        {
            return known;
        }
        var capabilities = await playback.GetCapabilitiesAsync(server, cancellationToken);
        string id = capabilities.InstallationId ?? "";
        if (id.Length > 0)
        {
            Installations[server] = id;
        }
        return id;
    }

    public async Task<TvClientCapabilities> GetCapabilitiesAsync(string channelId, CancellationToken cancellationToken)
    {
        if (feature.Capabilities is not { LiveHevc: true } || hevc.LeavesOut(channelId)
            || !device.Facts.HardwareTenBitVideoCodecs.Contains("hevc", StringComparer.OrdinalIgnoreCase))
        {
            return TvClientCapabilities.None;
        }
        int? limit;
        try
        {
            limit = await maxBitrateKbps().WaitAsync(LimitBudget, cancellationToken);
        }
        catch (Exception ex) when (ex is TimeoutException || ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            return TvClientCapabilities.None;
        }
        // mpv shows either range on any screen: it brings HDR down to SDR where it has to.
        return new TvClientCapabilities(["hevc"], ["hdr10", "hlg"], 3840, 2160, limit is > 0 and < int.MaxValue / 1000 and var kbps ? kbps * 1000 : null);
    }

    public async Task<TvLiveSession> StartAsync(string channelId, TvLiveSessionStart start, CancellationToken cancellationToken)
    {
        try
        {
            return await api.StartSessionAsync(server, channelId, start, profileId, cancellationToken);
        }
        catch (SiloApiException ex) when (ex.Code == ProblemCodes.InstallationChanged)
        {
            Installations.TryRemove(server, out _);
            string id = await GetInstallationIdAsync(cancellationToken);
            return await api.StartSessionAsync(server, channelId, start with { InstallationId = id }, profileId, cancellationToken);
        }
    }

    public Task<TvLiveSession> ReadAsync(string sessionId, CancellationToken cancellationToken) =>
        api.GetSessionAsync(server, sessionId, waitSeconds: null, profileId, cancellationToken);

    public Task<TvLiveSession> SendHeartbeatAsync(string sessionId, bool isPaused, LiveStalls stalls, CancellationToken cancellationToken) =>
        api.SendHeartbeatAsync(server, sessionId, feature.Capabilities is { LiveStallReports: true }
            ? new TvLiveHeartbeat(isPaused, stalls.Count, (int)Math.Min(int.MaxValue, stalls.Length.TotalMilliseconds))
            : new TvLiveHeartbeat(isPaused), profileId, cancellationToken);

    // For the player's end.
    public Task Stopping { get; private set; } = Task.CompletedTask;

    public void Stop(string sessionId) => Stopping = Task.WhenAll(Stopping, StopAsync(sessionId));

    public void HevcFailed(string channelId) => hevc.Failed(channelId);

    public LiveRefusal? AfterRefusal(string channelId, LiveRefusal refusal, bool tookHevc) => hevc.After(channelId, refusal, tookHevc);

    private async Task StopAsync(string sessionId)
    {
        try
        {
            using var deadline = new CancellationTokenSource(LiveSessionController.RequestDeadline);
            await api.StopSessionAsync(server, sessionId, profileId, deadline.Token);
        }
        catch (Exception ex) when (ex is ProfileChangedException || LiveSessionRules.IsGone(ex) || ApiFailureText.IsRequestFailure(ex, CancellationToken.None))
        {
            // The server ends it by itself once nobody watches.
            logger.LogDebug("A live session was not stopped: {Failure}", ex.GetType().Name);
        }
    }
}
