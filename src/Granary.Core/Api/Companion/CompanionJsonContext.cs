using System.Text.Json.Serialization;

namespace Granary.Core.Api.Companion;

/// <summary>The wire format of <see cref="WatchCompanionApi"/>: snake_case members, nulls left out on write, unknown members ignored on read.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(CompanionCapability))]
[JsonSerializable(typeof(DialogueLines))]
[JsonSerializable(typeof(CompanionRead))]
[JsonSerializable(typeof(RecapSection))]
[JsonSerializable(typeof(EarlierEpisodesPage))]
[JsonSerializable(typeof(RecapRequest))]
[JsonSerializable(typeof(AskRequest))]
[JsonSerializable(typeof(AskResponse))]
internal sealed partial class CompanionJsonContext : JsonSerializerContext;
