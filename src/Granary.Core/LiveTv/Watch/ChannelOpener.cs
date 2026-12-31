using Granary.Core.Abstractions;
using Granary.Core.Api.WatchParty;
using Granary.Core.LiveTv;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.WatchParty;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// Opens a channel in the player. A Watch Party and a channel cannot play at once: in one, the viewer is asked to leave it first
/// (the web's <c>pages/tv/TVWatch.tsx</c> with <c>LeavePartyDialog.tsx</c>).
/// </summary>
public sealed class ChannelOpener(INavigationService navigation, WatchPartySession? party = null, IConfirmation? confirmation = null)
{
    private bool _isAsking;

    /// <summary>Watches <paramref name="channelId"/>. False when the viewer stays with their Watch Party.</summary>
    /// <param name="opening">Called just before the player opens over the page.</param>
    public async Task<bool> OpenAsync(string channelId, Action? opening = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        if (_isAsking)
        {
            return false;
        }
        if (party is { IsInRoom: true, Room: { } room })
        {
            _isAsking = true;
            try
            {
                if (confirmation is null || !await confirmation.AskAsync(AppText.Get("web.player.room.leave"), await DescribeAsync(party, room),
                    AppText.Get("watchParty.soloGuard.confirm")))
                {
                    return false;
                }
                // The room can have ended, or been left, while the question stood.
                await party.LeaveAsync();
            }
            finally
            {
                _isAsking = false;
            }
        }
        opening?.Invoke();
        navigation.NavigateTo(AppRoute.Player, PlayRequest.Channel(channelId));
        return true;
    }

    // What leaving means while the room plays; before that, which room it is.
    private static async Task<string> DescribeAsync(WatchPartySession party, WatchPartyRoom room)
    {
        if (room.IsPlaying)
        {
            return AppText.Get(room.IsHost ? "web.watchTogether.room.hostFooter" : "web.watchTogether.playing.guestNote");
        }
        string? title = (await party.ListRecentAsync()).FirstOrDefault(recent => recent.RoomId == room.RoomId)?.Title;
        return string.Join(TvText.Separator, new[] { AppText.Get("web.watchTogether.hub.codeLabel"), room.Code, title }.Where(part => !string.IsNullOrEmpty(part)));
    }
}
