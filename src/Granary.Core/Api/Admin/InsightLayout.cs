using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Granary.Core.Api.Admin;

/// <summary>
/// Silo stores a client-owned document. Append only to version 1 and round-trip every property, including
/// widgets and views a newer web client added. Only an explicit null means this account has no saved layout.
/// </summary>
internal sealed record InsightLayout([property: JsonRequired] JsonObject? Layout)
{
    internal static bool Supported(string id) => id is "top-titles" or "top-profiles" or "insights-plays" or
        "insights-viewing-hours" or "insights-weekday" or "insights-hour-of-day" or "insights-active-people" or "insights-library-coverage";

    internal bool Valid => Layout?["version"] is JsonValue v && v.TryGetValue<int>(out int version) && version == 1
        && Layout["entries"] is JsonArray entries && entries.All(e => Field(e, "id") is { Length: > 0 });

    private static string? Field(JsonNode? item, string key) =>
        item is JsonObject entry && entry[key] is JsonValue field && field.TryGetValue<string>(out string? text) ? text : null;

    internal bool Placed(string id) => Layout?["entries"] is JsonArray entries && entries.Any(e => Field(e, "id") == id);

    internal IEnumerable<(string Id, string Range, string? View)> Widgets()
    {
        if (Layout?["entries"] is not JsonArray entries)
        {
            yield break;
        }
        foreach (var entry in entries)
        {
            if (Field(entry, "id") is { } id && Supported(id))
            {
                string range = Field(entry, "range") switch
                {
                    "week" => "7d",
                    "quarter" => "90d",
                    "year" => "1y",
                    "all" => "all",
                    "month" => "30d",
                    _ => id is "top-titles" or "top-profiles" ? "7d" : "30d",
                };
                yield return (id, range, Field(entry, "view"));
            }
        }
    }

    private static JsonObject Widget(string id, int span, int rows, string? range = null)
    {
        var widget = new JsonObject { ["id"] = id, ["span"] = span, ["rows"] = rows };
        if (range is not null)
        {
            widget["range"] = range;
        }
        return widget;
    }

    // DEFAULT_LAYOUT_ORDER and the default sizes from web/src/components/admin/dashboard/registry.ts.
    internal static InsightLayout Default() => new(new JsonObject
    {
        ["version"] = 1,
        ["entries"] = new JsonArray(
            Widget("stat-active-streams", 2, 1), Widget("stat-egress-now", 2, 1), Widget("stat-profiles-active", 2, 1),
            Widget("stat-movies", 2, 1), Widget("stat-shows", 2, 1), Widget("stat-storage", 2, 1),
            Widget("health-strip", 12, 1), Widget("now-playing", 12, 3), Widget("playback-24h", 6, 3, "day"),
            Widget("egress-24h", 6, 3, "day"), Widget("top-titles", 6, 3, "week"), Widget("top-profiles", 6, 3, "week"),
            Widget("libraries", 7, 4), Widget("users", 5, 4), Widget("recent-activity", 12, 4)),
    });

    internal InsightLayout? Append(string id, string range)
    {
        if (!Valid || !Supported(id) || Placed(id))
        {
            return null;
        }
        var copy = Layout!.DeepClone().AsObject();
        string window = range switch
        {
            "7d" => "week",
            "90d" => "quarter",
            "1y" => "year",
            "all" => "all",
            "30d" => "month",
            _ => id is "top-titles" or "top-profiles" ? "week" : "month",
        };
        copy["entries"]!.AsArray().Add((JsonNode)Widget(id, id == "insights-weekday" ? 4 : 6,
            id is "insights-weekday" or "insights-hour-of-day" ? 2 : 3, window));
        return new(copy);
    }
}
