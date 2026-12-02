using System.Text.Json.Serialization;

namespace Granary.Core.Api.Issues;

/// <summary>The wire format of <see cref="IssuesApi"/>'s models.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(IssueFeatureStatus))]
[JsonSerializable(typeof(IssueReportCreate))]
[JsonSerializable(typeof(IssueReport))]
internal sealed partial class IssuesJsonContext : JsonSerializerContext;
