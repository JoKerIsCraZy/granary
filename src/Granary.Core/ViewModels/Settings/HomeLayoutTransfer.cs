using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Home;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

public sealed record ExtraHomeRow(string? LibraryId, string Id, string Title, string Page);
internal sealed record PlannedPage(string? LibraryId, string Label, RowOverride[] Overrides, bool Replace);

/// <summary>The preview is held by the original page until it is confirmed or the viewer changes.</summary>
public sealed class HomeImportPlan
{
    internal HomeImportPlan(bool sameServer, List<PlannedPage> pages, List<string> skipped, List<ExtraHomeRow> additions, bool? hideWatched)
    {
        SameServer = sameServer;
        Pages = pages;
        PageNames = pages.Where(p => p.Replace).Select(p => p.Label).ToArray();
        Skipped = skipped;
        Added = additions;
        HideWatched = hideWatched;
    }

    internal IReadOnlyList<PlannedPage> Pages { get; }
    public IReadOnlyList<string> PageNames { get; }
    public IReadOnlyList<string> Skipped { get; }
    public IReadOnlyList<ExtraHomeRow> Added { get; }
    public bool SameServer { get; }
    public bool? HideWatched { get; }
}

/// <summary>Version 1 of Silo's lib/homeLayoutTransfer.ts. No credentials, profile IDs from the session or private override IDs.</summary>
internal static class HomeLayoutTransfer
{
    internal const string Format = "silo-home-layout";
    private static readonly string[] SingleKeys = ["filter_library_id", "generated_library_id", "library_id"];
    private static readonly string[] ManyKeys = ["filter_library", "filter_library_ids", "library_ids"];

