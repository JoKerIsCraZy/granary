using System.Globalization;
using System.Text.Json;
using Granary.Core.Api.LiveTv;

namespace Granary.Tests.LiveTv;

/// <summary>
/// The server's answers about Live TV: the shapes of its own contract fixtures (silo-server
/// <c>contracts/api/v2/fixtures/tv_*.json</c>), and builders for lists of channels.
/// </summary>
internal static class TvPayloads
{
    public const string Revision = "3f6c1d0a9b8e4c57a1d2e3f405162738";

    /// <summary>tv_capabilities_available.json.</summary>
    public const string Available = """
        {"revision": "db4fafe467fa6ee6cc585e6e508892fe65dd141c1f6c42cdfa0287ceff4e7db4", "state": "available", "allowed": true,
         "supported_modes": ["scheduled"], "timeshift_window_seconds": 1800, "home_rows": false, "live_stall_reports": false,
         "live_quick_start": false, "live_hevc": false}
        """;

    /// <summary>tv_capabilities_disabled.json.</summary>
    public const string Off = """
        {"revision": "0", "state": "disabled", "allowed": false, "supported_modes": [], "timeshift_window_seconds": 0, "home_rows": false}
        """;

    /// <summary>tv_groups_list.json.</summary>
    public const string Groups = """
        {"items": [{"name": "News", "channel_count": 2}, {"name": "Sports", "channel_count": 1}], "page": {"has_more": false},
         "lineup_revision": "3f6c1d0a9b8e4c57a1d2e3f405162738"}
        """;

    public const string NoGroups = """{"items": [], "page": {"has_more": false}, "lineup_revision": "3f6c1d0a9b8e4c57a1d2e3f405162738"}""";

    /// <summary>The first and third channel of tv_on_now.json: a movie of the library, and nothing at all.</summary>
    public const string OnNow = """
        {
          "items": [
            {
              "channel": {
                "id": "ch-000", "number": "1", "name": "Movies", "mode": "scheduled", "tags": [], "color": "indigo",
                "logo_url": "/api/v2/artwork/tv-channel-images/ch-000/logo/w300.9b8e4c57a1d2e3f4.webp?exp=1767380645&sig=c2lnbmVk",
                "favorite": true, "listed": true
              },
              "now": {
                "program": {
                  "id": "prog-1", "channel_id": "ch-000", "start_at": "2026-01-02T17:30:00.000Z", "end_at": "2026-01-02T19:22:00.000Z",
                  "title": "The Glass Horizon", "kind": "movie", "categories": ["Science Fiction"], "rating": "PG-13",
                  "is_live": false, "is_new": false, "media_item_id": "movie:the-glass-horizon"
                },
                "summary": {
                  "media_item_id": "movie:the-glass-horizon", "type": "movie", "title": "The Glass Horizon", "year": 2024, "runtime": 112,
                  "content_rating": "PG-13", "genres": ["Science Fiction", "Thriller"],
                  "overview": "When an orbital weather array begins recording echoes from the future, a climatologist races to prevent a coastal catastrophe.",
                  "backdrop_url": "/api/v2/artwork/metadata/items/movie:the-glass-horizon/backdrop/w780.3f6c1d0a9b8e4c57.webp?exp=1767380645&sig=aaaa",
                  "backdrop_thumbhash": "3OcRJYB4d3h/iIeHeEh3eIhw+j3A",
                  "poster_url": "/api/v2/artwork/metadata/items/movie:the-glass-horizon/poster/w780.3f6c1d0a9b8e4c57.webp?exp=1767380645&sig=aaaa",
                  "poster_thumbhash": "1QcSHQRnh493V4dIh4eXh1h4kJUI"
                }
              },
              "next": {
                "program": {
                  "id": "prog-2", "channel_id": "ch-000", "start_at": "2026-01-02T19:22:00.000Z", "end_at": "2026-01-02T20:14:00.000Z",
                  "title": "The Long Voyage", "kind": "series", "subtitle": "Landfall", "season_number": 2, "episode_number": 5,
                  "categories": ["Drama"], "rating": "TV-14", "is_live": false, "is_new": false, "media_item_id": "episode:the-long-voyage-s02e05"
                },
                "summary": {
                  "media_item_id": "episode:the-long-voyage-s02e05", "type": "episode", "title": "Landfall", "series_id": "series:the-long-voyage",
                  "series_title": "The Long Voyage", "season_number": 2, "episode_number": 5, "year": 2021, "runtime": 52,
                  "content_rating": "TV-14", "genres": ["Drama"], "overview": "The crew sights land after ninety days at sea."
                }
              }
            },
            {
              "channel": {"id": "ch-002", "number": "3", "name": "Late Night", "mode": "scheduled", "tags": [], "favorite": false, "listed": true},
              "reason": "no_program"
            }
          ],
          "page": {"has_more": false},
          "lineup_revision": "3f6c1d0a9b8e4c57a1d2e3f405162738",
          "server_time": "2026-01-02T18:04:05.000Z",
          "timezone": "Europe/Berlin",
          "utc_offsets": [{"from": "2026-01-02T17:30:00.000Z", "utc_offset_seconds": 3600}],
          "position": {"offset": 0, "total": 2}
        }
        """;

