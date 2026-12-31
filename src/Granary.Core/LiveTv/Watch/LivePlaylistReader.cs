using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// Reads the playlist of a live channel that plays, through the player's own route (<see cref="Playback.IMediaRoute"/>): mpv does
/// not say how long the segments are, nor what lies further back than it has loaded.
/// </summary>
public sealed class LivePlaylistReader(IHttpClientFactory clients, ILogger<LivePlaylistReader> logger)
{
    /// <summary>The client of the loopback route; its addresses are not logged.</summary>
    public const string HttpClientName = "live-playlist";

    /// <summary>The media playlist behind <paramref name="master"/>; null when it cannot be read now.</summary>
    public async Task<LivePlaylist?> ReadAsync(Uri master, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        try
        {
            using var client = clients.CreateClient(HttpClientName);
            string text = await client.GetStringAsync(master, cancellationToken).ConfigureAwait(false);
            if (LivePlaylist.Variant(text) is { } variant)
            {
                text = await client.GetStringAsync(new Uri(master, variant), cancellationToken).ConfigureAwait(false);
            }
            return LivePlaylist.Parse(text);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or UriFormatException or InvalidOperationException)
        {
            // Only the kind: the address must not reach the log.
            logger.LogDebug("The live playlist could not be read: {Failure}", ex.GetType().Name);
            return null;
        }
    }
}
