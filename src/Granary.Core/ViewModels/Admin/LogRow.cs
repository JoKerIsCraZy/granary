using System.Globalization;
using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>How pages/AdminLogs.tsx reads structured application fields and audit transitions.</summary>
public sealed record LogRow(ServerLog Entry)
{
    private const string Missing = "-";

    public string Id => Entry.Id;
    public string Time => Entry.Timestamp is { } value ? DateText.DateTime(value.LocalDateTime) : Missing;
    public string Level => Entry.Level is "info" or "warn" or "error" or "debug" ? AppText.Get($"web.admin.logs.level.{Entry.Level}") : Entry.Level ?? Missing;
    public string Component => Entry.Component ?? Missing;
    public string Message => Entry.Message ?? Missing;
    public string Status => Entry.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? Field("status");
    public string Duration => (Entry.DurationMs?.ToString(CultureInfo.InvariantCulture) ?? Field("duration_ms")) is { } value && value != Missing
        ? AppText.Get("web.admin.logs.durationMs", "value", value) : Missing;
    public string User => Entry.UserId ?? Missing;
    public string Request => Entry.RequestId ?? Missing;
    public string Session => Entry.SessionId ?? Field("session_id");
    public string Playback => Entry.PlaybackSessionId ?? Field("playback_session_id");
    public string Node => Entry.NodeId ?? Missing;
    public string Method => Entry.Method ?? Field("method");
    public string Path => Entry.Path ?? Field("path");
    public string Client => (Entry.ClientIp ?? Field("client_ip")).Split('/')[0];
    public string Attributes => Entry.Attrs.ValueKind == JsonValueKind.Object
        ? JsonSerializer.Serialize(Entry.Attrs, ServerLogsJsonContext.Default.JsonElement) : Missing;
    public string Action => Entry.Action ?? AppText.Get("web.admin.logs.audit.httpRequest");
    public string Actor => Entry.ImpersonatorUserId is { } impersonator ?
        AppText.Get("web.admin.logs.audit.impersonatedActor", ("impersonator", impersonator), ("user", User)) :
        Entry.UserId is null ? Missing : AppText.Get("web.admin.logs.audit.actor", "user", User);
    public string Target => Entry.TargetType is { } target ?
        AppText.Get("web.admin.logs.audit.target", ("type", target == "api_key" ? AppText.Get("web.admin.logs.audit.targetApiKey") : target.Replace('_', ' ')),
            ("id", Entry.TargetId ?? Missing)) : Missing;
    public string Changes => string.Join("\n", (Entry.Changes ?? []).Where(c => c is not null && !string.IsNullOrEmpty(c.Field)).Select(change =>
        string.Concat(AppText.Runs("web.admin.logs.audit.change", ("field", change.Field.Replace('_', ' ')), ("summary", Summary(change))).Select(r => r.Text))));
    public string ShortSession => Short(Session);
    public string ShortPlayback => Short(Playback);
    public string ShortRequest => Short(Request);
    public string Label => string.Join(" · ", Time, Level, Component, Message);

    public static string Short(string id) => id.Length > 12 ? id[..8] + "..." + id[^4..] : id;

    private string Field(string key) => Entry.Attrs.ValueKind == JsonValueKind.Object && Entry.Attrs.TryGetProperty(key, out var value)
        && value.ValueKind is JsonValueKind.String or JsonValueKind.Number && !string.IsNullOrEmpty(value.ToString()) ? value.ToString() : Missing;

    private static string Word(string key) => AppText.Get($"web.admin.logs.auditValue.{key}");

    private string Summary(AuditChange change)
    {
        if (change is { Before: null, After: null })
        {
            return Word("changed");
        }
        bool pin = Entry.TargetType == "profile" && change.Field == "pin";
        if (pin && change.Before is not null && change.After is not null)
        {
            return Word(change.Before == change.After ? "changed" : change.After == "true" ? "pinSet" : "pinCleared");
        }
        return AppText.Get("web.admin.logs.auditValue.transition", ("before", Value(change.Before)), ("after", Value(change.After)));

        string Value(string? text)
        {
            if (text is null)
            {
                return Word("absent");
            }
            if (pin)
            {
                return Word(text == "true" ? "pinSet" : "pinNotSet");
            }
            try
            {
                using var document = JsonDocument.Parse(text);
                var value = document.RootElement;
                return value.ValueKind switch
                {
                    JsonValueKind.Null when change.Field == "access_group_id" => Word("none"),
                    JsonValueKind.Null when Entry.TargetType == "access_group" => Word(change.Field switch
                    {
                        "library_ids" => "allLibraries",
                        "allowed_permissions" => "allAssignable",
                        _ => "unset",
                    }),
                    JsonValueKind.Null => Word("inherit"),
                    JsonValueKind.Array when value.GetArrayLength() == 0 => Word(change.Field == "scopes" ? "fullAccess" : "none"),
                    JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(item => item.ToString())),
                    JsonValueKind.String => value.GetString() ?? Missing,
                    _ => value.GetRawText(),
                };
            }
            catch (JsonException)
            {
                return text;
            }
        }
    }
}
