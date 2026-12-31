namespace Granary.Core.Api.Profiles;

/// <summary>
/// <c>GET /api/v2/profiles/avatar-catalog</c>: the pictures a profile can pick, by category, in the order to show them and
/// named in the language asked for (docs/api-contract.md, 6.7).
/// </summary>
public sealed record AvatarCatalog
{
    public IReadOnlyList<AvatarCatalogCategory?>? Categories { get; init; }
}

/// <param name="Id">The category's id (<c>animals</c>), the same in every language.</param>
public sealed record AvatarCatalogCategory(string? Id, string? Label, IReadOnlyList<AvatarCatalogPreset?>? Presets);

/// <param name="Id">The picture's id (<c>farm-cow</c>).</param>
/// <param name="Url">The public path of the picture (<c>/profile-avatars/farm-cow.png</c>), which Silo keeps for older apps.</param>
/// <param name="ImageUrl">A signed link to it, for a while; null on a server from before them.</param>
public sealed record AvatarCatalogPreset(string? Id, string? Label, string? Url, string? ImageUrl);
