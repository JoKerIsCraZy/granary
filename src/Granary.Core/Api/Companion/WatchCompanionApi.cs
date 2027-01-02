using System.Globalization;
using System.Net.Http.Json;

namespace Granary.Core.Api.Companion;

/// <summary>
/// Silo's Watch Companion (docs/api-contract.md, 9.10): the last lines said, the recaps and a question about the story. The
/// reads start no work. A recap's and a question's POST can cost the server's AI provider, so nothing here sends one twice; only
/// the recap's may go out again over the saved address, where the server finds the one it is writing.
/// </summary>
public sealed class WatchCompanionApi(SiloHttp http)
{
    private static readonly CompanionJsonContext Json = CompanionJsonContext.Default;

    internal Task<CompanionCapability> GetCapabilityAsync(CompanionViewer viewer, CancellationToken cancellationToken) =>
        http.GetAsAccountProfileAsync(viewer.Server, "api/v2/capabilities/watch-companion", viewer.AccountId, viewer.ProfileId,
            Json.CompanionCapability, cancellationToken);

    /// <summary>The lines said before <paramref name="at"/>, in <paramref name="language"/> or, for null, the profile's subtitle language.</summary>
    internal Task<DialogueLines> GetLinesAsync(CompanionViewer viewer, CompanionFile file, int at, string? language,
        CancellationToken cancellationToken)
    {
        string path = $"{Root(file)}/dialogue/lines?file_id={Uri.EscapeDataString(file.FileId)}&at={Text(at)}"
            + (language is null ? "" : $"&language={Uri.EscapeDataString(language)}");
        return http.GetAsAccountProfileAsync(viewer.Server, path, viewer.AccountId, viewer.ProfileId, Json.DialogueLines, cancellationToken);
    }

    /// <summary>Where the recaps stand; last season's bullets and "So far" come only when asked for.</summary>
    internal Task<CompanionRead> GetRecapsAsync(CompanionViewer viewer, CompanionFile file, RecapQuery query, CancellationToken cancellationToken)
    {
        string path = $"{Root(file)}/companion?file_id={Uri.EscapeDataString(file.FileId)}"
            + (query.OpensLastSeason ? "&open=last_season" : "")
            + (query.At is { } at ? $"&at={Text(at)}" : "")
            + $"&app_language={Uri.EscapeDataString(query.AppLanguage)}"
            + (query.IsOriginal ? "&original=true" : "");
        return http.GetAsAccountProfileAsync(viewer.Server, path, viewer.AccountId, viewer.ProfileId, Json.CompanionRead, cancellationToken);
    }

    /// <summary>A page of the episodes before the recap's window.</summary>
    internal Task<EarlierEpisodesPage> GetEarlierAsync(CompanionViewer viewer, CompanionFile file, string? cursor, CancellationToken cancellationToken)
    {
        string path = $"{Root(file)}/companion/earlier?file_id={Uri.EscapeDataString(file.FileId)}"
            + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}");
        return http.GetAsAccountProfileAsync(viewer.Server, path, viewer.AccountId, viewer.ProfileId, Json.EarlierEpisodesPage, cancellationToken);
    }

    /// <summary>Has the server write a recap, or translate one it has; a stored one answers at once.</summary>
    internal Task<RecapSection> RequestRecapAsync(CompanionViewer viewer, string contentId, RecapRequest request, CancellationToken cancellationToken) =>
        http.SendAsAccountProfileAsync(HttpMethod.Post, viewer.Server, $"{Root(contentId)}/companion/recaps", viewer.AccountId, viewer.ProfileId,
            request, Json.RecapRequest, Json.RecapSection, cancellationToken);

    /// <summary>Each time it is received costs an answer, so a question whose connection broke off is not sent again.</summary>
    internal Task<AskResponse> AskAsync(CompanionViewer viewer, string contentId, AskRequest request, CancellationToken cancellationToken) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Post, viewer.Server, $"{Root(contentId)}/companion/ask", viewer.AccountId, viewer.ProfileId,
            Json.AskResponse, cancellationToken, JsonContent.Create(request, Json.AskRequest));

    private static string Root(CompanionFile file) => Root(file.ContentId);

    private static string Root(string contentId) => "api/v2/watch/" + SiloHttp.PathSegment(contentId, nameof(contentId));

    private static string Text(int seconds) => seconds.ToString(CultureInfo.InvariantCulture);
}

/// <summary>What a read of the recaps asks for.</summary>
/// <param name="At">The paused point, in whole seconds: the read then holds "So far" for it.</param>
/// <param name="IsOriginal">Every recap as written, with no translation.</param>
internal sealed record RecapQuery(string AppLanguage, bool OpensLastSeason = false, int? At = null, bool IsOriginal = false);
