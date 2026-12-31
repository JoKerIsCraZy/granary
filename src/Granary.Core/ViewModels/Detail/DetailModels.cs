using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels.Detail;

/// <summary>A metadata chip under the title: "2026", "R", "1H 49M"; accent chips carry the technical facts ("1080P", "EAC3").</summary>
public sealed record DetailChip(string Text, bool IsAccent = false);

/// <summary>An external rating as the server words it: "IMDb" and "8.7", and its source ("imdb", "tmdb"), when known.</summary>
public sealed record DetailRating(string Name, string Display, string? Source = null)
{
    public string AccessibleName => $"{Name} {Display}";

    /// <summary>
    /// TMDB's score shows TMDB's approved logo for its mark, as the web's RatingEntry draws it (TMDB's terms allow it); every
    /// other source shows its name, as no other source's logo may be used.
    /// </summary>
    public bool ShowsLogo => string.Equals(Source, "tmdb", StringComparison.OrdinalIgnoreCase);

    public bool ShowsMark => !ShowsLogo;
}

/// <summary>An entry of the "Cast &amp; Crew" row: a person's card, or the separator before a group.</summary>
public abstract record DetailCredit;

/// <summary>A cast or crew card: photo (initials without one), name and role or character.</summary>
/// <param name="PersonId">The catalog person the card opens; null for one known only from TMDB.</param>
public sealed record DetailPerson(string Name, string? Role, Uri? PhotoUrl, string? PersonId, bool IsCrew = false) : DetailCredit
{
    public string Initials => ProfileItemViewModel.InitialsOf(Name);

    /// <summary>The card leads to the person's page.</summary>
    public bool CanOpen => !string.IsNullOrWhiteSpace(PersonId);

    /// <summary>"Elena Moreau, Writer": the role tells a screen reader the group, which the separators do not.</summary>
    public string AccessibleName => Role is null ? Name : $"{Name}, {Role}";
}

/// <summary>The line and label before a group of the "Cast &amp; Crew" row after the first.</summary>
/// <param name="Label">The group's name, the web's "Writers" or "Cast".</param>
public sealed record DetailCreditSeparator(string Label) : DetailCredit
{
    /// <summary>The label as shown, in capitals as the web's CSS shows it.</summary>
    public string Text => AppText.Upper(Label);
}

/// <summary>A group of the "Cast &amp; Crew" row: the director or creators, the writers, or the cast.</summary>
/// <param name="Label">The group's name for its separator; null for the row's first group, which has none.</param>
public sealed record DetailCreditGroup(string? Label, IReadOnlyList<DetailPerson> People);

/// <summary>A line of the hero that opens another item: "Part of S01E04–E05 · Title".</summary>
public sealed record DetailLink(string Label, string TargetId);

/// <summary>A row of the Crew list under an episode's or a season's cast: "Directors" and the people, who open their pages.</summary>
public sealed record DetailCrewJob(string Label, IReadOnlyList<DetailCrewName> People);

/// <summary>A name of the Crew list.</summary>
/// <param name="PersonId">The catalog person it opens; null for one known only from TMDB.</param>
/// <param name="Separator">", " before every name after the first, else empty.</param>
public sealed record DetailCrewName(string Name, string? PersonId, string Separator)
{
    public bool CanOpen => !string.IsNullOrWhiteSpace(PersonId);
}

/// <summary>A season to choose on a series' page: "Season 2", "Specials".</summary>
public sealed record SeasonPill(string Id, int SeasonNumber, string Label, bool IsSelected);

/// <summary>A range of a long season to choose: "1–50", the shown one marked and a watched one ticked.</summary>
public sealed record EpisodeRangeChoice(int Range, string Label, bool IsSelected, bool IsWatched)
{
    public string AccessibleName => IsWatched ? $"{Label}, {AppText.Get("web.item.card.watched")}" : Label;
}

/// <summary>An entry of a season's episodes: an episode, or the place of one the library does not have.</summary>
public abstract record DetailEpisodeEntry
{
    /// <summary>Its episode number, the first of a row of several.</summary>
    public abstract int FirstNumber { get; }

    /// <summary>The last number of a row of several, else <see cref="FirstNumber"/>.</summary>
    public abstract int LastNumber { get; }
}

/// <summary>An episode of a season: the shared card plus up to three lines of its overview.</summary>
public sealed record DetailEpisode(MediaCard Card, string? Overview, int EpisodeNumber = 0, int? RangeEnd = null) : DetailEpisodeEntry
{
    public string Id => Card.Id;

    public override int FirstNumber => EpisodeNumber;

    public override int LastNumber => RangeEnd ?? EpisodeNumber;

    public string AccessibleName => Card.IsWatched ? $"{Card.AccessibleName}, {AppText.Get("web.item.card.watched")}" : Card.AccessibleName;
}

/// <summary>
/// The place of an episode the library does not have, among a season's episodes: missing between those it has or aired
/// after its last, or still to air. Nothing to open, play or mark; not a keyboard stop.
/// </summary>
/// <param name="Title">"S01E05 · Title" as the calendar names it, else "Episode 5".</param>
/// <param name="Detail">Its air date where an episode card has its date and runtime: "Oct 23, 2026", "Airs Thu, Nov 19".</param>
/// <param name="AccessibleName">"Episode 5, missing", "Episode 11, airs November 19".</param>
public sealed record DetailEpisodePlaceholder(int EpisodeNumber, bool IsMissing, string Title, string? Detail, string AccessibleName)
    : DetailEpisodeEntry
{
    public override int FirstNumber => EpisodeNumber;

    public override int LastNumber => EpisodeNumber;

    /// <summary>The pill on a missing episode's place, upper-cased as the card badges.</summary>
    public static string MissingBadge => AppText.Upper(AppText.Get("granary.detail.missing"));
}

/// <summary>A part of the Info dialog: "Details", "Cast", "Crew", "File".</summary>
public sealed record DetailInfoSection(string Title, IReadOnlyList<DetailInfoRow> Rows);

/// <summary>A label and its value in the Info dialog: "Runtime" and "1h 58m", or an actor and their role.</summary>
/// <param name="IsSelectable">The value is worth copying from, as the overview is; the others are short facts.</param>
public sealed record DetailInfoRow(string Label, string Value, bool IsSelectable = false);

/// <summary>What the primary button says and which item it would play.</summary>
/// <param name="Resumes">It goes on from where the viewer stopped, so the page also offers to start over.</param>
public sealed record DetailPlayAction(string Label, string? TargetId, bool Resumes = false);