    internal static LayoutLibrary LibraryOf(Library library) =>
        long.TryParse(library.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
        ? new(id, library.Name, library.Type) : throw new JsonException();

    internal static RowOverride Portable(RowOverride row) => row with
    {
        Id = null, SectionId = Empty(row.SectionId), Title = Empty(row.Title), SectionType = Empty(row.SectionType),
        Hidden = True(row.Hidden), Removed = True(row.Removed), IsUserAdded = True(row.IsUserAdded),
        UserSectionType = Empty(row.UserSectionType), UserTitle = Empty(row.UserTitle),
    };

    private static string? Empty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    private static bool? True(bool? value) => value == true ? true : null;

    internal static HomeLayoutFile Parse(string input)
    {
        if (input.Length > HomeScreenViewModel.MaxFileBytes)
        {
            throw new JsonException();
        }
        var file = JsonSerializer.Deserialize(input, HomeScreenJson.Default.HomeLayoutFile) ?? throw new JsonException();
        if (file.Format != Format || file.Version != 1 || file.ServerId is null || file.Pages is not { Length: > 0 and <= 1000 })
        {
            throw new JsonException();
        }

        var libraries = file.Libraries ?? [];
        if (libraries.Any(l => l is null || l.Id <= 0 || string.IsNullOrWhiteSpace(l.Name) || l.Type is null) ||
            libraries.DistinctBy(l => l.Id).Count() != libraries.Length)
        {
            throw new JsonException();
        }

        HashSet<long?> seen = [];
        foreach (var page in file.Pages)
        {
            if (page is null || page.Scope is not ("home" or "library") || (page.Scope == "home" ? page.LibraryId.HasValue : page.LibraryId is not > 0)
                || !seen.Add(page.LibraryId) || page.Overrides is null or { Length: > 500 })
            {
                throw new JsonException();
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in page.Overrides)
            {
                // Never turn a malformed nonempty page into a reset.
                if (row is null || row.SectionId?.Length > 128 || row.Title?.Length > 200 || row.UserTitle?.Length > 200
                    || row.SectionType?.Length > 64 || row.UserSectionType?.Length > 64 || row.ItemLimit < 0 || row.Position < 0
                    || row.Config is { ValueKind: not JsonValueKind.Object } || row.UserConfig is { ValueKind: not JsonValueKind.Object }
                    || (Empty(row.SectionId) is null ? Empty(row.SectionType) is null && Empty(row.UserSectionType) is null
                        : !ids.Add(row.SectionId!)))
                {
                    throw new JsonException();
                }
            }
        }
        return file with { Libraries = libraries };
    }

    internal static Dictionary<long, LayoutLibrary> MatchLibraries(HomeLayoutFile file, LayoutLibrary[] target, bool same)
    {
        if (same)
        {
            return target.ToDictionary(l => l.Id);
        }
        static (string, string) Key(LayoutLibrary library) => (library.Name.Trim().ToUpperInvariant(), library.Type);
        var source = file.Libraries.ToLookup(Key);
        var local = target.ToLookup(Key);
        return file.Libraries.Where(l => source[Key(l)].Count() == 1 && local[Key(l)].Count() == 1)
            .ToDictionary(l => l.Id, l => local[Key(l)].Single());
    }

    internal static string? Problem(JsonElement? config, bool same, IReadOnlySet<string> profiles, IReadOnlySet<string> collections,
        Dictionary<long, LayoutLibrary> map, out JsonElement? remapped)
    {
        remapped = null;
        if (config is not { ValueKind: JsonValueKind.Object } data)
        {
            return null;
        }
        var obj = JsonNode.Parse(data.GetRawText())!.AsObject();
        string? Value(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? Empty(s) : null;
        if (Value(obj["profile_id"]) is { } profile && (!same || !profiles.Contains(profile)))
        {
            return "profile";
        }
        if (!same && Value(obj["library_collection_id"]) is not null)
        {
            return "collection";
        }
        if (Value(obj["user_collection_id"]) is { } id && (!same || !collections.Contains(id)))
        {
            return "collection";
        }
        if (obj["collections"] is JsonArray refs && refs.Any(r => r is not JsonObject reference || !same ||
            (Value(reference["source"]) == "user" && !collections.Contains(Value(reference["id"]) ?? ""))))
        {
            return "collection";
        }
        foreach (var key in SingleKeys)
        {
            if (obj[key] is null)
            {
                continue;
            }
            if (!Map(obj[key], out var mapped))
            {
                return "library";
            }
            obj[key] = mapped;
        }
        foreach (var key in ManyKeys)
        {
            if (obj[key] is not JsonArray values)
            {
                continue;
            }
            for (int i = 0; i < values.Count; i++)
            {
                if (!Map(values[i], out var mapped))
                {
                    return "library";
                }
                values[i] = mapped;
            }
        }
        using var doc = JsonDocument.Parse(obj.ToJsonString());
        remapped = doc.RootElement.Clone();
        return null;

        bool Map(JsonNode? node, out JsonNode? output)
        {
            output = null;
            if (node is not JsonValue value)
            {
                return false;
            }
            var text = Value(node);
            if (!value.TryGetValue<long>(out long number) && !long.TryParse(text, CultureInfo.InvariantCulture, out number))
            {
                return false;
            }
            if (number <= 0)
            {
                output = node.DeepClone();
                return true;
            }
            if (!map.TryGetValue(number, out var library))
            {
                return false;
            }
            output = text is null ? JsonValue.Create(library.Id) : JsonValue.Create(library.Id.ToString(CultureInfo.InvariantCulture));
            return true;
        }
    }

    internal static PageWrite Merge(PlannedPage page, IReadOnlyList<RowOverride> existing, bool same, HashSet<string> hide)
    {
        var saved = existing.Where(o => !string.IsNullOrEmpty(o.SectionId)).ToDictionary(o => o.SectionId!, StringComparer.Ordinal);
        if (!same)
        {
            // Local server-row overrides survive an import of another server's personal rows.
            return new([.. saved.Values, .. page.Overrides]);
        }
        List<RowOverride> rows = [];
        if (!page.Replace)
        {
            rows.AddRange(existing.Select(o => o.SectionId is not null && hide.Remove(o.SectionId) && o.Removed != true
                ? o with { Hidden = true } : o));
        }
        else
        {
            foreach (var row in page.Overrides)
            {
                if (row.SectionId is not { } id)
                {
                    rows.Add(row);
                    continue;
                }
                hide.Remove(id);
                rows.Add(row with { Id = saved.GetValueOrDefault(id)?.Id ?? Guid.NewGuid().ToString() });
            }
        }
        foreach (var id in hide)
        {
            rows.Add(new() { SectionId = id, Hidden = true, Id = saved.GetValueOrDefault(id)?.Id ?? Guid.NewGuid().ToString() });
        }
        return new(rows);
    }
}
