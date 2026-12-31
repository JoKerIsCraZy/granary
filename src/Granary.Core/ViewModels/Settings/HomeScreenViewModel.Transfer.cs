using System.Globalization;
using System.Text;
using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Home;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

public sealed partial class HomeScreenViewModel
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public byte[]? ExportData { get; private set; }
    public HomeImportPlan? Plan { get; private set; }

    public Task ExportAsync() => CanTransfer ? ExecuteAsync(async (actor, token) =>
    {
        ExportData = null;
        if (!HasPreference(HomeScreenApi.HideWatched))
        {
            Notice(AppText.Get("web.home.layout.transfer.preferencesFailed"), true);
            return;
        }
        var identity = await api.IdentityAsync(actor, token);
        if (!Live(token))
        {
            return;
        }
        if (!Id(identity.ServerId))
        {
            throw new JsonException();
        }
        var libraries = Libraries.Select(HomeLayoutTransfer.LibraryOf).ToArray();
        List<LayoutPage> pages = [];
        foreach (long? library in libraries.Select(l => (long?)l.Id).Prepend(null))
        {
            string? target = library?.ToString(CultureInfo.InvariantCulture);
            var saved = await api.OverridesAsync(actor, target, token);
            if (!Live(token))
            {
                return;
            }
            if (!ValidOverrides(saved))
            {
                throw new JsonException();
            }
            var baseline = _flags?.HomeLayoutBaseline == true
                ? await OptionalAsync(api.BaselineAsync(actor, target, token), token) : null;
            if (!Live(token))
            {
                return;
            }
            pages.Add(new(library is null ? "home" : "library", library, saved.Items.Select(HomeLayoutTransfer.Portable).ToArray(),
                baseline?.SectionTokens));
        }
        var file = new HomeLayoutFile(HomeLayoutTransfer.Format, 1, ExportTime, identity.ServerId, libraries, HideWatched, pages.ToArray());
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(file, HomeScreenJson.Default.HomeLayoutFile);
        if (bytes.Length > MaxFileBytes)
        {
            Notice(AppText.Get("web.home.layout.transfer.tooLargeToExport"), true);
            return;
        }
        ExportData = bytes;
    }) : Task.CompletedTask;

    public Task PlanAsync(string input) => CanTransfer ? ExecuteAsync(async (actor, token) =>
    {
        Plan = null;
        HomeLayoutFile file;
        try
        {
            if (Encoding.UTF8.GetByteCount(input) > MaxFileBytes)
            {
                throw new JsonException();
            }
            file = HomeLayoutTransfer.Parse(input);
        }
        catch (JsonException)
        {
            Notice(AppText.Get("web.home.layout.transfer.damaged"), true);
            return;
        }

        var identity = await api.IdentityAsync(actor, token);
        if (!Live(token))
        {
            return;
        }
        bool same = Id(identity.ServerId) && identity.ServerId == file.ServerId;
        var map = HomeLayoutTransfer.MatchLibraries(file, Libraries.Select(HomeLayoutTransfer.LibraryOf).ToArray(), same);
        var personal = file.Pages.SelectMany(p => p.Overrides).Where(r => string.IsNullOrEmpty(r.SectionId)).ToArray();
        var recipes = personal.Length > 0 ? await api.RecipesAsync(actor, token) : null;
        if (!Live(token))
        {
            return;
        }
        var offered = (recipes?.Categories ?? []).Where(g => g is not null).SelectMany(g => g.Recipes ?? [])
            .Where(r => r is not null).DistinctBy(r => r.Type).Where(r => Id(r.Type)).ToDictionary(r => r.Type);
        var configs = file.Pages.SelectMany(p => p.Overrides).SelectMany(o => new[] { o.Config, o.UserConfig }).OfType<JsonElement>().ToArray();
        bool Has(string key) => configs.Any(config => config.TryGetProperty(key, out _));

        var profiles = same && Has("profile_id") ? await ReferencesAsync("profiles") : [];
        if (!Live(token))
        {
            return;
        }
        var collections = same && (Has("user_collection_id") || Has("collections")) ? await ReferencesAsync("collections") : [];
        if (!Live(token))
        {
            return;
        }
        List<PlannedPage> pages = [];
        List<string> skipped = [];
        List<ExtraHomeRow> added = [];
        foreach (var page in file.Pages)
        {
            string? library = null;
            string name = AppText.Get("web.home.rows.pages.home");
            if (page.LibraryId is { } id)
            {
                if (!map.TryGetValue(id, out var target))
                {
                    skipped.Add(file.Libraries.FirstOrDefault(l => l.Id == id)?.Name
                        ?? AppText.Get("web.home.layout.transfer.libraryFallback", "id", id));
                    continue;
                }
                library = target.Id.ToString(CultureInfo.InvariantCulture);
                name = target.Name;
            }

            List<RowOverride> rows = [];
            foreach (var raw in page.Overrides)
            {
                var row = HomeLayoutTransfer.Portable(raw);
                string? type = row.UserSectionType ?? row.SectionType;
                string label = row.UserTitle ?? row.Title ?? type ?? row.SectionId ?? AppText.Get("web.home.layout.transfer.untitledSection");
                string? reason = null;
                if (row.SectionId is not null && !same)
                {
                    reason = "library";
                }
                if (row.SectionId is null)
                {
                    if (row.Removed == true)
                    {
                        continue;
                    }
                    if (type is null or "next_up" or "tv_on_now" || !offered.ContainsKey(type) && type is not ("genre" or "custom_filter"))
                    {
                        reason = "unknownRecipe";
                    }
                    else if (offered.GetValueOrDefault(type)?.AdminOnly == true && session.Account?.IsAdmin != true)
                    {
                        reason = "customDisabled";
                    }
                    row = row with { Id = Guid.NewGuid().ToString() };
                }
                if (reason is null)
                {
                    try
                    {
                        var main = HomeLayoutTransfer.Problem(row.Config, same, profiles, collections, map, out var config);
                        var secondary = HomeLayoutTransfer.Problem(row.UserConfig, same, profiles, collections, map, out var userConfig);
                        reason = secondary ?? (row.UserConfig is null ? main : null);
                        row = row with { Config = config, UserConfig = userConfig };
                    }
                    catch (ArgumentException)
                    {
                        throw new JsonException();
                    }
                }
                if (reason is null)
                {
                    rows.Add(row);
                }
                else
                {
                    skipped.Add(AppText.Get("web.home.layout.skippedSection", ("page", name), ("section", label),
                    ("reason", AppText.Get($"web.home.layout.transfer.skip.{reason}"))));
                }
            }

            bool replace = rows.Count > 0 || same && page.Overrides.Length == 0;
            int previous = added.Count;
            if (same && page.ServerSectionTokens is { Length: > 0 and <= 10000 } tokens && _flags?.HomeLayoutBaseline == true)
            {
                var baseline = await OptionalAsync(api.BaselineAsync(actor, library, token), token);
                if (!Live(token))
                {
                    return;
                }
                var known = new HashSet<string>(tokens, StringComparer.Ordinal);
                if (baseline?.VisibleSections is { } entries && entries.All(r => r is not null && Id(r.Id) && Id(r.Token))
                    && entries.Any(entry => known.Contains(entry.Token)))
                {
                    var mentioned = page.Overrides.Select(r => r.SectionId).ToHashSet();
                    foreach (var entry in entries.Where(r => !known.Contains(r.Token) && !mentioned.Contains(r.Id)))
                    {
                        added.Add(new(library, entry.Id, entry.Title ?? entry.Id, name));
                    }
                }
            }
            if (replace || previous != added.Count)
            {
                pages.Add(new(library, name, rows.ToArray(), replace));
            }
        }
        Plan = new HomeImportPlan(same, pages, skipped, added, file.HideWatchedItems);

        async Task<HashSet<string>> ReferencesAsync(string resource)
        {
            var sources = await api.SourcesAsync(actor, resource, null, token);
            if (sources.Items is null || sources.Page?.HasMore == true)
            {
                throw new JsonException();
            }
            return sources.Items.Where(s => s is not null && Id(s.Id)).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        }
    }) : Task.CompletedTask;

    public Task ApplyImportAsync(HomeImportPlan plan, IReadOnlyList<ExtraHomeRow> hide)
    {
        if (!CanTransfer || plan is null || !ReferenceEquals(plan, Plan) ||
            hide.Any(row => !plan.Added.Any(item => ReferenceEquals(row, item))))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            Plan = null;
            List<string> failures = [];
            bool attempted = false;
            foreach (var page in plan.Pages)
            {
                if (!Live(token))
                {
                    return;
                }
                try
                {
                    var hidden = hide.Where(row => row.LibraryId == page.LibraryId).Select(row => row.Id).ToHashSet();
                    if (hidden.Count > 0)
                    {
                        var baseline = await api.BaselineAsync(actor, page.LibraryId, token);
                        if (!Live(token))
                        {
                            return;
                        }
                        hidden.IntersectWith((baseline.VisibleSections ?? []).Where(entry => entry is not null).Select(entry => entry.Id));
                    }
                    if (!page.Replace && hidden.Count == 0)
                    {
                        continue;
                    }
                    var latest = await api.OverridesAsync(actor, page.LibraryId, token);
                    if (!Live(token))
                    {
                        return;
                    }
                    if (!ValidOverrides(latest))
                    {
                        throw new JsonException();
                    }
                    var body = HomeLayoutTransfer.Merge(page, latest.Items, plan.SameServer, hidden);
                    if (body.Overrides.Count > 500)
                    {
                        throw new JsonException();
                    }
                    attempted = true;
                    await api.ReplaceAsync(actor, page.LibraryId, body, token);
                }
                catch (Exception ex) when (Recoverable(ex) && Live(token))
                {
                    failures.Add(AppText.Get("web.home.layout.pageFailed", ("page", page.Label), ("error", LibraryErrors.Describe(ex))));
                }
            }
            if (!Live(token))
            {
                return;
            }
            if (plan.HideWatched is { } value)
            {
                try
                {
                    attempted = true;
                    await api.SetAsync(actor, HomeScreenApi.HideWatched, value ? "true" : "false", token);
                }
                catch (Exception ex) when (Recoverable(ex) && Live(token))
                {
                    failures.Add(AppText.Get("web.home.layout.hideWatchedFailed", "error", LibraryErrors.Describe(ex)));
                }
            }
            if (!Live(token))
            {
                return;
            }
            if (attempted)
            {
                changes.Report();
                await ReadPageAsync(actor, token);
                if (!Live(token))
                {
                    return;
                }
                var preferences = await OptionalAsync(api.PreferencesAsync(actor, token), token);
                if (!Live(token))
                {
                    return;
                }
                _preferences = ValidPreferences(preferences);
            }
            if (failures.Count > 0)
            {
                Notice(AppText.Get("web.home.layout.partlyFailed", "failures", string.Join(", ", failures)), true);
            }
            else if (!IsError)
            {
                Notice(AppText.Get(attempted ? "web.home.layout.imported" : "web.home.layout.nothingApplies"));
            }
        });
    }
}
