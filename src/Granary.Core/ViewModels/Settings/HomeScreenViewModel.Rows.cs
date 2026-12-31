using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Home;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

public sealed partial class HomeScreenViewModel
{
    private bool CurrentRow(HomeSection row) => CanEdit && Rows.Any(r => ReferenceEquals(r, row));

    private bool Selection(IReadOnlyList<HomeSection> rows) => CanEdit && rows.Count > 0
        && rows.All(CurrentRow) && rows.DistinctBy(r => r.Id).Count() == rows.Count;

    public Task MoveAsync(HomeSection row, int index)
    {
        if (!CurrentRow(row) || index < 0 || index >= Rows.Count || ReferenceEquals(Rows[index], row))
        {
            return Task.CompletedTask;
        }
        var next = Rows.ToList();
        next.Remove(row);
        next.Insert(index, row);
        return SaveAsync(next);
    }

    public Task ToggleAsync(IReadOnlyList<HomeSection> targets, bool? show = null)
    {
        if (!Selection(targets))
        {
            return Task.CompletedTask;
        }
        var ids = targets.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        return SaveAsync(Rows.Select(row => ids.Contains(row.Id)
            ? row with { Hidden = show.HasValue ? !show.Value : !row.Hidden } : row).ToArray());
    }

    public Task RemoveAsync(IReadOnlyList<HomeSection> targets)
    {
        if (!Selection(targets) || targets.Any(row => row.IsLive && !row.IsCustom))
        {
            return Task.CompletedTask;
        }
        var ids = targets.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        return SaveAsync(Rows.Where(row => !ids.Contains(row.Id)).ToArray());
    }

    public Task HeroAsync(HomeSection row) => CurrentRow(row) && row.CanBeHero
        ? UpsertAsync(row with { Featured = !row.Featured }, append: false) : Task.CompletedTask;

    public Task RestoreTitleAsync(HomeSection row) => CurrentRow(row) && row.HasRename
        ? UpsertAsync(row with { Title = row.DefaultTitle }, append: false) : Task.CompletedTask;

    public Task EditAsync(HomeSection row, RowEdit edit)
    {
        if (!CurrentRow(row) || !row.Editable || !ValidEdit(edit, row.IsLive, row.ItemLimit) || (edit.Featured && !row.CanBeHero))
        {
            return Task.CompletedTask;
        }
        return UpsertAsync(row with
        {
            Title = edit.Title.Trim(), Featured = edit.Featured, ItemLimit = edit.ItemLimit,
            Config = edit.Config ?? row.Config,
        }, append: false);
    }

    private bool ValidEdit(RowEdit edit, bool live, int? previous = null) => !string.IsNullOrWhiteSpace(edit.Title)
        && (edit.ItemLimit == previous || edit.ItemLimit >= 1 && edit.ItemLimit <= (live ? 50 : MaxItems))
        && edit.Config is null or { ValueKind: JsonValueKind.Object };

    public Task AddAsync(RowPreset preset, RowEdit edit)
    {
        if (!CanAdd || !Presets.Any(p => ReferenceEquals(p, preset)) || !ValidEdit(edit, false)
            || preset.Type == "tv_on_now" || (preset.Type == "collection_posters" && edit.Featured))
        {
            return Task.CompletedTask;
        }
        int max = Rows.Where(r => !r.IsLive).Select(r => r.Position).DefaultIfEmpty(-1).Max();
        return UpsertAsync(new HomeSection
        {
            Id = Guid.NewGuid().ToString(), Title = edit.Title.Trim(), SectionType = preset.Type, Position = max + 1,
            IsCustom = true, Featured = edit.Featured, ItemLimit = edit.ItemLimit, Config = edit.Config ?? preset.Config,
        }, append: true);
    }

    private Task UpsertAsync(HomeSection edited, bool append)
    {
        var next = Rows.Select(r => r.Id == edited.Id ? edited
            : edited.Featured && r.Featured ? r with { Featured = false } : r).ToList();
        if (append)
        {
            next.Add(edited);
        }
        return SaveAsync(next);
    }

