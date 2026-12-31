using System.Text.Json;
using System.Text.Json.Nodes;
using Granary.Core.Api.Catalog;

namespace Granary.Core.ViewModels.Settings;

/// <summary>Collection IDs have two distinct namespaces, including when the ID strings happen to match.</summary>
public sealed record HomeCollection(string Id, bool Personal, string Title)
{
    public string Key => (Personal ? "user:" : "library:") + Id;
    internal string Property => Personal ? "user_collection_id" : "library_collection_id";
}

/// <summary>Edits a detached draft. Unsupported recipe parameters survive a change to another field.</summary>
public sealed class HomeRecipe(JsonElement? initial)
{
    private readonly JsonObject _config = initial is { ValueKind: JsonValueKind.Object } data
        ? JsonNode.Parse(data.GetRawText())!.AsObject() : new();

    public JsonElement Config
    {
        get
        {
            using var doc = JsonDocument.Parse(_config.ToJsonString());
            return doc.RootElement.Clone();
        }
    }

    private static string? Text(JsonNode? value) =>
        value is JsonValue node && node.TryGetValue<string>(out var result) ? result : null;
    private static long? Number(JsonNode? value) =>
        value is JsonValue node && node.TryGetValue<long>(out long result) ? result : null;
    public string? String(string key) => Text(_config[key]);
    public long? Integer(string key) => Number(_config[key]);
    public bool? Flag(string key) => _config[key] is JsonValue node && node.TryGetValue<bool>(out var result) ? result : null;
    public IEnumerable<string> Strings(string key) => _config[key] is JsonArray items ? items.Select(Text).OfType<string>() : [];
    public void Set(string key, JsonNode? value)
    {
        if (value is null)
        {
            _config.Remove(key);
        }
        else
        {
            _config[key] = value;
        }
    }

    public void SetStrings(string key, IEnumerable<string> values)
    {
        var items = new JsonArray();
        foreach (string value in values)
        {
            items.Add((JsonNode)value);
        }
        Set(key, items);
    }

    public void SetOrder(string pair)
    {
        var parts = pair.Split(':');
        if (pair == "default")
        {
            Set("sort", null);
            Set("order", null);
        }
        else if (parts.Length == 2 && parts[1] is "asc" or "desc")
        {
            Set("sort", parts[0]);
            Set("order", parts[1]);
        }
    }

    private bool HasFlatFilter => Integer("filter_library_id").HasValue || _config["filter_library_ids"] is JsonArray { Count: > 0 };

    public IReadOnlyList<long> LibraryIds
    {
        get
        {
            var list = _config[HasFlatFilter ? "filter_library_ids" : "library_ids"] as JsonArray;
            return (list?.Select(Number) ?? []).Append(Integer("filter_library_id")).OfType<long>().Where(id => id > 0).Distinct().ToArray();
        }
    }

    public void SetLibraries(IEnumerable<long> ids)
    {
        var selected = ids.Where(id => id > 0).Distinct().ToArray();
        var values = new JsonArray();
        foreach (long id in selected)
        {
            values.Add((JsonNode)id);
        }
        var owner = Integer("generated_library_id") ?? Integer("filter_library_id");
        if (!string.IsNullOrWhiteSpace(String("generated_source")) && owner is > 0)
        {
            _config["generated_library_id"] = selected.Length > 0 && !selected.Contains(owner.Value) ? null : (JsonNode)owner.Value;
        }
        if (!HasFlatFilter && (_config["library_ids"] is JsonArray || String("media_scope") is not null))
        {
            Set("library_ids", values.Count == 0 ? null : values);
            return;
        }
        Set("filter_library_id", null);
        Set("filter_library_ids", values.Count == 0 ? null : values);
        if (values.Count == 0)
        {
            Set("library_ids", null);
        }
    }

    /// <summary>Family movie night has no holiday editor. A title change must leave its hidden holidays intact.</summary>
    public void SetCustomHolidays(JsonArray holidays, bool familyOnly)
    {
        if (!familyOnly)
        {
            Set("custom_holidays", holidays.Count == 0 ? null : holidays);
        }
    }

    public SmartQuery Query
    {
        get
        {
            var query = SmartQuery.Read(Config);
            query = query with { Limit = null };
            if (SmartSort.NormalizeField(String("sort")) is { } sortField)
            {
                string order = String("order") is ("asc" or "desc") and var explicitOrder ? explicitOrder : SmartSort.DefaultOrder(sortField);
                query = query with { Sort = new SmartSort(sortField, order) };
            }
            string? scope = query.MediaScope ?? String("filter_type");
            return query with { LibraryIds = LibraryIds, MediaScope = scope is not null && SmartQuery.MediaScopes.Contains(scope) ? scope : null };
        }
    }

    public void SetRules(SmartQuery rules)
    {
        foreach (string key in new[] { "filter_type", "filter_library_id", "filter_library_ids", "order", "media_scope", "limit" })
        {
            _config.Remove(key);
        }
        var saved = JsonSerializer.SerializeToElement(rules with { Limit = null }, CollectionsJsonContext.Default.SmartQuery);
        foreach (var property in saved.EnumerateObject())
        {
            Set(property.Name, JsonNode.Parse(property.Value.GetRawText()));
        }
    }

    public IReadOnlyList<HomeCollection> Collections()
    {
        var list = _config["collections"] is JsonArray values ? values.OfType<JsonObject>() : [_config];
        var result = new List<HomeCollection>();
        foreach (var item in list)
        {
            string? personal = Text(item["user_collection_id"]);
            bool own = !string.IsNullOrWhiteSpace(personal);
            string? id = own ? personal : Text(item["library_collection_id"]);
            if (!string.IsNullOrWhiteSpace(id))
            {
                result.Add(new(id, own, id));
            }
        }
        return result.DistinctBy(c => c.Key).ToArray();
    }

    public void SetCollections(IReadOnlyList<HomeCollection> rows, bool single)
    {
        Set("user_collection_id", null);
        Set("library_collection_id", null);
        Set("collections", null);
        if (single)
        {
            if (rows.Count > 0)
            {
                Set(rows[0].Property, rows[0].Id);
            }
            return;
        }
        var list = new JsonArray();
        foreach (var row in rows)
        {
            list.Add((JsonNode)new JsonObject { [row.Property] = row.Id });
        }
        Set("collections", list);
    }
}
