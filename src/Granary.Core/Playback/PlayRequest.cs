using Granary.Core.Api.Catalog;

namespace Granary.Core.Playback;

/// <summary>
/// What the viewer chose on a title's detail page before Play (the web's version, audio and subtitle pickers): the file
/// and its tracks. Track picks are that file's, so they only travel with it; null members leave the choice to playback.
/// </summary>
/// <param name="FileId">The file to play; when the title no longer has it, playback chooses as without a pick.</param>
/// <param name="IsVersionPicked">
/// The viewer picked <paramref name="FileId"/> itself, rather than only its tracks: the server may then not swap in
/// another version (Silo's web, Android and Apple clients pin a chosen version the same way).
/// </param>
/// <param name="AudioTrack">An ordinal into the file's audio tracks.</param>
/// <param name="SubtitleTrack">
/// The combined ordinal the start request takes (external tracks first); -1 for off. Counted from the catalog's listing of
/// the file's tracks, which the watch detail lists alike: the start only checks it is in range.
/// </param>
public sealed record PrePlayChoice(string FileId, bool IsVersionPicked, int? AudioTrack = null, int? SubtitleTrack = null);

/// <summary>A scheduled channel's program, which plays where the channel is.</summary>
/// <param name="FileId">The file the channel plays.</param>
/// <param name="LivePosition">Where in it the channel is, asked as the start goes out: the clock runs on while a title loads.</param>
public sealed record ChannelProgram(string FileId, Func<double> LivePosition);

/// <summary>What the player plays: the navigation parameter of the player route.</summary>
public sealed record PlayRequest
{
    private PlayRequest()
    {
    }

    /// <summary>The movie or episode to play from the server; null for <see cref="Direct"/>.</summary>
    public string? ContentId { get; private init; }

    /// <summary>Start at 0 instead of the resume point ("Start over").</summary>
    public bool FromBeginning { get; private init; }

    /// <summary>A resume lands on the resume point itself, whatever this PC's Rewind on resume (Android's <c>suppressResumeRewind</c>).</summary>
    public bool SuppressesResumeRewind { get; private init; }

    /// <summary>
    /// Where another device left the title or a download broke off, in its own seconds (<see cref="At"/>): the start goes there instead of the
    /// profile's saved point, unrewound. Null for every other way in.
    /// </summary>
    public double? StartSeconds { get; private init; }

    /// <summary>A local path or URL played without the server (developer shortcut <c>--play</c>).</summary>
    public string? DirectSource { get; private init; }

    /// <summary>The player is a TV set: it watches <see cref="ChannelId"/> and whatever channel the viewer goes to from there.</summary>
    public bool IsChannel { get; private init; }

    /// <summary>The Live TV channel to watch; null with <see cref="IsChannel"/> for the one watched last on this PC.</summary>
    public string? ChannelId { get; private init; }

    /// <summary>The title is what a scheduled channel shows: it starts where the channel is and leaves no trace in the profile's history.</summary>
    public ChannelProgram? Program { get; private init; }

    /// <summary>The Watch Party plays this title: the room decides play, pause and position.</summary>
    public bool IsWatchParty { get; private init; }

    /// <summary>The server's shuffle at the start of this pick. Its next card is available even if a refresh fails.</summary>
    public LibraryShuffle? Shuffle { get; private init; }

    /// <summary>The file a Watch Party plays for everyone, or a later part of one shuffle pick. Null lets the client choose.</summary>
    public string? PinnedFileId { get; private init; }

    /// <summary>The room's playback epoch this request starts; a new one is a new title for the player.</summary>
    public long SelectionRevision { get; private init; }

    /// <summary>The file and tracks picked on the detail page; null lets playback choose (every other way in).</summary>
    public PrePlayChoice? Choice { get; private init; }

    /// <summary>
    /// The saved server, by its entry id, a shuffle or a title Silo's phone app started may play from (<see cref="OnlyFor"/>).
    /// Both belong to the sign-in that asked for them. Null for every other way in.
    /// </summary>
    public string? OnlyForServer { get; private init; }

    /// <summary>The profile the title may play for, with <see cref="OnlyForServer"/>; null for every other way in.</summary>
    public string? OnlyForProfile { get; private init; }