    private Task SaveAsync(IReadOnlyList<HomeSection> updated)
    {
        bool sectionsChanged = !Rows.Where(r => !r.IsLive).SequenceEqual(updated.Where(r => !r.IsLive));
        var live = HomeOverrides.Place(updated);
        bool liveChanged = !live.Items.SequenceEqual(HomeOverrides.Place(Rows).Items);
        if (!CanEdit || (!sectionsChanged && !liveChanged) || (liveChanged && _tvVersion is null))
        {
            return Task.CompletedTask;
        }

        return ChangeAsync(async (actor, token) =>
        {
            var body = sectionsChanged ? HomeOverrides.Build(Rows, updated, _stored, _flags?.ScopedOverrideReplace == true) : null;
            if (body is { Overrides.Count: > 500 })
            {
                throw new JsonException();
            }
            // An On Now move must pass its validator before a regular profile row is reordered too.
            if (liveChanged)
            {
                await api.ReplaceLiveAsync(actor, _tvVersion!, live, token);
            }
            if (body is not null && Live(token))
            {
                await api.ReplaceAsync(actor, LibraryId, body, token);
            }
        });
    }

    public Task ResetAsync() => CanEdit ? ChangeAsync(async (actor, token) =>
    {
        await api.ResetAsync(actor, LibraryId, token);
        if (Live(token) && LibraryId is null && HasLive)
        {
            await api.ResetLiveAsync(actor, token);
        }
    }, reset: true) : Task.CompletedTask;

    private Task ChangeAsync(Func<HomeViewer, CancellationToken, Task> command, bool reset = false) =>
        ExecuteAsync(async (actor, token) =>
        {
            string? error = null;
            try
            {
                await command(actor, token);
            }
            catch (Exception ex) when (Live(token) && Recoverable(ex))
            {
                error = AppText.Get(reset ? "web.common.toast.homeRows.resetFailed" : "web.home.rows.draft.saveFailed");
            }
            if (!Live(token))
            {
                return;
            }
            // A failed body read may follow a committed write. Invalidate Home and refetch before accepting another edit.
            changes.Report();
            await ReadPageAsync(actor, token);
            if (!Live(token) || IsError)
            {
                return;
            }
            if (error is not null)
            {
                Notice(error, true);
            }
            else if (reset)
            {
                Notice(AppText.Get("web.common.toast.homeRows.reset"));
            }
        });

    public Task LoadRecipesAsync() => !CanAdd ? Task.CompletedTask : ExecuteAsync(async (actor, token) =>
    {
        Presets = [];
        var catalog = await api.RecipesAsync(actor, token);
        if (!Live(token))
        {
            return;
        }
        var rows = new List<RowPreset>();
        foreach (var group in catalog.Categories ?? throw new JsonException())
        {
            foreach (var recipe in group?.Recipes ?? throw new JsonException())
            {
                if (recipe is null || !Id(recipe.Type) || recipe.Type is "tv_on_now" or "genre" or "award_winners" or "next_up" or "admin_curated_list" ||
                    recipe.AdminOnly && session.Account?.IsAdmin != true ||
                    recipe.Type == "collection_posters" && _capabilities?.CollectionRows != true)
                {
                    continue;
                }
                foreach (var preset in recipe.Presets ?? [])
                {
                    if (preset is null || !Id(preset.Key) || string.IsNullOrWhiteSpace(preset.DisplayName))
                    {
                        continue;
                    }
                    rows.Add(new(recipe.Type, group.Category, preset.Key,
                        AppText.ServerText(preset.DisplayNameKey, null, preset.DisplayName),
                        AppText.ServerText(preset.DescriptionShortKey, null, preset.DescriptionShort ?? ""),
                        preset.DefaultParams, recipe.SupportsRotation, recipe.AvoidDuplicates));
                }
                if (recipe is { Type: "custom_filter", Presets.Length: 0 })
                {
                    rows.Add(new(recipe.Type, group.Category, recipe.Type, AppText.Get("web.home.rows.kinds.customFilter"),
                        "", null, false, false));
                }
            }
        }
        Presets = rows.DistinctBy(r => (r.Type, r.Key)).ToArray();
    });

    public Task PreviewAsync(HomeSection row) => !CurrentRow(row) || row.IsLive ? Task.CompletedTask
        : ExecuteAsync(async (actor, token) =>
        {
            Preview = [];
            var result = await api.PreviewAsync(actor, LibraryId, row.Id, token);
            if (!Live(token))
            {
                return;
            }
            if (result.Id != row.Id)
            {
                throw new JsonException();
            }
            Preview = result.Items.Where(i => i is not null).Take(12).ToArray();
        });