    public static TvOnNowPage Page(string json) => JsonSerializer.Deserialize(json, LiveTvJsonContext.Default.TvOnNowPage)!;

    /// <summary>A channel as a list has it.</summary>
    public static string Channel(string id, string? name = null, string? number = null, bool favorite = false, string more = "") =>
        $$"""{"id": "{{id}}", {{(number is null ? "" : $"\"number\": \"{number}\", ")}}"name": "{{name ?? id}}", "mode": "live", "tags": [], "favorite": {{(favorite ? "true" : "false")}}, "listed": true{{more}}}""";

    public static string Program(string id, string title, DateTimeOffset start, DateTimeOffset end, string more = "") =>
        $$"""{"program": {"id": "{{id}}", "channel_id": "c", "start_at": "{{Iso(start)}}", "end_at": "{{Iso(end)}}", "title": "{{title}}", "is_live": false, "is_new": false{{more}} } }""";

    public static string Item(string channel, string? now = null, string? next = null, IEnumerable<string>? upcoming = null) =>
        $$"""{"channel": {{channel}}{{(now is null ? ", \"reason\": \"no_program\"" : $", \"now\": {now}")}}{{(next is null ? "" : $", \"next\": {next}")}}{{(upcoming is null ? "" : $", \"upcoming\": [{string.Join(", ", upcoming)}]")}}}""";

    public static string OnNowPage(IEnumerable<string> items, DateTimeOffset serverTime, int offset = 0, int? total = null, string revision = Revision, string more = "")
    {
        string[] all = [.. items];
        int whole = total ?? offset + all.Length;
        return $$"""
            {"items": [{{string.Join(", ", all)}}], "page": {"has_more": {{(offset + all.Length < whole ? "true" : "false")}}},
             "lineup_revision": "{{revision}}", "server_time": "{{Iso(serverTime)}}", "timezone": "UTC", "utc_offsets": [],
             "position": {"offset": {{offset}}, "total": {{whole}} }{{more}} }
            """;
    }

    /// <summary>A page of channels asked for its count alone.</summary>
    public static string Count(int total, string revision = Revision) => $$"""
        {"items": [], "page": {"has_more": false}, "lineup_revision": "{{revision}}", "position": {"offset": 0, "total": {{total}} } }
        """;

    public static string Collections(int uncollected, params (string Id, string Name, int Count, bool Hidden)[] collections) => $$"""
        {"items": [{{string.Join(", ", collections.Select(c =>
            $$"""{"id": "{{c.Id}}", "name": "{{c.Name}}", "channel_ids": [], "channel_count": {{c.Count}}, "hidden": {{(c.Hidden ? "true" : "false")}}}"""))}}],
         "lineup_revision": "3f6c1d0a9b8e4c57a1d2e3f405162738", "uncollected_count": {{uncollected}}}
        """;

    /// <summary>A program every hour on the hour, "18:00 on c1", as cells cut to the time asked for.</summary>
    public static string HourlyCells(string channelId, DateTimeOffset start, DateTimeOffset end)
    {
        var cells = new List<string>();
        for (var hour = new DateTimeOffset(start.UtcDateTime.Date.AddHours(start.UtcDateTime.Hour), TimeSpan.Zero); hour < end; hour = hour.AddHours(1))
        {
            var (from, to) = (hour < start ? start : hour, hour.AddHours(1) > end ? end : hour.AddHours(1));
            cells.Add($$"""
                {"start_at": "{{Iso(from)}}", "end_at": "{{Iso(to)}}", "status": "program", "program": {"id": "{{channelId}}-{{hour:ddHH}}", "channel_id": "{{channelId}}",
                 "start_at": "{{Iso(hour)}}", "end_at": "{{Iso(hour.AddHours(1))}}", "title": "{{hour:HH:mm}} on {{channelId}}", "is_live": false, "is_new": false} }
                """);
        }
        return string.Join(", ", cells);
    }

    internal static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
