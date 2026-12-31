using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Granary.Core.Api.Ebooks;

/// <summary>The reader keeps the same account and profile for the book, settings, notes and every save.</summary>
internal sealed record EbookViewer(Uri Server, string AccountId, string ProfileId, string ContentId);

internal sealed record EbookCapability(bool Allowed, string State, bool OrderedProgress, bool ReaderFiles, bool GuardedConfig,
    bool GuardedAnnotations, bool KindleConversion, string[]? SourceFormats, string? ServedFormat, string? Header, string? HeaderFailedValue);

internal sealed record EbookProgress(string ContentId, string FileId, string? Location, double Progress, DateTimeOffset UpdatedAt);
internal sealed record EbookPosition(EbookProgress? Progress);
internal sealed record EbookMove(string FileId, string Location, double Progress, DateTimeOffset UpdatedAt);
internal sealed record EbookConfig(string ContentId, JsonObject Config);
internal sealed record SaveEbookConfig(JsonObject Config);
internal sealed record EbookContinuation(bool HasMore, string? NextCursor);
internal sealed record EbookNotes(IReadOnlyList<EbookNote> Items, EbookContinuation? Page);

public sealed record EbookNote(string Id, string ContentId, string Kind, string? Location, string? Note, string? SelectedText,
    string? CfiRange, string? Color, string? Style, string? Etag, JsonObject? Metadata)
{
    public bool CanEdit => !string.IsNullOrWhiteSpace(Etag);
}

internal sealed record AddEbookNote(string Id, string Kind, string Location, string? Note, string? SelectedText, string? Style,
    string? Color, JsonObject Metadata, string? CfiRange = null);

internal sealed record EditEbookNote(string Note);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EbookCapability))]
[JsonSerializable(typeof(EbookPosition))]
[JsonSerializable(typeof(EbookMove))]
[JsonSerializable(typeof(EbookConfig))]
[JsonSerializable(typeof(SaveEbookConfig))]
[JsonSerializable(typeof(EbookNotes))]
[JsonSerializable(typeof(EbookNote))]
[JsonSerializable(typeof(AddEbookNote))]
[JsonSerializable(typeof(EditEbookNote))]
internal sealed partial class EbookJson : JsonSerializerContext;
