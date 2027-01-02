using Granary.Core.Api.WatchParty;
using Granary.Core.Playback;
using Granary.Core.ViewModels.Player.Companion;

namespace Granary.Core.ViewModels;

// Silo's Watch Companion beside the picture (WatchCompanionViewModel): what it sees of the player, and its replays.
public sealed partial class PlayerViewModel
{
    private WatchCompanionViewModel? _companion;

    /// <summary>The page's companion follows every title of the server from here on, until the player leaves it.</summary>
    public void AttachCompanion(WatchCompanionViewModel companion)
    {
        ArgumentNullException.ThrowIfNull(companion);
        _companion?.Stop();
        _companion = companion;
        FollowInCompanion();
    }

    // A channel's programs and a download have none: they play without an attempt of the server. With its button hidden in
    // Settings it is off: it opens nowhere, and asks the server's AI for nothing.
    private void FollowInCompanion()
    {
        if (_playback is { } playback && !IsChannel && Bar.Companion)
        {
            _companion?.Follow(playback, new CompanionPlayer(this));
        }
        else
        {
            _companion?.Stop();
        }
    }

    // A guest's seek goes nowhere.
    private void TellCompanion(double seconds)
    {
        if (CanSeekInRoom)
        {
            _companion?.Sought(seconds);
        }
    }

    // As the viewer's own seek, except that it says nothing of what they have seen.
    private bool ReplayLine(double seconds, double line)
    {
        if (HasLeft || !CanSeek || !CanSeekInRoom)
        {
            return false;
        }
        CancelStep();
        BeginViewerSeek();
        _markerPrompts.Hear(line);
        Seek(seconds);
        return true;
    }

    private sealed class CompanionPlayer(PlayerViewModel player) : ICompanionPlayer
    {
        public string? ContentId => player.ContentId;

        public double Position => player.StepPreviewSeconds ?? player.SkipOrigin;

        public bool IsEnded => player.Phase == PlayerPhase.Ended || player._engineState.IsAtEnd;

        public bool IsInRoom => player.IsWatchParty;

        public bool IsRoomWaiting => player.IsWatchParty && player._watchParty?.Room?.PlaybackState == WatchPartyPlaybackStates.Waiting;

        public bool CanSeek => player.CanSeekInRoom;

        public bool Replay(double seconds, double line) => player.ReplayLine(seconds, line);
    }
}
