using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Cards;

/// <summary>How a card is drawn: a 2:3 poster, or a 16:9 still/backdrop (Continue Watching, episodes).</summary>
public enum MediaCardShape
{
    Poster,
    Landscape,
}

/// <summary>
/// Everything a card shows, already worded for display (docs/ui-design.md): the card controls only lay
/// it out. Texts that Silo shows upper-cased (overline, badges) arrive upper-cased.
/// </summary>
/// <param name="Id">The catalog content id the card opens.</param>
/// <param name="Type">The catalog item type (movie, series, season, episode, …).</param>
public sealed record MediaCard(string Id, string Type, string Title)
{
    /// <summary>A place in a paged grid whose title has not arrived yet; the grid draws it as a skeleton card.</summary>
    public static MediaCard Placeholder { get; } = new("", "", "") { IsPlaceholder = true };

    /// <summary>Whether this is <see cref="Placeholder"/>: nothing to open or show.</summary>
    public bool IsPlaceholder { get; private init; }

    public MediaCardShape Shape { get; init; } = MediaCardShape.Poster;

    /// <summary>Poster cards: "2021 SERIES", an episode's "S04E01". Landscape cards: "Season 1 Episode 5 • Episode title".</summary>
    public string? Subtitle { get; init; }

    /// <summary>
    /// <see cref="Subtitle"/> in the caption's style on a poster too, as a wide card has it: a download's lines, which say more
    /// than a poster's overline holds ("42% · 4 min left").
    /// </summary>
    public bool PlainSubtitle { get; init; }

    /// <summary>
    /// A line of its own right under the title: on an episode's poster card the episode's title under the series', "Safe Harbor",
    /// and on another profile's shared collection whose it is, "by Mara", as on the web.
    /// </summary>
    public string? EpisodeTitle { get; init; }

    /// <summary>A third line: "18 min left", "Next Episode" on landscape cards; a watchlist title's status on its poster card.</summary>
    public string? Caption { get; init; }

    /// <summary>The caption warns, in amber: a watchlist title TMDB no longer lists as saved.</summary>
    public bool IsCaptionAttention { get; init; }

    /// <summary>
    /// A pill in the accent after the caption: "NEW SEASON" on a Continue Watching or Next Up card for the first episode of a
    /// season that has just begun, as the web's <c>ContinueWatchingCard</c>. Null on every other card.
    /// </summary>
    public string? CaptionBadge { get; init; }

    /// <summary>What screen readers hear for <see cref="CaptionBadge"/> in the card's name: "new season".</summary>
    public string? CaptionBadgeName { get; init; }

    /// <summary>
    /// "Shared" in a pill under the lines of the profile's own collection that other profiles see too, as on the web. Null on
    /// every other card.
    /// </summary>
    public string? SharedTag { get; init; }

    public Uri? ImageUrl { get; init; }

    /// <summary>
    /// Artwork kept on this PC with a download, by its file's path, in place of <see cref="ImageUrl"/>: read from the file
    /// (never through a URI, which could misread a <c>#</c> in a folder's name), so the card shows without the server.
    /// </summary>
    public string? LocalImagePath { get; init; }

    /// <summary>The ThumbHash of <see cref="ImageUrl"/>'s picture: shown blurred at once, until the picture itself is.</summary>
    public string? ImageThumbhash { get; init; }

    /// <summary>
    /// The picture is the still of an episode the profile has not started, and the profile hides those
    /// (<see cref="Settings.EpisodeSpoilers"/>): it is drawn blurred, as the web's <c>scale-110 blur-xl</c>.
    /// </summary>
    public bool BlursImage { get; init; }

    /// <summary>
    /// What the card's badges can say (resolution, audio, ratings, show status, …); which of them it shows, where and how,
    /// is the profile's choice (<see cref="Overlays.CardOverlaySettings"/>). Null for a card without badges.
    /// </summary>
    public Overlays.OverlayData? Overlay { get; init; }

    /// <summary>A badge of the card's own, outside the profile's set: "NEW", a request's "APPROVED".</summary>
    public string? StatusBadge { get; init; }

    /// <summary>Watched share between 0 and 1, or null without progress.</summary>
    public double? Progress { get; init; }

    /// <summary>The viewer watched it; a series or season all of it.</summary>
    public bool IsWatched { get; init; }

    /// <summary>
    /// Whether the artwork's top right corner shows the watch status (the web's WatchStatusBadge): the watched mark, or
    /// <see cref="EpisodesLeft"/>. Every poster of a matched title and a season's has it; a wide card and an episode's still
    /// have the mark alone.
    /// </summary>
    public bool ShowsWatchedMark { get; init; }

