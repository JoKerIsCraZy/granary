using System.Buffers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Granary.Core.Api.Catalog;
using Granary.Core.Reader;

namespace Granary.Core.Api.Ebooks;

/// <summary>The signed-in reader uses the v2 routes under the original server base. No URL contains a credential.</summary>
public sealed class EbookApi(SiloHttp http, TimeProvider clock)
{
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);
    internal const int MaximumBytes = 512 * 1024 * 1024;
    private static EbookJson Json => EbookJson.Default;
    private static string Segment(string id) => string.IsNullOrWhiteSpace(id) || id is "." or ".." ? throw new JsonException() : Uri.EscapeDataString(id);
    private static string Root(EbookViewer viewer) => "api/v2/ebooks/" + Segment(viewer.ContentId) + "/";

    internal Task<EbookCapability> CapabilityAsync(EbookViewer v, CancellationToken ct) =>
        http.GetAsAccountProfileAsync(v.Server, "api/v2/capabilities/ebooks", v.AccountId, v.ProfileId, Json.EbookCapability, ct);

    internal Task<EbookPosition> PositionAsync(EbookViewer v, CancellationToken ct) =>
        http.GetAsAccountProfileAsync(v.Server, Root(v) + "progress", v.AccountId, v.ProfileId, Json.EbookPosition, ct);

    internal Task<EbookPosition> MoveAsync(EbookViewer v, EbookMove move, CancellationToken ct) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Put, v.Server, Root(v) + "progress", v.AccountId, v.ProfileId,
            Json.EbookPosition, ct, JsonContent.Create(move, Json.EbookMove));

    internal Task<Versioned<EbookConfig>> ConfigAsync(EbookViewer v, CancellationToken ct) =>
        http.GetVersionedAsAccountProfileAsync(v.Server, Root(v) + "reader-config", v.AccountId, v.ProfileId, Json.EbookConfig, ct);

    internal Task<Versioned<EbookConfig>> SaveAsync(EbookViewer v, JsonObject config, string tag, CancellationToken ct) =>
        http.SendOnceVersionedAsAccountProfileAsync(HttpMethod.Put, v.Server, Root(v) + "reader-config", v.AccountId, v.ProfileId,
            tag, JsonContent.Create(new SaveEbookConfig(config), Json.SaveEbookConfig), Json.EbookConfig, ct);

    internal async Task<IReadOnlyList<EbookNote>> NotesAsync(EbookViewer v, CancellationToken ct)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<EbookNote>();
        string? cursor = null;
        do
        {
            var path = Root(v) + "annotations" + new QueryBuilder().Add("limit", 50).Add("cursor", cursor);
            var page = await http.GetAsAccountProfileAsync(v.Server, path, v.AccountId, v.ProfileId, Json.EbookNotes, ct).ConfigureAwait(false);
            foreach (var row in page.Items ?? [])
            {
                if (row is not null && row.ContentId == v.ContentId && !string.IsNullOrWhiteSpace(row.Id) && ids.Add(row.Id))
                {
                    rows.Add(row);
                }
            }
            if (page.Page?.HasMore != true)
            {
                break;
            }
            cursor = page.Page.NextCursor;
            if (string.IsNullOrWhiteSpace(cursor) || !cursors.Add(cursor) || cursors.Count > 1000)
            {
                throw new JsonException();
            }
        }
        while (true);
        return rows;
    }

    internal Task<EbookNote> AddAsync(EbookViewer v, AddEbookNote note, CancellationToken ct) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Post, v.Server, Root(v) + "annotations", v.AccountId, v.ProfileId,
            Json.EbookNote, ct, JsonContent.Create(note, Json.AddEbookNote));

    internal Task<EbookNote> EditAsync(EbookViewer v, EbookNote note, string text, CancellationToken ct) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Patch, v.Server, Root(v) + "annotations/" + Segment(note.Id), v.AccountId,
            v.ProfileId, Json.EbookNote, ct, JsonContent.Create(new EditEbookNote(text), Json.EditEbookNote), note.Etag ?? throw new JsonException());

    internal Task DeleteAsync(EbookViewer v, EbookNote note, CancellationToken ct) =>
        http.DeleteOnceAsAccountProfileAsync(v.Server, Root(v) + "annotations/" + Segment(note.Id), v.AccountId, v.ProfileId,
            ct, note.Etag ?? throw new JsonException());

    internal async Task<ReaderBook> OpenAsync(EbookViewer v, EbookCapability capability, ReaderFile file, CancellationToken ct)
    {
        if (!capability.Allowed || capability.State != "available" || !capability.ReaderFiles ||
            (file.NeedsConversion && (!capability.KindleConversion || capability.ServedFormat != "epub" ||
            capability.SourceFormats?.Contains(file.Format, StringComparer.OrdinalIgnoreCase) != true)))
        {
            throw new InvalidDataException();
        }

        string path = Root(v) + "files/" + Segment(file.Id) + "/read";
        using var response = await http.OpenAsAccountProfileAsync(v.Server, path, v.AccountId, v.ProfileId, null, null, ct).ConfigureAwait(false);
        await SiloHttp.EnsureSuccessAsync(response, ct).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK ||
            (file.NeedsConversion && !string.IsNullOrEmpty(capability.Header) && response.Headers.TryGetValues(capability.Header, out var values) &&
             values.Contains(capability.HeaderFailedValue ?? "failed", StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException();
        }

        long? length = response.Content.Headers.ContentLength;
        if (length == 0)
        {
            throw new ReaderFileException(tooLarge: false);
        }
        if (length > MaximumBytes)
        {
            throw new ReaderFileException(tooLarge: true);
        }
        byte[] bytes;
        using (var stall = new CancellationTokenSource(StallTimeout, clock))
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, stall.Token))
        {
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
                bytes = await ReadFileAsync(stream, length, stall, linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stall.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                throw new HttpRequestException(HttpRequestError.ResponseEnded, "The book stopped arriving.");
            }
        }
        return await Task.Run(() => ReaderBook.Open(file.NeedsConversion ? "epub" : file.Format, bytes, ct), ct).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadFileAsync(Stream stream, long? length, CancellationTokenSource stall, CancellationToken ct)
    {
        // Count the streamed bytes too. A proxy can omit Content-Length or return a different representation.
        using var copy = new MemoryStream((int)Math.Min(length ?? 0, 4 * 1024 * 1024));
        byte[] chunk = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = await stream.ReadAsync(chunk.AsMemory(), ct).ConfigureAwait(false)) != 0)
            {
                if (copy.Length + read > MaximumBytes)
                {
                    throw new ReaderFileException(tooLarge: true);
                }
                stall.CancelAfter(StallTimeout);
                copy.Write(chunk, 0, read);
            }
            if (copy.Length == 0)
            {
                throw new ReaderFileException(tooLarge: false);
            }
            if (length is not null && length != copy.Length)
            {
                throw new InvalidDataException();
            }
            return copy.Length == copy.Capacity ? copy.GetBuffer() : copy.ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk, clearArray: true);
        }
    }
}

internal sealed class ReaderFileException(bool tooLarge) : IOException
{
    public bool TooLarge { get; } = tooLarge;
}
