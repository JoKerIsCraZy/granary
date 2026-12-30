using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    internal static InsightReport Titles(InsightTitles data, string? sort)
    {
        // Keep the displayed metrics in sync with the data, even while a different sort is loading.
        string? shown = data.Sort ?? sort;
        long Rank(long plays, long watch, long viewers) => shown switch { "watch_time" => watch, "viewers" => viewers, _ => plays };
        string Value(long rank) => shown == "watch_time" ? Time(rank) : Count(shown == "viewers" ? "viewerCount" : "playCount", rank);
        string Secondary(long plays, long watch, long viewers, long episodes = 0) =>
            Join(episodes > 0 ? Count("episodeCount", episodes) : null,
                shown is "watch_time" or "viewers" ? Count("playCount", plays) : null,
                shown != "viewers" ? Count("viewerCount", viewers) : null,
                shown != "watch_time" ? Time(watch) : null);

        InsightSection List(string part, InsightTitle[]? titles, int series) =>
            new(Text($"titles.{part}.title"), [.. (titles ?? []).Select(t =>
            {
                long rank = Rank(t.Plays, t.WatchSeconds, t.Viewers);
                return new InsightRow(CatalogName(t.Title, t.Year),
                    [Value(rank), Secondary(t.Plays, t.WatchSeconds, t.Viewers, t.Episodes)], rank, new(TitleId: t.ContentId));
            })], Empty: Text($"titles.{part}.empty")) { Series = series };

        return new([],
        [
            List("movies", data.Movies, 0), List("shows", data.Shows, 1),
            new(Text("titles.libraries.title"), [.. (data.Libraries ?? []).Select(l =>
            {
                long rank = Rank(l.Plays, l.WatchSeconds, l.Viewers);
                return new InsightRow(l.Name, [Value(rank), Secondary(l.Plays, l.WatchSeconds, l.Viewers)],
                    rank, new(LibraryId: l.LibraryId));
            })], Empty: Text("titles.libraries.empty")) { Series = 2 },
            new(Text("titles.leastFinished.title"), [.. (data.LeastFinished ?? []).Select(t =>
            {
                long unfinished = t.Plays > 0 ? (long)Math.Floor((1 - (double)t.CompletedPlays / t.Plays) * 100 + 0.5) : 0;
                return new InsightRow(CatalogName(t.Title, t.Year),
                    [Text("titles.leastFinished.unfinishedShare", ("value", Number(unfinished))),
                        Text("activity.kpi.completionDetail", ("completed", Number(t.CompletedPlays)), ("total", Number(t.Plays)))],
                    unfinished, new(TitleId: t.ContentId));
            })], Text("titles.leastFinished.subtitle"), Empty: Text("titles.leastFinished.empty")) { Series = 3 },
        ]);
    }

    private static string CatalogName(string? name, int? year)
    {
        string title = string.IsNullOrWhiteSpace(name) ? Text("titles.unknownTitle") : name.Trim();
        return year is null or 0 ? title : Text("titles.titleWithYear", ("title", title),
            ("year", year.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    internal static InsightReport Library(InsightLibrary data, TimeZoneInfo zone)
    {
        var s = data.Summary;
        string Date(DateTimeOffset? value) => value is { } date
            ? DateText.MediumDate(TimeZoneInfo.ConvertTime(date, zone).DateTime) : AdminText.None;
        static string Bucket(string key) => key switch
        {
            "day" or "week" or "month" or "later" => Text("library.firstPlay." + key),
            "not_yet" => Text("library.firstPlay.notYet"),
            _ => Text("library.unknown"),
        };
        static InsightSection Plays(string part, InsightTally[]? rows, int series, string? hint = null) =>
            new(Text($"library.{part}.title"), [.. (rows ?? []).Select(r =>
                new InsightRow(r.Key == "unknown" ? Text("library.unknown") : r.Key,
                    [Count("playCount", r.Plays), Count("library.titleCount", r.Titles)], r.Plays))],
                hint, Empty: Text("activity.volume.empty")) { Series = series };

        var decades = (data.Decades ?? []).Select(d => new InsightPoint(
            d.Key == "unknown" ? Text("library.unknown") : Text("library.decades.label", ("year", d.Key)), [d.Plays]));
        return new(
        [
            new(Text("library.kpi.played"), Percent(s.PlayedShare), Text("library.kpi.playedDetail", ("played", Number(s.PlayedTitles)),
                ("titles", Number(s.Titles)), ("titles_count", s.Titles)), "Success"),
            new(Text("library.kpi.neverStarted"), Number(s.NeverStarted), data.OldestHistoryAt is null ? null
                : Text("library.kpi.neverStartedSince", ("date", Date(data.OldestHistoryAt)))),
            new(Text("library.kpi.added"), Number(s.AddedTitles), Text("library.kpi.addedDetail", ("played", Number(s.AddedPlayed))), "Info"),
            new(Text("library.kpi.firstPlay"), s.MedianDaysToFirstPlay is { } days ? Text("library.kpi.firstPlayDays",
                ("days", NumberText.Grouped(days))) : AdminText.None, Text("library.kpi.firstPlayDetail")),
        ],
        [
            new(Text("library.coverage.title"), [.. (data.Libraries ?? []).Select(l =>
            {
                double percent = Math.Floor(l.PlayedShare * 1000 + 0.5) / 10;
                return new InsightRow(l.Name, [Text("library.coverage.playedShare", ("value", NumberText.Grouped(percent, 0, 1))),
                    Text("library.coverage.detail", ("played", Number(l.PlayedTitles)), ("titles", Number(l.Titles)),
                        ("titles_count", l.Titles), ("never", Number(l.NeverStarted)))], percent, new(LibraryId: l.LibraryId));
            })], Text("library.coverage.subtitle"), Wide: true, Empty: Text("library.coverage.empty"))
                { Series = 2, FixedMaximum = 100, WidgetId = "insights-library-coverage" },
            Plays("genres", data.Genres, 0, Text("library.genres.subtitle")),
            Plays("ratings", data.ContentRatings, 1),
            Graph("library.decades.title", null, [new("", [Text("activity.volume.metricPlays")], [.. decades])], false),
            new(Text("library.firstPlay.title"), [.. (data.TimeToFirstPlay ?? []).Select(r =>
                new InsightRow(Bucket(r.Key), [Count("library.titleCount", r.Sessions)], r.Sessions))],
                Text("library.firstPlay.subtitle"), Empty: Text("library.firstPlay.empty")) { Series = 3 },
            new(Text("library.unplayed.title"), [.. (data.RecentlyAddedUnplayed ?? []).Select(t =>
                new InsightRow(CatalogName(t.Title, t.Year), [Text("library.unplayed.added", ("library", t.LibraryName),
                    ("date", Date(t.AddedAt)))], Link: new() { ItemId = t.ContentId }))],
                Text("library.unplayed.subtitle"), Wide: true, Empty: Text("library.unplayed.empty")),
        ]);
    }

    internal static InsightReport People(InsightPeople data, TimeZoneInfo zone, InsightFilters filters, DateTimeOffset now)
    {
        string LastSeen(DateTimeOffset? at) => at is { } time ? AdminText.Ago(time, now) : AdminText.None;
        static string[] Badges(bool live, int profiles = 0)
        {
            var badges = new List<string>();
            if (live)
            {
                badges.Add(Text("people.liveBadge"));
            }
            if (profiles > 1)
            {
                badges.Add(Text("people.profilesCount", ("count", profiles)));
            }
            return [.. badges];
        }
        InsightRow Account(InsightAccount account)
        {
            var scope = new InsightHistoryFilter(data.From, data.To, filters.LibraryId, account.UserId);
            var profiles = account.Profiles ?? [];
            return new(account.Username,
                [Time(account.WatchSeconds), Number(account.Plays), Percent(account.DirectRate), Percent(account.CompletionRate),
                    LastSeen(account.LastSeenAt)], Link: new(UserId: account.UserId),
                Children: [.. profiles.Select(p => new InsightRow(ProfileName(p.ProfileName, p.ProfileId),
                    [Time(p.WatchSeconds), Number(p.Plays), Percent(p.Plays == 0 ? 0 : (double)p.DirectPlays / p.Plays),
                        Percent(p.CompletionRate), LastSeen(p.LastSeenAt)], Link: new(UserId: account.UserId, ProfileId: p.ProfileId))
                    {
                        Badges = Badges(p.IsLive),
                        Tooltips = ["", "", "", "", Stamp(p.LastSeenAt, zone)],
                        History = scope with { ProfileId = p.ProfileId },
                    })])
                {
                    Badges = Badges(account.IsLive, profiles.Length),
                    Detail = account.TopClient,
                    Tooltips = ["", "", "", "", Stamp(account.LastSeenAt, zone)],
                    History = scope,
                };
        }
        return new(
        [
            new(Text("people.kpi.activeAccounts"), Number(data.ActiveAccounts)),
            new(Text("people.kpi.activeProfiles"), Number(data.ActiveProfiles)),
            new(Text("people.kpi.totalWatchTime"), Time(data.TotalWatchSeconds)),
        ],
        [
            new("", [.. (data.Accounts ?? []).Select(Account)], Headers: [Text("people.column.account"), Text("people.column.watchTime"),
                Text("people.column.plays"), Text("people.column.directRate"), Text("people.column.completionRate"),
                Text("people.column.lastSeen"), Text("people.column.actions")], Wide: true, Empty: Text("people.empty")) { People = true },
        ], Partial(data.Coverage));
    }

    private static string ProfileName(string? name, string? id)
    {
        id ??= "";
        return string.IsNullOrEmpty(name) ? Text("people.unnamedProfile", ("id", id[..Math.Min(id.Length, 8)])) : name;
    }
}