    /// <summary>
    /// The episodes a started, unfinished series or season has left, counted in the watched mark's corner; null for a
    /// watched one, which has the mark, and for one not begun. What shows is <see cref="MediaCardActions.EpisodesLeft"/>,
    /// which leaves it out once the session marked the title from a card.
    /// </summary>
    public int? EpisodesLeft { get; init; }

    /// <summary>
    /// The episodes of a series or season the viewer has not started. They are counted in the same corner, only for a profile
    /// that asked for it (<see cref="Overlays.UnstartedCountSetting"/>).
    /// </summary>
    public int? UnstartedEpisodes { get; init; }

    public bool IsFavorite { get; init; }

    public bool InWatchlist { get; init; }

    /// <summary>The viewer marked it Not interested: recommendations leave it out.</summary>
    public bool IsNotInterested { get; init; }

    /// <summary>What Play starts for this card (the next episode of a series), when the server says.</summary>
    public string? PlayContentId { get; init; }

    /// <summary>
    /// A title from TMDB the viewer may request: what the card's Request sends, as the web's <c>requestInputFromMediaResult</c>.
    /// Null for one that cannot be requested and for library titles.
    /// </summary>
    public Api.Requests.MediaRequestCreate? RequestOffer { get; init; }

    /// <summary>
    /// How the card marks the title its page is about, among its siblings: an episode's own card in its season's More
    /// Episodes, and a movie's own in its box set's row. <see cref="CurrentMark.None"/> on every other card.
    /// </summary>
    public CurrentMark CurrentMark { get; init; }

    /// <summary>The card is its page's own title (<see cref="CurrentMark"/>): its row opens with it in the middle.</summary>
    public bool IsCurrent => CurrentMark != CurrentMark.None;

    /// <summary>
    /// A box set's card (Search's Box sets, <see cref="MediaCardFactory.BoxSet"/>): its films, "3 films", in the corner beside
    /// the BOX SET pill, as the web's <c>BoxSetCard</c>. Null for any other card.
    /// </summary>
    public string? BoxSetFilms { get; init; }

    /// <summary>
    /// The lines under the artwork that are links of their own for the pointer, as on the web's card of this kind
    /// (<see cref="CardLinks"/>). None for a card whose lines are plain text, as the web's season, episode, collection and
    /// calendar cards.
    /// </summary>
    public CardLines Links { get; init; }

    /// <summary>
    /// What the title line opens when the title stands for something other than the card: the series of an episode's card,
    /// as the web's <c>headingHref</c>. Null when the title is the card's own, and for an episode whose series is not known.
    /// </summary>
    public string? HeadingId { get; init; }

    /// <summary>
    /// What screen readers hear after the title in place of the card's lines, when those change as it shows: a download's
    /// size and where it stands, "8.0 GB, Downloading", which keeps the name the same while its bar moves. Null on every other
    /// card, whose name is its lines.
    /// </summary>
    public string? AccessibleLines { get; init; }

    /// <summary>
    /// The card's whole status where its lines show it in parts or cut it short, for the pointer: a download's "Downloading ·
    /// 42% · 12.3 MB/s · 4 min left". Null on every other card.
    /// </summary>
    public string? ToolTip { get; init; }

    /// <summary>The name screen readers announce for the whole card: a box set's as the web's <c>BoxSetCard</c> words it.</summary>
    public string AccessibleName => string.Join(", ",
        (AccessibleLines is { } lines
            ? new[] { Title, lines }
            : new[]
            {
                BoxSetFilms is { } films ? AppText.Get("web.detail.boxSet.cardLabel", ("title", Title), ("films", films)) : Title,
                EpisodeTitle, Subtitle, SharedTag, CaptionBadgeName, CurrentName,
            })
            .Where(text => !string.IsNullOrWhiteSpace(text)));

    private string? CurrentName => CurrentMark switch
    {
        CurrentMark.NowViewing => AppText.Get("web.detail.episodes.nowViewing"),
        CurrentMark.ThisFilm => AppText.Get("web.detail.boxSet.thisFilm"),
        _ => null,
    };
}

/// <summary>How a card marks the title its page is about (<see cref="MediaCard.IsCurrent"/>).</summary>
public enum CurrentMark
{
    /// <summary>Not the page's own title: no mark.</summary>
    None,

    /// <summary>An episode among its season's: an accent ring and "Now Viewing" top left, as the web's <c>EpisodeCarousel</c>.</summary>
    NowViewing,

    /// <summary>
    /// A movie among its box set's films: a light ring and "This film" at the poster's foot, as the web's <c>MovieBoxSetRow</c>.
    /// Its card offers no actions, as the apps' rows leave its menu out: the page's own buttons hold its state.
    /// </summary>
    ThisFilm,
}
