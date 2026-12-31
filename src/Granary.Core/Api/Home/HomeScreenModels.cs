using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.Api.Home;

internal sealed record HomeViewer(Uri Server, string Account, string Profile);
internal sealed record HomeFlags(bool AllowProfileCustomSections, bool ScopedOverrideReplace, bool HomeLayoutBaseline);
internal sealed record HomeCapabilities(bool Allowed, string State, bool CollectionRows, int RowItemLimitMax);
internal sealed record HomeItems<T>(IReadOnlyList<T> Items, PageInfo? Page);

/// <summary>The page as the profile sees it, including hidden rows. An On Now slot keeps its own server identity.</summary>
public sealed record HomeSection
{
    public string Id { get; init => field = value ?? ""; } = "";
    public string Title { get; init => field = value ?? ""; } = "";
    public string? TitleKey { get; init; }
    public Dictionary<string, string>? TitleArgs { get; init; }
    public string DefaultTitle { get; init => field = value ?? ""; } = "";
    public string? DefaultTitleKey { get; init; }
    public Dictionary<string, string>? DefaultTitleArgs { get; init; }
    public string SectionType { get; init => field = value ?? ""; } = "";
    public bool Featured { get; init; }
    public bool IsCustom { get; init; }
    public bool Customized { get; init; }
    public bool Hidden { get; init; }
    public int Position { get; init; }
    public int ItemLimit { get; init; }
    public JsonElement? Config { get; init; }

    internal LiveSlot? Live { get; init; }
    public bool IsLive => Live is not null;
    public bool Editable => !IsLive || IsCustom;
    public bool CanBeHero => !IsLive && SectionType != "collection_posters";
    public bool HasRename => !IsCustom && DefaultTitle.Length > 0 && Title != DefaultTitle;
    public bool Available => Live is not { Available: false };
    public string DisplayTitle => AppText.ServerText(TitleKey, TitleArgs, Title);
    public string OriginalTitle => AppText.ServerText(DefaultTitleKey, DefaultTitleArgs, DefaultTitle);
}

/// <summary>Nullable members distinguish following a server default from explicitly choosing false or zero.</summary>
internal sealed record RowOverride
{
    public string? Id { get; init; }
    public string? SectionId { get; init; }
    public int? Position { get; init; }
    public bool? Hidden { get; init; }
    public bool? Removed { get; init; }
    public string? SectionType { get; init; }
    public string? Title { get; init; }
    public bool? Featured { get; init; }
    public int? ItemLimit { get; init; }
    public JsonElement? Config { get; init; }
    public bool? IsUserAdded { get; init; }
    public string? UserSectionType { get; init; }
    public JsonElement? UserConfig { get; init; }
    public string? UserTitle { get; init; }
}

internal sealed record PageWrite(IReadOnlyList<RowOverride> Overrides, string[]? ListedIds = null);
internal sealed record RecipeCatalog(RecipeCategory[] Categories);
internal sealed record RecipeCategory(string Category, RecipeDefinition[] Recipes);
internal sealed record RecipeDefinition(string Type, bool AdminOnly, bool SupportsRotation, bool AvoidDuplicates, RecipeOption[] Presets);
internal sealed record RecipeOption(string Key, string DisplayName, string? DisplayNameKey, string? DescriptionShort,
    string? DescriptionShortKey, JsonElement? DefaultParams, string? Icon);
internal sealed record RecipeChoices(RowChoice[] Candidates);
public sealed record RowChoice(string Value, string DisplayName, string? Subtitle);
public sealed record RowPreset(string Type, string Category, string Key, string Name, string Help, JsonElement? Config,
    bool Rotation, bool AvoidDuplicates);

public sealed record RowEdit(string Title, int ItemLimit, bool Featured, JsonElement? Config);
internal sealed record TvSupport(bool Allowed, string State, bool HomeRows);
internal sealed record LiveSlot(string Id, string Title, string? After, bool Own, bool Hidden, bool Available, string Source,
    string? CollectionId, string? Group, int ItemLimit);
internal sealed record LiveChange(string? Id, bool Own, bool Hidden,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? After,
    string? Title = null, string? Source = null, string? CollectionId = null, string? Group = null, int? ItemLimit = null);
internal sealed record LiveWrite(LiveChange[] Items);
internal sealed record RowSource(string Id, string Name, string? Title, string? CollectionType, bool Hidden);
internal sealed record RowLibrarySources(RowSource[] Collections);
public sealed record HomeSeasons(int MaxCustomHolidays, HomeTheme[] Themes);
public sealed record HomeTheme(string Key, string Name, string When, bool DatesEditable, HomeVibe[] Vibes);
public sealed record HomeVibe(string Key, string Name, string Title, string Description);
internal sealed record LayoutIdentity(string ServerId);
internal sealed record LayoutBaseline(string[] SectionTokens, BaselineEntry[] VisibleSections);
internal sealed record BaselineEntry(string Id, string Token, string Title, string SectionType);
internal sealed record HomeLayoutFile(string Format, int Version, DateTimeOffset ExportedAt, string ServerId,
    LayoutLibrary[] Libraries, bool? HideWatchedItems, LayoutPage[] Pages);
internal sealed record LayoutLibrary(long Id, string Name, string Type);
internal sealed record LayoutPage(string Scope, long? LibraryId, RowOverride[] Overrides, string[]? ServerSectionTokens);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(HomeFlags))]
[JsonSerializable(typeof(HomeCapabilities))]
[JsonSerializable(typeof(HomeItems<HomeSection>), TypeInfoPropertyName = "Rows")]
[JsonSerializable(typeof(HomeItems<RowOverride>), TypeInfoPropertyName = "Overrides")]
[JsonSerializable(typeof(PageWrite))]
[JsonSerializable(typeof(RecipeCatalog))]
[JsonSerializable(typeof(RecipeChoices))]
[JsonSerializable(typeof(TvSupport))]
[JsonSerializable(typeof(HomeItems<LiveSlot>), TypeInfoPropertyName = "LiveRows")]
[JsonSerializable(typeof(LiveWrite))]
[JsonSerializable(typeof(HomeItems<RowSource>), TypeInfoPropertyName = "Sources")]
[JsonSerializable(typeof(RowLibrarySources))]
[JsonSerializable(typeof(HomeSeasons))]
[JsonSerializable(typeof(LayoutIdentity))]
[JsonSerializable(typeof(LayoutBaseline))]
[JsonSerializable(typeof(HomeLayoutFile))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
internal sealed partial class HomeScreenJson : JsonSerializerContext;
