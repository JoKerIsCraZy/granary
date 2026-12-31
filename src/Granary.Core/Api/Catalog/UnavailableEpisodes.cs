using System.Text.Json;

namespace Granary.Core.Api.Catalog;

/// <summary>
/// <c>GET /api/v2/capabilities/unavailable-episodes</c>: whether the server lists a season's episodes without a file and says
/// what can be requested for them. <c>disabled</c> when an administrator turned it off; older servers answer 404.
/// </summary>
public sealed record UnavailableEpisodesCapability
{
    public string State { get; init => field = value ?? ""; } = "";

    public bool IsAvailable => State == "available";
}

/// <summary>
/// <c>GET /api/v2/catalog/items/{id}/request-state</c>: whether the profile can request a season, has it requested already, or
/// neither. It reads the server's own data only, so a season's page may ask on every view.
/// </summary>
public sealed record SeasonRequestState
{
    /// <summary><c>requestable</c>, <c>requested</c> or <c>none</c>.</summary>
    public string State { get; init => field = value ?? ""; } = "";

    public int SeasonNumber { get; init; }

    /// <summary>
    /// With <c>requestable</c>: the body of <c>POST /api/v2/requests</c> that asks for exactly this season. It goes back as the
    /// server gave it, fields Granary does not know included.
    /// </summary>
    public JsonElement? Request { get; init; }

    /// <summary>With <c>requested</c>: this profile asked for it. Null from a server that does not say whose it is.</summary>
    public bool? RequestedByViewer { get; init; }

    /// <summary>With <c>requested</c>: this profile hears when the title arrives.</summary>
    public bool Following { get; init; }

    /// <summary>With <c>requested</c>: the series' TMDB id, which following it takes.</summary>
    public long? TmdbId { get; init; }
}
