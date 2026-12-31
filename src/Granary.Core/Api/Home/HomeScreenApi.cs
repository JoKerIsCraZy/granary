using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Settings;

namespace Granary.Core.Api.Home;

/// <summary>The signed-in viewer's page overrides. Editing a server row changes only this profile.</summary>
public sealed class HomeScreenApi(SiloHttp http)
{
    private readonly SettingsApi _settings = new(http);
    private const string Root = "api/v2/profile/sections";
    private const string Live = "api/v2/tv/home-rows";
    public const string HideWatched = "home.hide_watched_items";
    public const string NextUp = "ui.next_up_mode";
    public const string NewFirst = "ui.next_up_new_releases_first";
    private static readonly string[] PreferenceKeys = [HideWatched, NextUp, NewFirst];
    private static HomeScreenJson Json => HomeScreenJson.Default;
    private static string Target(string? library) => new QueryBuilder().Add("scope", library is null ? "home" : "library")
        .Add("library_id", library).ToString();
    private static string Segment(string value) => string.IsNullOrWhiteSpace(value) || value is "." or ".."
        ? throw new JsonException() : Uri.EscapeDataString(value);

    private Task<T> Read<T>(HomeViewer actor, string path, JsonTypeInfo<T> type, CancellationToken ct) =>
        http.GetAsAccountProfileAsync(actor.Server, path, actor.Account, actor.Profile, type, ct);

    internal Task<LibraryCollection> LibrariesAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, "api/v2/user/libraries", SiloJsonContext.Default.LibraryCollection, ct);

    internal Task<HomeFlags> FlagsAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, Root + "/flags", Json.HomeFlags, ct);

    internal Task<HomeCapabilities> CapabilitiesAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, "api/v2/home/capabilities", Json.HomeCapabilities, ct);

    internal Task<EffectiveSettings> PreferencesAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, "api/v2/settings/values/effective" + new QueryBuilder().AddEach("keys", PreferenceKeys), SiloJsonContext.Default.EffectiveSettings, ct);

    internal Task SetAsync(HomeViewer a, string key, string? value, CancellationToken ct)
    {
        const string scope = SettingScopes.Profile;
        if (!PreferenceKeys.Contains(key))
        {
            throw new ArgumentOutOfRangeException(nameof(key));
        }
        if (value is null)
        {
            return _settings.ClearValueAsAccountProfileAsync(a.Server, key, scope, a.Account, a.Profile, ct);
        }
        JsonElement setting = key == NextUp ? JsonSerializer.SerializeToElement(value, Json.String)
            : JsonSerializer.SerializeToElement(value == "true", Json.Boolean);
        return _settings.SetValueAsAccountProfileAsync(a.Server, key, setting, scope, a.Account, a.Profile, ct);
    }

    internal Task<HomeItems<HomeSection>> SectionsAsync(HomeViewer a, string? library, CancellationToken ct) =>
        Read(a, Root + "/settings" + Target(library), Json.Rows, ct);

    internal Task<HomeItems<RowOverride>> OverridesAsync(HomeViewer a, string? library, CancellationToken ct) =>
        Read(a, Root + Target(library), Json.Overrides, ct);

    internal Task ReplaceAsync(HomeViewer a, string? library, PageWrite body, CancellationToken ct) =>
        http.SendOnceEmptyAsAccountProfileAsync(HttpMethod.Put, a.Server, Root + Target(library), a.Account, a.Profile, ct,
            JsonContent.Create(body, Json.PageWrite));

    internal Task ResetAsync(HomeViewer a, string? library, CancellationToken ct) =>
        http.SendOnceEmptyAsAccountProfileAsync(HttpMethod.Delete, a.Server, Root + Target(library), a.Account, a.Profile, ct);

    internal Task<RecipeCatalog> RecipesAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, "api/v2/sections/recipes", Json.RecipeCatalog, ct);

    internal Task<RecipeChoices> CandidatesAsync(HomeViewer a, string type, CancellationToken ct) =>
        Read(a, "api/v2/sections/recipes/" + Segment(type) + "/candidates", Json.RecipeChoices, ct);

    internal Task<Section> PreviewAsync(HomeViewer a, string? library, string id, CancellationToken ct)
    {
        string page = library is null ? "home" : "library/" + Segment(library);
        return Read(a, "api/v2/" + page + "/sections/" + Segment(id) + "/items?item_limit=12", SiloJsonContext.Default.Section, ct);
    }

    internal Task<TvSupport> TvAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, "api/v2/tv/capabilities", Json.TvSupport, ct);

    internal Task<Versioned<HomeItems<LiveSlot>>> LiveAsync(HomeViewer a, CancellationToken ct) =>
        http.GetVersionedAsAccountProfileAsync(a.Server, Live + "?editing=true", a.Account, a.Profile, Json.LiveRows, ct);

    internal Task ReplaceLiveAsync(HomeViewer a, string version, LiveWrite body, CancellationToken ct) =>
        http.SendIfMatchAsAccountProfileAsync(HttpMethod.Put, a.Server, Live, a.Account, a.Profile, version, body, Json.LiveWrite, ct);

    internal Task ResetLiveAsync(HomeViewer a, CancellationToken ct) =>
        http.SendOnceEmptyAsAccountProfileAsync(HttpMethod.Delete, a.Server, Live, a.Account, a.Profile, ct);

    internal Task<HomeItems<RowSource>> SourcesAsync(HomeViewer a, string kind, string? cursor, CancellationToken ct)
    {
        string resource = kind switch
        {
            "liveCollections" => "tv/collections",
            "groups" => "tv/groups" + new QueryBuilder().Add("limit", 100).Add("cursor", cursor),
            "collections" => "collections",
            "profiles" => "profiles",
            _ => throw new JsonException(),
        };
        return Read(a, "api/v2/" + resource, Json.Sources, ct);
    }

    internal Task<HomeSeasons> SeasonsAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, "api/v2/sections/seasonal-themes", Json.HomeSeasons, ct);

    internal Task<RowLibrarySources> LibraryCollectionsAsync(HomeViewer a, string library, CancellationToken ct) =>
        Read(a, "api/v2/library/" + Segment(library) + "/collections", Json.RowLibrarySources, ct);

    internal Task<CatalogBrowseCollection> SearchAsync(HomeViewer a, string phrase, CancellationToken ct) =>
        Read(a, "api/v2/catalog" + new CatalogQuery { Q = phrase, Limit = 20 }.ToQueryString(),
            SiloJsonContext.Default.CatalogBrowseCollection, ct);

    internal Task<LayoutIdentity> IdentityAsync(HomeViewer a, CancellationToken ct) =>
        Read(a, "api/v2/system/identity", Json.LayoutIdentity, ct);

    internal Task<LayoutBaseline> BaselineAsync(HomeViewer a, string? library, CancellationToken ct) =>
        Read(a, Root + "/baseline" + Target(library), Json.LayoutBaseline, ct);
}
