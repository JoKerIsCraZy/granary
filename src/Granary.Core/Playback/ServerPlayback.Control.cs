using System.Text.Json;
using Granary.Core.Api.Playback;
using Granary.Core.Texts;

namespace Granary.Core.Playback;

/// <summary>
/// A notice the player shows over the picture for a while: a message from the server or its administrator, from a Watch
/// Party, or who started the title from a phone.
/// </summary>
/// <param name="IsWarning">Amber, for a server going away; blue otherwise, as the web's PlaybackNoticeOverlay.</param>
public sealed record PlaybackNotice(string Title, string Message, bool IsWarning = false)
{
    /// <summary>How long it shows; null for the player's usual eight seconds.</summary>
    public TimeSpan? ShowsFor { get; init; }
}

// The session's control lane (PlaybackControlLane): what the server or an administrator asks of the player, carried out
// as Silo's web player does (VideoPlayer.tsx executeRealtimeCommand).
public sealed partial class ServerPlayback
{
    /// <summary>Shown when an administrator ends the session, by terminate or with 410; Silo's apps and web say the same.</summary>
    public static string AdminEndedText => AppText.Get("web.player.session.endedByAdmin");

    /// <summary>
    /// Shown when the server ended the session because it stayed paused too long (410 <c>playback_session_paused_timeout</c>),
    /// in the web player's words (<c>VideoPlayer.tsx</c>).
    /// </summary>
    public static string PausedTimeoutText => AppText.Get("web.player.session.endedPausedTimeout");

    /// <summary>Shown when an administrator stops the session.</summary>
    public static string AdminStoppedText => AppText.Get("granary.player.error.adminStopped");

    private static string ServerEndedText => AppText.Get("granary.player.error.serverEnded");

    public event EventHandler<PlaybackNotice>? NoticeRaised;

    // The lane follows the session that plays; a session that replaces it takes the lane over.
    private void KeepControlLane()
    {
        if (_controlLane is null || _context is not { } context || _progress is not { } progress)
        {
            return;
        }
        string sessionId = progress.SessionId;
        _controlLane.Follow(context.Server.BaseUri, sessionId, context.InstallationId, command => OnControlCommandAsync(sessionId, command),
            controlEvent => OnControlEvent(sessionId, controlEvent), () => OnPausedTimeout(sessionId), () => OnControlLaneOpened(sessionId));
    }

    // The lane's ticket learned that the server ended the session for staying paused too long: leave, if it still plays.
    private void OnPausedTimeout(string sessionId) => _dispatcher.Post(() =>
    {
        if (!_stopping && _progress?.SessionId == sessionId && Status.Phase != ServerPlaybackPhase.Failed)
        {
            EndedByServer(pausedTooLong: true);
        }
    });

    private void StopControlLane()
    {
        if (_controlLane is { } lane)
        {
            _ = lane.StopAsync();
        }
    }

    // From the lane's thread to the UI thread: only the session that plays; each event names the file it is about.
    private void OnControlEvent(string sessionId, PlaybackControlEvent controlEvent)
    {
        Action<JsonElement>? take = controlEvent.Name switch
        {
            PlaybackControlEvents.SubtitleSyncUpdated => OnSubtitleSyncUpdated,
            PlaybackControlEvents.SubtitleTimingChanged => OnSubtitleTimingChanged,
            PlaybackControlEvents.ChapterThumbnailReady => OnChapterPicture,
            PlaybackControlEvents.MarkerThumbnailReady => OnMarkerPicture,
            _ => null,
        };
        if (take is null || controlEvent.Payload.ValueKind != JsonValueKind.Object)
        {
            return;
        }
        _dispatcher.Post(() =>
        {
            if (!_stopping && _progress?.SessionId == sessionId)
            {
                take(controlEvent.Payload);
            }
        });
    }

    // From the lane's thread to the UI thread, where the player's state lives.
    private Task<PlaybackControlReply> OnControlCommandAsync(string sessionId, PlaybackControlCommand command)
    {
        var reply = new TaskCompletionSource<PlaybackControlReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher.Post(() =>
        {
            try
            {
                reply.TrySetResult(_stopping || _progress?.SessionId != sessionId
                    ? PlaybackControlReply.Rejected("session_replaced")
                    : CarryOut(command));
            }
            catch (Exception ex)
            {
                reply.TrySetException(ex);
            }
        });
        return reply.Task;
    }

    private PlaybackControlReply CarryOut(PlaybackControlCommand command)
    {
        // The server takes a completed pause or seek as done: one that moved nothing is refused, not claimed.
        if (command.Name is PlaybackControlCommands.Pause or PlaybackControlCommands.Unpause or PlaybackControlCommands.PlayPause
                or PlaybackControlCommands.Seek
            && Status.Phase != ServerPlaybackPhase.Playing)
        {
            return PlaybackControlReply.Rejected("not_playing");
        }
        switch (command.Name)
        {
            case PlaybackControlCommands.Pause:
                _engine.SetPaused(true);
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.Unpause:
                _engine.SetPaused(false);
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.PlayPause:
                _engine.SetPaused(!_paused);
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.Seek:
                if (command.Number("position", "position_seconds", "seconds") is not { } position)
                {
                    return PlaybackControlReply.Rejected("missing_seek_position");
                }
                Seek(Math.Max(0, position));
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.SetVolume:
                if (command.Number("volume", "level") is not { } volume)
                {
                    return PlaybackControlReply.Rejected("missing_volume");
                }
                _engine.SetVolume(Math.Clamp(volume, 0, 1) * 100);
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.DisplayMessage:
                // The server's own words when it sends some, as it wrote them.
                Notify(new PlaybackNotice(command.Text("title") ?? AppText.Get("web.player.serverMessage.title"),
                    command.Text("message") ?? AppText.Get("web.player.serverMessage.fallback")));
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.ServerRestarting:
                Notify(new PlaybackNotice(command.Text("title") ?? AppText.Get("web.player.serverMessage.restartingTitle"),
                    command.Text("message") ?? AppText.Get("web.player.serverMessage.restarting"), IsWarning: true));
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.ServerShuttingDown:
                Notify(new PlaybackNotice(command.Text("title") ?? AppText.Get("web.player.serverMessage.shuttingDownTitle"),
                    command.Text("message") ?? AppText.Get("web.player.serverMessage.shuttingDown"), IsWarning: true));
                return PlaybackControlReply.Done;
            case PlaybackControlCommands.Stop:
            case PlaybackControlCommands.Terminate:
                // The answer goes out first: leaving ends the lane, which would cut it off.
                string message = EndedText(command);
                return PlaybackControlReply.Done with { Then = () => _dispatcher.Post(() => Fail(message, canRetry: false)) };
            default:
                return PlaybackControlReply.Rejected("unsupported");
        }
    }

    // The administrator's own words when they sent some, as Silo's apps show them.
    private static string EndedText(PlaybackControlCommand command)
    {
        if (command.Text("message") is { } message && !string.IsNullOrWhiteSpace(message))
        {
            return message;
        }
        bool terminate = command.Name == PlaybackControlCommands.Terminate;
        return !command.IsFromAdministrator ? ServerEndedText : terminate ? AdminEndedText : AdminStoppedText;
    }

    private void Notify(PlaybackNotice notice) => NoticeRaised?.Invoke(this, notice);
}
