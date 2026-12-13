using Granary.Core.Api.Images;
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
/// The preset pictures a profile can have, as the web's <c>lib/profile-avatars.ts</c> lists them: Silo's forty farm
/// pictures in five categories, which a server that reports <c>farm_avatars_supported</c> takes as
/// <c>preset:farm-&lt;id&gt;</c> and serves as <c>/profile-avatars/farm-&lt;id&gt;.png</c> (silo-server docs/images-api.md,
/// "Profile avatars").
/// </summary>
public static class ProfileAvatarPresets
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

    /// <summary>The categories with their pictures, drawn from under the server's base path as its <c>avatar_url</c> is.</summary>
    public static IReadOnlyList<ProfileAvatarCategory> Categories(Uri serverBase) =>
    [
        .. Groups.Select(group => new ProfileAvatarCategory(group.Id, AppText.Get($"profiles.farm.{group.Id}"),
        [
            .. group.Icons.Select(icon => new ProfileAvatarPreset($"farm-{icon}", AppText.Get($"profiles.farm.{icon}"),
                ArtworkUrl.Resolve(serverBase, $"/profile-avatars/farm-{icon}.png")!)),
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
