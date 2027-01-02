namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>What the companion knows of the player, and the one thing it asks of it. Positions are seconds from the start of the title.</summary>
internal interface ICompanionPlayer
{
    /// <summary>The movie or episode that plays.</summary>
    string? ContentId { get; }

    /// <summary>The playhead on screen: where a seek on its way is headed, as the seek bar shows it.</summary>
    double Position { get; }

    bool IsEnded { get; }

    /// <summary>A Watch Party plays the title: another member can move the playhead.</summary>
    bool IsInRoom { get; }

    /// <summary>The Watch Party waits for its members, which pauses the title by itself.</summary>
    bool IsRoomWaiting { get; }

    /// <summary>False for a Watch Party's guest.</summary>
    bool CanSeek { get; }

    /// <summary>
    /// Goes to <paramref name="seconds"/> to hear <paramref name="line"/>, which a marked part that skips itself then does not
    /// pass over. A paused title stays paused, as on the web. False when the player cannot seek.
    /// </summary>
    bool Replay(double seconds, double line);
}