    public Task LoadSeasonsAsync() => !CanEdit ? Task.CompletedTask : ExecuteAsync(async (actor, token) =>
    {
        Seasons = null;
        var catalog = await api.SeasonsAsync(actor, token);
        if (catalog.Themes is null || catalog.Themes.Any(theme => theme is null || !Id(theme.Key)
            || theme.Vibes is null || theme.Vibes.Any(v => v is null || !Id(v.Key))))
        {
            throw new JsonException();
        }
        if (Live(token))
        {
            Seasons = catalog;
        }
    });

    public Task LoadCollectionsAsync() => !CanEdit ? Task.CompletedTask : ExecuteAsync(async (actor, token) =>
    {
        Collections = [];
        var options = new List<HomeCollection>();
        var own = await OptionalAsync(api.SourcesAsync(actor, "collections", null, token), token);
        if (!Live(token))
        {
            return;
        }
        Add(own?.Items ?? [], true);
        foreach (var library in Libraries)
        {
            var result = await OptionalAsync(api.LibraryCollectionsAsync(actor, library.Id, token), token);
            if (!Live(token))
            {
                return;
            }
            Add(result?.Collections ?? [], false);
        }
        Collections = options.DistinctBy(c => c.Key).ToArray();

        void Add(IEnumerable<RowSource> rows, bool personal)
        {
            foreach (var row in rows)
            {
                if (row is not null && !row.Hidden && Id(row.Id))
                {
                    options.Add(new(row.Id, personal, row.Title ?? row.Name ?? row.Id));
                }
            }
        }
    });

    public Task SearchTitlesAsync(string phrase) => !CanEdit || string.IsNullOrWhiteSpace(phrase)
        ? Task.CompletedTask : ExecuteAsync(async (actor, token) =>
        {
            Titles = [];
            var page = await api.SearchAsync(actor, phrase.Trim(), token);
            if (Live(token))
            {
                Titles = page.Items.Where(item => item is not null && Id(item.ContentId)).DistinctBy(item => item.ContentId).ToArray();
            }
        });

    public Task LoadChoicesAsync(string type) => !CanEdit || !Id(type) ? Task.CompletedTask
        : ExecuteAsync(async (actor, token) =>
        {
            Choices = [];
            if (type is "collections" or "liveCollections" or "groups")
            {
                List<RowChoice> choices = [];
                string? cursor = null;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                do
                {
                    var page = await api.SourcesAsync(actor, type, cursor, token);
                    if (!Live(token))
                    {
                        return;
                    }
                    foreach (var entry in page.Items ?? throw new JsonException())
                    {
                        if (entry is null || entry.Hidden)
                        {
                            continue;
                        }
                        string value = (type == "groups" ? entry.Name : entry.Id) ?? "";
                        if (Id(value))
                        {
                            choices.Add(new(value, entry.Title ?? entry.Name ?? value, entry.CollectionType));
                        }
                    }
                    if (page.Page is not { HasMore: true })
                    {
                        break;
                    }
                    cursor = page.Page.NextCursor;
                    if (type != "groups" || string.IsNullOrEmpty(cursor) || !seen.Add(cursor) || seen.Count > 200)
                    {
                        throw new JsonException();
                    }
                }
                while (true);
                Choices = choices.DistinctBy(c => c.Value).ToArray();
            }
            else
            {
                var choices = await api.CandidatesAsync(actor, type, token);
                if (Live(token))
                {
                    Choices = (choices.Candidates ?? []).Where(c => c is not null && Id(c.Value)).ToArray();
                }
            }
        });

    public Task SaveLiveAsync(HomeSection? current, RowEdit edit, string source, string? value)
    {
        if (!CanEdit || !HasLive || !ValidEdit(edit, true) || edit.Featured ||
            current is not null && (!CurrentRow(current) || !current.IsLive || !current.IsCustom) ||
            source is not ("favorites" or "collection" or "group") || source != "favorites" && !Id(value))
        {
            return Task.CompletedTask;
        }
        var live = new LiveSlot(current?.Live?.Id ?? "", edit.Title.Trim(), null, true, current?.Hidden == true, true,
            source, source == "collection" ? value : null, source == "group" ? value : null, edit.ItemLimit);
        return UpsertAsync(new HomeSection
        {
            Live = live, Id = current?.Id ?? "tv:new:" + Guid.NewGuid(), SectionType = "tv_on_now",
            Title = live.Title, IsCustom = true, Hidden = live.Hidden, ItemLimit = live.ItemLimit,
        }, append: current is null);
    }

    public static (string Source, string? Value) LiveSource(HomeSection row) =>
        (row.Live?.Source ?? "favorites", row.Live?.CollectionId ?? row.Live?.Group);
}
