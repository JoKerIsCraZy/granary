using System.Globalization;
using Granary.Core.Api.Images;
using Granary.Core.Api.Profiles;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels;

/// <summary>One tile of the profile picker.</summary>
/// <param name="AvatarUrl">Absolute and presigned: load it without credentials. Null shows <see cref="Initials"/>.</param>
public sealed record ProfileItemViewModel(string Id, string Name, Uri? AvatarUrl, bool HasPin, bool IsPrimary, bool IsChild)
{
    private const int MaximumInitials = 2;

    // avatar_source of a picture the server offers to pick, rather than one uploaded (docs/api-contract.md, 6.1).
    private const string PresetSource = "preset";

    /// <summary>The first letters of the first two words of the name, upper-case.</summary>
    public string Initials => InitialsOf(Name);

    /// <summary>
    /// The letter shown without a picture, as the web's picker and Settings (lib/text.ts, getInitial): the name's first,
    /// upper-case, else "?".
    /// </summary>
    public string Initial => Name.Trim() is { Length: > 0 } name ? StringInfo.GetNextTextElement(name).ToUpperInvariant() : "?";

    /// <summary>What a screen reader announces for the tile: the name, and that it is PIN protected, as the web's picker.</summary>
    public string AccessibleName => HasPin ? AppText.Get("web.profiles.picker.pinProtected", ("name", Name)) : Name;

    /// <summary>
    /// The picture is one of the presets the server offers (<c>avatar_source</c> <c>preset</c>) and comes from where Silo's
    /// clients draw those (<see cref="IsPresetHost"/>): the only picture that may be drawn as SVG
    /// (<see cref="Granary.Core.Artwork.AvatarSvg"/>).
    /// </summary>
    public bool AvatarIsServerPreset { get; init; }

    /// <summary>The picture as an avatar loads it, with whether it may be drawn as SVG; null shows <see cref="Initials"/>.</summary>
    public AvatarImage? Avatar => AvatarUrl is { } url ? new AvatarImage(url, AvatarIsServerPreset) { Owner = Id } : null;

    public static ProfileItemViewModel From(Profile profile, Uri serverBase)
    {
        var avatarUrl = ResolveAvatarUrl(profile.AvatarUrl, serverBase);
        bool isPreset = string.Equals(profile.AvatarSource, PresetSource, StringComparison.Ordinal);
        // A preset is the server's own picture. One from anywhere else is not fetched: an older server's generated presets
        // (dicebear:) came from a third-party service, and Granary asks only the Silo server. Such a profile shows its
        // initials, as it does in Silo's apps. An upload may lie elsewhere (presigned storage) and still shows.
        if (isPreset && avatarUrl is not null && !IsPresetHost(avatarUrl, serverBase))
        {
            avatarUrl = null;
        }
        return new(profile.Id, profile.Name, avatarUrl, profile.HasPin, profile.IsPrimary, profile.IsChild)
        {
            AvatarIsServerPreset = isPreset && avatarUrl is not null,
        };
    }

    /// <summary>
    /// Where a preset picture comes from: the server's own origin (<c>/profile-avatars/farm-&lt;id&gt;.png</c>; an older
    /// server's <c>/profile-avatars/&lt;id&gt;.svg</c>). A preset from any other host is not fetched.
    /// </summary>
    public static bool IsPresetHost(Uri avatarUrl, Uri serverBase)
    {
        ArgumentNullException.ThrowIfNull(avatarUrl);
        ArgumentNullException.ThrowIfNull(serverBase);
        return Uri.Compare(avatarUrl, serverBase, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>Makes <c>avatar_url</c> absolute like every other image member (<see cref="ArtworkUrl.Resolve"/>).</summary>
    internal static Uri? ResolveAvatarUrl(string? avatarUrl, Uri serverBase) => ArtworkUrl.Resolve(serverBase, avatarUrl);

    internal static string InitialsOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "";
        }
        var words = name.Split((char[]?)null, MaximumInitials + 1, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var initials = words.Take(MaximumInitials).Select(word => StringInfo.GetNextTextElement(word));
        return string.Concat(initials).ToUpperInvariant();
    }

    public override string ToString() => AccessibleName;
}