    /// <summary>Plays <paramref name="contentId"/> from where the profile left off, or from the start.</summary>
    public static PlayRequest Resume(string contentId, PrePlayChoice? choice = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentId);
        return new PlayRequest { ContentId = contentId, Choice = choice };
    }

    /// <summary>
    /// The episode before or after the playing one, from where the profile left it but never rewound: Android rewinds no
    /// change of episode (<c>suppressResumeRewind</c>).
    /// </summary>
    public static PlayRequest ResumeWithoutRewind(string contentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentId);
        return new PlayRequest { ContentId = contentId, SuppressesResumeRewind = true };
    }

    public static PlayRequest FromStart(string contentId, PrePlayChoice? choice = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentId);
        return new PlayRequest { ContentId = contentId, FromBeginning = true, Choice = choice };
    }

    /// <summary>Every shuffle pick plays from the beginning, for the profile that started it.</summary>
    public static PlayRequest Shuffled(LibraryShuffle shuffle, string serverEntryId, string profileId)
    {
        ArgumentNullException.ThrowIfNull(shuffle);
        if (!shuffle.IsPlayable)
        {
            throw new ArgumentException("The shuffle needs an id and a playable current pick.", nameof(shuffle));
        }
        return FromStart(shuffle.Current!.ContentId).OnlyFor(serverEntryId, profileId) with { Shuffle = shuffle };
    }

    internal PlayRequest NextShufflePart(string fileId) => this with { PinnedFileId = fileId };

    /// <summary>
    /// Plays <paramref name="contentId"/> from <paramref name="startSeconds"/> of its own time, for a phone handoff
    /// or a download retry: whatever the profile's saved point and this PC's Rewind on resume. A position past the title's
    /// end starts as a resume would.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startSeconds"/> is not a finite number of at least 0.</exception>
    public static PlayRequest At(string contentId, double startSeconds, PrePlayChoice? choice = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentId);
        if (!double.IsFinite(startSeconds) || startSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(startSeconds), "A start position is a finite number of seconds of at least 0.");
        }
        return new PlayRequest { ContentId = contentId, StartSeconds = startSeconds, Choice = choice };
    }

    /// <summary>
    /// The Watch Party's title: from the start, file <paramref name="fileId"/> for everyone (no other version), while the
    /// room's commands play, pause and seek it.
    /// </summary>
    public static PlayRequest WatchParty(string contentId, string? fileId, long selectionRevision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentId);
        return new PlayRequest
        {
            ContentId = contentId,
            FromBeginning = true,
            IsWatchParty = true,
            PinnedFileId = string.IsNullOrWhiteSpace(fileId) ? null : fileId,
            SelectionRevision = selectionRevision,
        };
    }

    /// <summary>
    /// This request, played only while <paramref name="serverEntryId"/> is the active server and <paramref name="profileId"/>
    /// its profile: a phone's launch was checked against that sign-in, and a profile switched since must not play it.
    /// </summary>
    public PlayRequest OnlyFor(string serverEntryId, string profileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverEntryId);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        return this with { OnlyForServer = serverEntryId, OnlyForProfile = profileId };
    }

    /// <summary>
    /// This request, bound as <paramref name="before"/> is (<see cref="OnlyFor"/>): the episode before or after a title a
    /// phone started plays only for that sign-in too. Unbound when <paramref name="before"/> is.
    /// </summary>
    public PlayRequest BoundAs(PlayRequest? before) =>
        before is { OnlyForServer: { } server, OnlyForProfile: { } profile } ? OnlyFor(server, profile) : this;

    /// <summary>Watches a Live TV channel; null for the one watched last on this PC, or else the first.</summary>
    public static PlayRequest Channel(string? channelId) =>
        new() { IsChannel = true, ChannelId = string.IsNullOrWhiteSpace(channelId) ? null : channelId };

    /// <summary>Title <paramref name="contentId"/> as a scheduled channel shows it.</summary>
    internal static PlayRequest OnChannel(string contentId, ChannelProgram program)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentId);
        ArgumentNullException.ThrowIfNull(program);
        return new PlayRequest { ContentId = contentId, Program = program };
    }

    public static PlayRequest Direct(string pathOrUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathOrUrl);
        return new PlayRequest { DirectSource = pathOrUrl };
    }
}
