namespace Granary.Core.Playback;

/// <summary>
/// A button on the right of the player's bar, which Settings → Playback → Player buttons can hide and move. The transport
/// in the middle, the seek bar, Exit and Minimize, and the minimized player's bar stay as they are.
/// </summary>
public enum PlayerButton
{
    /// <summary>Mute and the volume slider.</summary>
    Volume,
    SleepTimer,
    Audio,
    Subtitles,
    Chapters,

    /// <summary>Silo's Watch Companion.</summary>
    Companion,

    /// <summary>The gear: speed, audio delay, version and quality.</summary>
    Settings,
    EditMarkers,
    PlaybackInfo,
    MiniView,
    Fill,
    FullScreen,
}

/// <summary>
/// A key of the player, a keyboard's or a remote's, that belongs to a button of the bar: with the button hidden it does
/// nothing (<see cref="PlayerBar.AllowsKey"/>). F11 is the window's full screen, not the player's, and always works.
/// </summary>
public enum PlayerKey
{
    /// <summary>M.</summary>
    Mute,

    /// <summary>Up and Down when they set the volume.</summary>
    Volume,

    /// <summary>C.</summary>
    Subtitles,

    /// <summary>Ctrl+Left and Ctrl+Right.</summary>
    Chapters,

    /// <summary>P.</summary>
    MiniView,

    /// <summary>F. Not a double click on the picture, nor F11, the window's: both switch full screen with the button hidden too.</summary>
    FullScreen,
}

/// <summary>A player button as Settings lists it: its name in <c>player-buttons.json</c>, its label, and what to know about it.</summary>
public sealed record PlayerButtonInfo(PlayerButton Button, string Id, string Label, string? Note);

/// <summary>
/// The right of the player's bar as a profile has it: every button in its order, and the ones it hides. Granary's own:
/// Silo's clients have no such editor. A button that needs something, such as chapters, still shows only with it.
/// </summary>
public sealed class PlayerBar : IEquatable<PlayerBar>
{
    /// <summary>Every button, in the bar's own order: the web's, those of its More menu as that menu has them.</summary>
    public static IReadOnlyList<PlayerButtonInfo> Buttons { get; } =
    [
        new(PlayerButton.Volume, "volume", "Volume", "Mute and the volume slider."),
        new(PlayerButton.SleepTimer, "sleep_timer", "Sleep timer", "Hiding it ends a timer that's running."),
        new(PlayerButton.Audio, "audio", "Audio tracks", "Shows when a title has audio tracks."),
        new(PlayerButton.Subtitles, "subtitles", "Subtitles", "Shows for titles from your Silo server."),
        new(PlayerButton.Chapters, "chapters", "Chapters", "Shows when a title has chapters."),
        new(PlayerButton.Companion, "watch_companion", "Watch Companion", "Shows when your Silo server offers it."),
        new(PlayerButton.Settings, "settings", "Playback settings", "Speed, audio delay, version and quality."),
        new(PlayerButton.Fill, "fill", "Fill screen", null),
        new(PlayerButton.PlaybackInfo, "playback_info", "Playback info", null),
        new(PlayerButton.EditMarkers, "edit_markers", "Edit markers", "Shows when your account may edit markers."),
        new(PlayerButton.MiniView, "mini_view", "Mini view", null),
        new(PlayerButton.FullScreen, "full_screen", "Full screen", "F11 still switches full screen."),
    ];

    private static readonly PlayerButton[] DefaultOrder = [.. Buttons.Select(info => info.Button)];

    // The hidden buttons in the bar's own order, so two bars that hide the same are equal and save the same.
    private readonly PlayerButton[] _hidden;

