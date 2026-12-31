using System.Text.RegularExpressions;
using Granary.Core.Api.Images;
using Granary.Core.Api.Profiles;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Profiles;

/// <summary>A preset picture: its id (<c>farm-cow</c>), name and where the server serves it.</summary>
public sealed record ProfileAvatarPreset(string Id, string Label, Uri PreviewUrl)
{
    /// <summary>The letter shown while the picture loads, or when it cannot.</summary>
    public string Initial => Label.Length > 0 ? Label[..1] : "?";

    public override string ToString() => Label;
}

/// <summary>A group of the preset pictures: its id (<c>animals</c>), name and pictures.</summary>
public sealed record ProfileAvatarCategory(string Id, string Label, IReadOnlyList<ProfileAvatarPreset> Presets);

/// <summary>
/// The preset pictures a profile can have, as the web's <c>lib/profile-avatars.ts</c> takes them: the ones the server lists
/// (<see cref="From"/>), else Silo's first forty farm pictures in five categories (<see cref="Bundled"/>), which every
/// server that reports <c>farm_avatars_supported</c> has. Either is sent as <c>preset:farm-&lt;id&gt;</c> (silo-server
/// docs/images-api.md, "Profile avatars").
/// </summary>
public static partial class ProfileAvatarPresets
{
    private const string PresetPrefix = "preset:";

    private static readonly (string Id, string[] Icons)[] Groups =
    [
        ("animals", ["cow", "hen", "pig", "sheep", "horse", "sheepdog", "cat", "duck", "goat", "donkey", "rabbit", "alpaca"]),
        ("farmers", ["bea", "otis", "june", "kit", "dev", "rosa", "max", "malik", "hana", "samir", "lou", "amina", "tala", "luis", "mei", "arun"]),
        ("harvest", ["corn", "pumpkin", "apple", "carrot"]),
        ("buildings", ["barn", "silo", "windmill", "farmhouse"]),
        ("machines", ["tractor", "harvester", "pickup", "loader"]),
    ];

    [GeneratedRegex(@"\Afarm-[a-z0-9]+(?:-[a-z0-9]+)*\z")]
    private static partial Regex PresetId { get; }

    // The whole path: one that goes on after the file's name leads elsewhere.
    [GeneratedRegex(@"\A/api/v2/profile-avatars/(?<id>[a-z0-9-]+)(?:\.[a-z0-9]+)+(?:\?[^#]*)?\z")]
    private static partial Regex SignedPicture { get; }

    /// <summary>
    /// The categories a server's catalog lists, in its order and words. One with anything missing, doubled or served from
    /// elsewhere is not taken in parts: the bundled ones show instead, as the web's <c>avatarCategories</c>.
    /// </summary>
    public static IReadOnlyList<ProfileAvatarCategory> From(AvatarCatalog catalog, Uri serverBase)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var categoryIds = new HashSet<string>(StringComparer.Ordinal);
        var presetIds = new HashSet<string>(StringComparer.Ordinal);
        List<ProfileAvatarCategory> categories = [];
        foreach (var category in catalog.Categories ?? [])
        {
            if (category is not { Id: { } id, Label: { } label, Presets: { Count: > 0 } listed } || string.IsNullOrWhiteSpace(id)
                || string.IsNullOrWhiteSpace(label) || !categoryIds.Add(id))
            {
                return Bundled(serverBase);
            }
            List<ProfileAvatarPreset> presets = [];
            foreach (var preset in listed)
            {
                if (preset is not { Id: { } presetId, Label: { } name } || string.IsNullOrWhiteSpace(name) || !PresetId.IsMatch(presetId)
                    || preset.Url != PublicPath(presetId) || !presetIds.Add(presetId)
                    || ArtworkUrl.Resolve(serverBase, PicturePath(preset, presetId)) is not { } picture)
                {
                    return Bundled(serverBase);
                }
                presets.Add(new ProfileAvatarPreset(presetId, name, picture));
            }
            categories.Add(new ProfileAvatarCategory(id, label, presets));
        }
        return categories.Count > 0 ? categories : Bundled(serverBase);
    }

    // The signed link; a server without one has only the public path, and any other address is not followed.
    private static string PicturePath(AvatarCatalogPreset preset, string id) =>
        preset.ImageUrl is { } signed && SignedPicture.Match(signed) is { Success: true } match && match.Groups["id"].Value == id ? signed : PublicPath(id);

    private static string PublicPath(string id) => $"/profile-avatars/{id}.png";

    /// <summary>
    /// The first forty pictures by category, for a server from before the catalog, drawn from under the server's base path as
    /// its <c>avatar_url</c> is.
    /// </summary>
    public static IReadOnlyList<ProfileAvatarCategory> Bundled(Uri serverBase) =>
    [
        .. Groups.Select(group => new ProfileAvatarCategory(group.Id, AppText.Get($"profiles.farm.{group.Id}"),
        [
            .. group.Icons.Select(icon => new ProfileAvatarPreset($"farm-{icon}", AppText.Get($"profiles.farm.{icon}"),
                ArtworkUrl.Resolve(serverBase, PublicPath($"farm-{icon}"))!)),
        ])),
    ];

    /// <summary>
    /// The preset a stored avatar names (<c>preset:farm-cow</c>), or null when it names none of
    /// <paramref name="categories"/>, as the web's <c>parseProfileAvatarPresetRef</c>.
    /// </summary>
    public static ProfileAvatarPreset? Resolve(string? avatar, IReadOnlyList<ProfileAvatarCategory> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        string? id = avatar is not null && avatar.StartsWith(PresetPrefix, StringComparison.Ordinal) ? avatar[PresetPrefix.Length..] : avatar;
        return categories.SelectMany(category => category.Presets).FirstOrDefault(preset => preset.Id == id);
    }

    /// <summary>What a preset is sent as (<c>preset:&lt;id&gt;</c>).</summary>
    public static string Reference(string presetId) => PresetPrefix + presetId;
}
