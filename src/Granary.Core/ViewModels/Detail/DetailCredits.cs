using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Detail;

/// <summary>
/// The "Cast &amp; Crew" row, in groups built from the crew jobs like the web client's (web/src/components/castCrewGroups.ts
/// and CastCarousel.tsx).
/// </summary>
public static class DetailCredits
{
    // The jobs as the server names them, in English.
    private const string Director = "Director";
    private const string Creator = "Creator";
    private const string Author = "Author";
    private const int DirectorCards = 2;
    private const int WriterCards = 3;

    // How many people the hero's crew line names for a job.
    private const int LineLeads = 2;
    private const int LineWriters = 2;
    private const int LineAuthors = 3;

    /// <summary>
    /// The director (two at most) or every creator of a series, then up to three writers who are not already shown, then
    /// the cast in billing order. A season and an episode show their cast only, their crew listed under it
    /// (<see cref="Jobs"/>). Groups without cards are left out, and the first group that is left has no label.
    /// </summary>
    public static IReadOnlyList<DetailCreditGroup> Groups(CatalogItemDetail item, Uri serverBase)
    {
        ArgumentNullException.ThrowIfNull(item);
        var groups = new List<(string Label, IReadOnlyList<DetailPerson> People)>();
        if (item.Type is not (CatalogItemTypes.Season or CatalogItemTypes.Episode))
        {
            var (leadJob, leadCredits) = Lead(item);
            bool creators = leadJob == Creator;
            // The web's CREW_ROLE_CAPTION: the lead group is named by its role, each card captioned with it.
            string leadRole = creators ? AppText.Get("web.detail.castCrew.creator") : AppText.Get("web.detail.castCrew.director");
            var lead = CrewCards(leadCredits, leadRole, creators ? int.MaxValue : DirectorCards, serverBase);
            // A writer-director already has a card. Only the lead cards shown count: a third director still shows as a writer.
            var shown = lead.Select(p => Key(p.PersonId, p.Name)).ToHashSet(StringComparer.Ordinal);
            var writers = item.Crew.Where(c => c is not null && IsWriter(c) && !shown.Contains(Key(c.PersonId, c.Name)));
            groups.Add((leadRole, lead));
            groups.Add((AppText.Get("web.detail.castCrew.writers"),
                CrewCards([.. writers], AppText.Get("web.detail.castCrew.writer"), WriterCards, serverBase)));
        }
        int castLimit = item.Type is CatalogItemTypes.Movie or CatalogItemTypes.Series ? 12 : 20;
        // Not made unique, as the web's: an actor with two characters has a card for each.
        groups.Add((AppText.Get("web.detail.castCrew.cast"), [.. item.Cast
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name))
            .OrderBy(c => c.Order)
            .Take(castLimit)
            .Select(c => new DetailPerson(c.Name.Trim(), Blank(c.Character), ArtworkUrl.Resolve(serverBase, c.PhotoUrl), c.PersonId))]));
        return [.. groups
            .Where(g => g.People.Count > 0)
            .Select((g, i) => new DetailCreditGroup(i == 0 ? null : g.Label, g.People))];
    }

    /// <summary>The Crew list: the directors, writers and producers, each person once in a job, as the web's CrewList.tsx.</summary>
    public static IReadOnlyList<DetailCrewJob> Jobs(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        (string Job, string Label)[] jobs = [(Director, "web.detail.castCrew.directors"), ("Writer", "web.detail.castCrew.writers"),
            ("Producer", "web.detail.castCrew.producers")];
        return [.. jobs
            .Select(job => new DetailCrewJob(AppText.Get(job.Label), [.. item.Crew
                .Where(c => c is not null && c.Job == job.Job && !string.IsNullOrWhiteSpace(c.Name))
                .DistinctBy(c => c.Name.Trim(), StringComparer.Ordinal)
                .Select((c, i) => new DetailCrewName(c.Name.Trim(), Blank(c.PersonId), i == 0 ? "" : AppText.Get("web.detail.separator.list")))]))
            .Where(job => job.People.Count > 0)];
    }

    /// <summary>
    /// The line under the hero's overview, as the web's HeroCrewLine: "Directed by A, B · Written by C · Crime · Drama", a series
    /// "Created by" its creators, or by its directors when it names none, and a book "By" its authors. An episode leaves the
    /// genres to its series; a season has no line.
    /// </summary>
    public static IReadOnlyList<DetailCrewPart> HeroLine(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Type == CatalogItemTypes.Season)
        {
            return [];
        }
        return Line(
            [
                (AppText.Get("web.detail.overview.byAuthors"), Names(item.Crew.Where(c => c?.Job == Author), LineAuthors)),
                (item.Type == CatalogItemTypes.Series ? AppText.Get("web.detail.overview.createdBy") : AppText.Get("web.detail.overview.directedBy"),
                    Names(Lead(item).Members, LineLeads)),
                (AppText.Get("web.detail.overview.writtenBy"), Names(item.Crew.Where(IsWriter), LineWriters)),
            ],
            item.Type == CatalogItemTypes.Episode ? [] : item.Genres);
    }

    /// <summary>The same line for a title from TMDB, whose people have no pages: its director or a series' creators, then its genres.</summary>
    public static IReadOnlyList<DetailCrewPart> HeroLine(string label, IReadOnlyList<string> people, IReadOnlyList<string> genres) =>
        Line([(label, Names(people.Select(name => new CrewCredit(name, "", null, null, null)), LineLeads))], genres);

    /// <summary>The row as laid out: each group's cards, after a separator for every group with a label.</summary>
    public static IReadOnlyList<DetailCredit> Row(IReadOnlyList<DetailCreditGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var row = new List<DetailCredit>();
        foreach (var group in groups)
        {
            if (group.Label is not null)
            {
                row.Add(new DetailCreditSeparator(group.Label));
            }
            row.AddRange(group.People);
        }
        return row;
    }

    /// <summary>"Cast &amp; Crew" when the row has crew cards, "Cast" otherwise.</summary>
    public static string PeopleTitle(IReadOnlyList<DetailPerson> people) => people.Any(p => p.IsCrew)
        ? AppText.Get("web.detail.sections.castAndCrew")
        : AppText.Get("web.detail.sections.cast");

    // Each credit with people, then the genres, a dot between any two.
    private static List<DetailCrewPart> Line(IReadOnlyList<(string Label, IReadOnlyList<DetailCrewName> People)> credits, IReadOnlyList<string> genres)
    {
        var parts = new List<DetailCrewPart>();
        foreach (var (label, people) in credits.Where(c => c.People.Count > 0))
        {
            Separate();
            parts.Add(new DetailCrewPart(DetailCrewPartKind.Label, label));
            foreach (var person in people)
            {
                if (person.Separator.Length > 0)
                {
                    parts.Add(new DetailCrewPart(DetailCrewPartKind.Comma, person.Separator));
                }
                parts.Add(new DetailCrewPart(DetailCrewPartKind.Name, person.Name, person));
            }
        }
        foreach (string genre in genres.Where(g => !string.IsNullOrWhiteSpace(g)))
        {
            Separate();
            parts.Add(new DetailCrewPart(DetailCrewPartKind.Genre, genre.Trim()));
        }
        return parts;

        void Separate()
        {
            if (parts.Count > 0)
            {
                parts.Add(new DetailCrewPart(DetailCrewPartKind.Separator, AppText.Get("web.detail.separator.dot")));
            }
        }
    }

    // Up to max people of a job, each once: a screenplay and a story can be two credits of one writer.
    private static IReadOnlyList<DetailCrewName> Names(IEnumerable<CrewCredit> members, int max) =>
        [.. members
            .Where(c => !string.IsNullOrWhiteSpace(c?.Name))
            .DistinctBy(c => Key(c.PersonId, c.Name), StringComparer.Ordinal)
            .Take(max)
            .Select((c, i) => new DetailCrewName(c.Name.Trim(), Blank(c.PersonId), i == 0 ? "" : AppText.Get("web.detail.separator.list")))];

    // Each person once, up to max cards, captioned with the group's role.
    private static List<DetailPerson> CrewCards(IReadOnlyList<CrewCredit> members, string role, int max, Uri serverBase)
    {
        var cards = new List<DetailPerson>();
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in members.Where(m => !string.IsNullOrWhiteSpace(m.Name)))
        {
            if (cards.Count == max)
            {
                break;
            }
            if (added.Add(Key(member.PersonId, member.Name)))
            {
                cards.Add(new DetailPerson(member.Name.Trim(), role, ArtworkUrl.Resolve(serverBase, member.PhotoUrl), member.PersonId, IsCrew: true));
            }
        }
        return cards;
    }

    // A series leads with its creators and falls back to its directors, also where its creators have no names.
    private static (string? Job, IReadOnlyList<CrewCredit> Members) Lead(CatalogItemDetail item)
    {
        string[] jobs = item.Type == CatalogItemTypes.Series ? [Creator, Director] : [Director];
        var named = item.Crew.Where(c => !string.IsNullOrWhiteSpace(c?.Name)).ToList();
        string? job = jobs.FirstOrDefault(j => named.Exists(c => c.Job == j));
        return (job, job is null ? [] : [.. named.Where(c => c.Job == job)]);
    }

    private static bool IsWriter(CrewCredit? credit) => credit?.Job is "Writer" or "Screenplay";

    // Names and ids may be missing however the schema reads: nothing here may throw on them.
    private static string Key(string? personId, string? name) => personId is { Length: > 0 } id ? id : name?.Trim() ?? "";

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