    /// <summary>
    /// A bar with <paramref name="order"/>, the buttons the profile placed, and <paramref name="hidden"/>. A button it has
    /// not placed, one an update added, takes its own place: after the one before it in the bar's own order.
    /// </summary>
    public PlayerBar(IEnumerable<PlayerButton> order, IEnumerable<PlayerButton> hidden)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(hidden);
        Order = Arrange(order);
        var hides = hidden.ToHashSet();
        _hidden = [.. DefaultOrder.Where(hides.Contains)];
    }

    /// <summary>Every button shown, in the bar's own order.</summary>
    public static PlayerBar Default { get; } = new([], []);

    /// <summary>Every button, in the profile's order.</summary>
    public IReadOnlyList<PlayerButton> Order { get; }

    /// <summary>The buttons hidden, in the bar's own order.</summary>
    public IReadOnlyList<PlayerButton> Hidden => _hidden;

    /// <summary>Every button shows, in the bar's own order.</summary>
    public bool IsDefault => _hidden.Length == 0 && HasDefaultOrder;

    /// <summary>The buttons are in the bar's own order, shown or not.</summary>
    public bool HasDefaultOrder => Order.SequenceEqual(DefaultOrder);

    public bool Volume => Shows(PlayerButton.Volume);

    public bool SleepTimer => Shows(PlayerButton.SleepTimer);

    public bool Audio => Shows(PlayerButton.Audio);

    public bool Subtitles => Shows(PlayerButton.Subtitles);

    public bool Chapters => Shows(PlayerButton.Chapters);

    public bool Companion => Shows(PlayerButton.Companion);

    public bool Settings => Shows(PlayerButton.Settings);

    public bool EditMarkers => Shows(PlayerButton.EditMarkers);

    public bool PlaybackInfo => Shows(PlayerButton.PlaybackInfo);

    public bool MiniView => Shows(PlayerButton.MiniView);

    public bool Fill => Shows(PlayerButton.Fill);

    public bool FullScreen => Shows(PlayerButton.FullScreen);

    public static PlayerButtonInfo InfoOf(PlayerButton button) => Buttons[Array.IndexOf(DefaultOrder, button)];

    /// <summary>The button whose key <paramref name="key"/> is.</summary>
    public static PlayerButton ButtonOf(PlayerKey key) => key switch
    {
        PlayerKey.Mute or PlayerKey.Volume => PlayerButton.Volume,
        PlayerKey.Subtitles => PlayerButton.Subtitles,
        PlayerKey.Chapters => PlayerButton.Chapters,
        PlayerKey.MiniView => PlayerButton.MiniView,
        _ => PlayerButton.FullScreen,
    };

    /// <summary>
    /// The key does what it does: its button shows. A hidden button's keys do nothing, as the viewer chose. The minimized
    /// player's bar has a Mute of its own, which the editor leaves alone, so there M and the volume keys always work.
    /// </summary>
    public bool AllowsKey(PlayerKey key, bool isMinimized) =>
        (isMinimized && key is PlayerKey.Mute or PlayerKey.Volume) || Shows(ButtonOf(key));

    /// <summary>
    /// The menu Down opens from the picture, as Silo's TV app opens its panel on audio, else subtitles, else video: audio
    /// while there is a track to choose, else subtitles while a server title plays, else the playback settings. A hidden
    /// button's menu never opens: the next one that shows does, and with none Down does nothing.
    /// </summary>
    public PlayerButton? MenuOnDown(bool canChooseAudio, bool hasSubtitleMenu) =>
        canChooseAudio && Audio ? PlayerButton.Audio
        : hasSubtitleMenu && Subtitles ? PlayerButton.Subtitles
        : Settings ? PlayerButton.Settings
        : null;

    /// <summary>
    /// Whether <paramref name="button"/> is an entry of the More menu, as on the web: the less frequent ones always, and
    /// in the compact layout also what then has no room beside the transport.
    /// </summary>
    public static bool IsInMore(PlayerButton button, bool isCompact) => button switch
    {
        PlayerButton.Fill or PlayerButton.PlaybackInfo or PlayerButton.EditMarkers or PlayerButton.MiniView => true,
        PlayerButton.Volume or PlayerButton.SleepTimer or PlayerButton.Audio or PlayerButton.Chapters => isCompact,
        _ => false,
    };

    /// <summary>
    /// The buttons that stand in the bar, in the profile's order, with null where More stands: at the first of the entries
    /// More always holds.
    /// </summary>
    public IReadOnlyList<PlayerButton?> Rail(bool isCompact)
    {
        var rail = new List<PlayerButton?>(Order.Count);
        foreach (var button in Order)
        {
            if (!IsInMore(button, isCompact))
            {
                rail.Add(button);
            }
            else if (IsInMore(button, isCompact: false) && !rail.Contains(null))
            {
                rail.Add(null);
            }
        }
        return rail;
    }

    /// <summary>More's entries in the profile's order, those that only the compact layout puts there first, as on the web.</summary>
    public IReadOnlyList<PlayerButton> More(bool isCompact) =>
        [.. Order.Where(button => IsInMore(button, isCompact)).OrderBy(button => IsInMore(button, isCompact: false))];

    /// <summary>
    /// Whether More has any of these entries to show; a title without chapters, or an account that may not edit markers,
    /// leaves theirs out. <paramref name="hasSleepTimer"/> counts what the player offers besides the button showing.
    /// </summary>
    public bool HasMore(bool isCompact, bool canEditMarkers, bool hasSleepTimer, bool hasAudioTracks, bool hasChapters) =>
        Fill || PlaybackInfo || MiniView || (EditMarkers && canEditMarkers)
        || (isCompact && (Volume || (SleepTimer && hasSleepTimer) || (Audio && hasAudioTracks) || (Chapters && hasChapters)));

    /// <summary>
    /// The bar while the player is a TV set, as the web's: a live channel has the sound, its captions and full screen, and
    /// Granary's own sleep timer; a program of the library keeps the title's buttons, without what would change its file or
    /// take the player away from the channel. <paramref name="hasSettings"/> is whether the gear's menu has anything left.
    /// </summary>
    public PlayerBar ForChannel(bool isLive, bool hasSettings)
    {
        List<PlayerButton> off = [PlayerButton.Companion, PlayerButton.EditMarkers, PlayerButton.MiniView];
        if (isLive)
        {
            off.AddRange([PlayerButton.Audio, PlayerButton.Chapters, PlayerButton.PlaybackInfo, PlayerButton.Fill]);
        }
        if (isLive || !hasSettings)
        {
            off.Add(PlayerButton.Settings);
        }
        return new(Order, [.. _hidden, .. off]);
    }

    public bool Shows(PlayerButton button) => Array.IndexOf(_hidden, button) < 0;

    public PlayerBar WithShown(PlayerButton button, bool shown) =>
        new(Order, shown ? _hidden.Where(hidden => hidden != button) : [.. _hidden, button]);

    /// <summary>The bar with <paramref name="button"/> one place earlier (<paramref name="delta"/> -1) or later (+1); the first and last stay.</summary>
    public PlayerBar WithMoved(PlayerButton button, int delta)
    {
        var order = Order.ToList();
        int from = order.IndexOf(button);
        int to = from + Math.Sign(delta);
        if (from < 0 || to < 0 || to >= order.Count || from == to)
        {
            return this;
        }
        (order[from], order[to]) = (order[to], order[from]);
        return new(order, _hidden);
    }

    public bool Equals(PlayerBar? other) =>
        other is not null && Order.SequenceEqual(other.Order) && _hidden.SequenceEqual(other._hidden);

    public override bool Equals(object? obj) => Equals(obj as PlayerBar);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var button in Order)
        {
            hash.Add(button);
        }
        hash.Add(-1);
        foreach (var button in _hidden)
        {
            hash.Add(button);
        }
        return hash.ToHashCode();
    }

    // The profile's buttons first, each once and only those that still exist; then each one it has not placed, after the
    // one before it in the bar's own order, or first when none is.
    private static PlayerButton[] Arrange(IEnumerable<PlayerButton> order)
    {
        var arranged = order.Where(button => Array.IndexOf(DefaultOrder, button) >= 0).Distinct().ToList();
        for (int index = 0; index < DefaultOrder.Length; index++)
        {
            var button = DefaultOrder[index];
            if (arranged.Contains(button))
            {
                continue;
            }
            int at = 0;
            for (int before = index - 1; before >= 0; before--)
            {
                int placed = arranged.IndexOf(DefaultOrder[before]);
                if (placed >= 0)
                {
                    at = placed + 1;
                    break;
                }
            }
            arranged.Insert(at, button);
        }
        return [.. arranged];
    }
}
