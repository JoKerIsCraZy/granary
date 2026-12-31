using System.Text.Json;
using Granary.Core.Api.Home;

namespace Granary.Core.ViewModels.Settings;

/// <summary>Build the scoped save that Silo Web's lib/homeRows/profileOverrides.ts sends for one profile and page.</summary>
internal static class HomeOverrides
{
    internal static PageWrite Build(IReadOnlyList<HomeSection> original, IReadOnlyList<HomeSection> updated,
        IReadOnlyList<RowOverride> stored, bool scoped)
    {
        var before = original.Where(s => !s.IsLive).ToArray();
        var after = updated.Where(s => !s.IsLive).ToArray();
        var old = before.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var bySection = stored.Where(o => !string.IsNullOrEmpty(o.SectionId)).ToDictionary(o => o.SectionId!, StringComparer.Ordinal);
        var byOwnId = stored.Where(o => string.IsNullOrEmpty(o.SectionId) && !string.IsNullOrEmpty(o.Id))
            .ToDictionary(o => o.Id!, StringComparer.Ordinal);
        var ids = after.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

        // Appending a custom row, removing one and renaming one all leave untouched rows in server order.
        bool ordered = bySection.Values.Any(o => o.Position.HasValue)
            || !before.Where(s => ids.Contains(s.Id)).Select(s => s.Id)
                .SequenceEqual(after.Where(s => old.ContainsKey(s.Id)).Select(s => s.Id))
            || MovedNewRow();
        List<RowOverride> writes = [];
        for (int i = 0; i < after.Length; i++)
        {
            var row = after[i];
            var basis = old.GetValueOrDefault(row.Id);
            var saved = (row.IsCustom ? byOwnId : bySection).GetValueOrDefault(row.Id);
            bool? hero = basis is null || basis.Featured != row.Featured ? row.Featured
                : saved?.Featured is null || basis.Hidden || row.Hidden ? saved?.Featured : row.Featured;
            if (row.IsCustom)
            {
                writes.Add(new()
                {
                    Id = row.Id, SectionType = row.SectionType, Title = row.Title,
                    Position = ordered ? i : row.Position, Hidden = row.Hidden, Featured = hero ?? row.Featured,
                    ItemLimit = row.ItemLimit, Config = row.Config,
                });
                continue;
            }

            string? title = basis?.Title != row.Title ? row.Title == row.DefaultTitle ? null : row.Title
                : string.IsNullOrEmpty(saved?.Title) ? null : saved.Title;
            int? limit = basis?.ItemLimit == row.ItemLimit ? saved?.ItemLimit : row.ItemLimit;
            var config = SameConfig(row.Config, basis?.Config) ? saved?.Config : row.Config;
            if (!ordered && saved is null && !row.Hidden && title is null && hero is null && limit is null && config is null)
            {
                continue;
            }
            writes.Add(new()
            {
                Id = OverrideId(saved), SectionId = row.Id, Position = ordered ? i : null, Hidden = row.Hidden,
                Featured = hero, Title = title, ItemLimit = limit, Config = config,
            });
        }
        foreach (var removed in before.Where(r => !r.IsCustom && !ids.Contains(r.Id)))
        {
            writes.Add(new() { Id = OverrideId(bySection.GetValueOrDefault(removed.Id)), SectionId = removed.Id, Removed = true });
        }
        // Deleted personal rows stay in the listed set but have no override. Before scoped replacement, Silo
        // replaces the entire page and rejects listed_ids. Carry every unlisted override and tombstone forward.
        var listed = before.Concat(after).Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        if (!scoped)
        {
            writes.AddRange(stored.Where(row => !listed.Contains(string.IsNullOrEmpty(row.SectionId) ? row.Id! : row.SectionId)));
        }
        return new(writes, scoped ? listed.ToArray() : null);

        bool MovedNewRow()
        {
            int? position = null;
            foreach (var row in after)
            {
                if (old.ContainsKey(row.Id))
                {
                    if (position.HasValue)
                    {
                        return true;
                    }
                }
                else
                {
                    if (row.Position < position)
                    {
                        return true;
                    }
                    position = row.Position;
                }
            }
            return false;
        }
    }

    private static string OverrideId(RowOverride? stored) =>
        string.IsNullOrWhiteSpace(stored?.Id) ? Guid.NewGuid().ToString() : stored.Id;

    private static bool SameConfig(JsonElement? first, JsonElement? second) => first is { } a && second is { } b
        ? JsonElement.DeepEquals(a, b) : first is null && second is null;

    internal static IReadOnlyList<HomeSection> Interleave(IReadOnlyList<HomeSection> sections, IReadOnlyList<LiveSlot> live)
    {
        if (live.Count == 0)
        {
            return sections;
        }
        var groups = live.ToLookup(l => !string.IsNullOrEmpty(l.After) && sections.Any(s => s.Id == l.After) ? l.After : "");
        var result = groups[""].Select(ToSection).ToList();
        foreach (var row in sections)
        {
            result.Add(row);
            result.AddRange(groups[row.Id].Select(ToSection));
        }
        return result;

        static HomeSection ToSection(LiveSlot slot) => new()
        {
            Live = slot, SectionType = "tv_on_now", Id = "tv:" + slot.Id, Title = slot.Title, ItemLimit = slot.ItemLimit,
            IsCustom = slot.Own, Hidden = slot.Hidden,
        };
    }

    internal static LiveWrite Place(IReadOnlyList<HomeSection> rows)
    {
        string? after = null;
        List<LiveChange> changes = [];
        foreach (var row in rows)
        {
            if (row.Live is not { } live)
            {
                after = row.Id;
                continue;
            }
            changes.Add(live.Own
                ? new(string.IsNullOrEmpty(live.Id) ? null : live.Id, true, row.Hidden, after,
                    row.Title, live.Source, live.CollectionId, live.Group, row.ItemLimit)
                : new(live.Id, false, row.Hidden, after));
        }
        return new(changes.ToArray());
    }
}
