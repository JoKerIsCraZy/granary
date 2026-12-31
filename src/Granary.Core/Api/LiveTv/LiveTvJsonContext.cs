using System.Text.Json.Serialization;

namespace Granary.Core.Api.LiveTv;

/// <summary>The wire format of <see cref="LiveTvApi"/>: snake_case, unknown members ignored.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(TvCapabilities))]
[JsonSerializable(typeof(TvOnNowPage))]
[JsonSerializable(typeof(TvHomeRowList))]
[JsonSerializable(typeof(TvChannelPage))]
[JsonSerializable(typeof(TvGuidePage))]
[JsonSerializable(typeof(TvCollectionList))]
[JsonSerializable(typeof(TvGroupPage))]
[JsonSerializable(typeof(TvProgram))]
[JsonSerializable(typeof(TvTune))]
[JsonSerializable(typeof(TvLiveSessionStart))]
[JsonSerializable(typeof(TvLiveHeartbeat))]
[JsonSerializable(typeof(TvLiveSession))]
internal sealed partial class LiveTvJsonContext : JsonSerializerContext;
