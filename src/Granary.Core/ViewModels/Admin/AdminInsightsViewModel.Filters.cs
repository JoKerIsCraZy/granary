using Granary.Core.Api.Admin;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class AdminInsightsViewModel
{
    private static readonly string[] GroupKeys = ["client", "platform", "device", "play_method", "adaptation_reason"];
    private static readonly string[] MethodKeys = ["", "direct", "remux", "transcode"];

    // The closed set in the web's adminActivityReasons.ts. New server codes can be displayed but not sent as filters.
    private readonly (string Code, string Label)[] _reasons =
    [
        ("", AppText.Get("web.admin.insights.problems.filter.allReasons")),
        ("video_codec_unsupported", AppText.Get("web.admin.activity.reason.videoCodecUnsupported.label")),
        ("video_capability_unconfirmed", AppText.Get("web.admin.activity.reason.videoCapabilityUnconfirmed.label")),
        ("dynamic_range_unsupported", AppText.Get("web.admin.activity.reason.dynamicRangeUnsupported.label")),
        ("resolution_limit", AppText.Get("web.admin.activity.reason.resolutionLimit.label")),
        ("bandwidth_limit", AppText.Get("web.admin.activity.reason.bandwidthLimit.label")),
        ("buffering", AppText.Get("web.admin.activity.reason.buffering.label")),
        ("bandwidth_cap", AppText.Get("web.admin.activity.reason.bandwidthCap.label")),
        ("server_bitrate_limit", AppText.Get("web.admin.activity.reason.serverBitrateLimit.label")),
        ("quality_selected", AppText.Get("web.admin.activity.reason.qualitySelected.label")),
        ("subtitle_burn_in", AppText.Get("web.admin.activity.reason.subtitleBurnIn.label")),
        ("direct_play_failed", AppText.Get("web.admin.activity.reason.directPlayFailed.label")),
        ("audio_codec_unsupported", AppText.Get("web.admin.activity.reason.audioCodecUnsupported.label")),
        ("audio_channels_unsupported", AppText.Get("web.admin.activity.reason.audioChannelsUnsupported.label")),
        ("device_workaround", AppText.Get("web.admin.activity.reason.deviceWorkaround.label")),
        ("audio_track_selection", AppText.Get("web.admin.activity.reason.audioTrackSelection.label")),
        ("container_unsupported", AppText.Get("web.admin.activity.reason.containerUnsupported.label")),
        ("subtitle_unsupported", AppText.Get("web.admin.activity.reason.subtitleUnsupported.label")),
    ];

    public IReadOnlyList<string> GroupLabels { get; } =
    [
        AppText.Get("web.admin.insights.problems.groupBy.client"),
        AppText.Get("web.admin.devices.groupBy.platform"),
        AppText.Get("web.admin.insights.problems.groupBy.device"),
        AppText.Get("web.admin.insights.problems.groupBy.playMethod"),
        AppText.Get("web.admin.insights.problems.groupBy.adaptationReason"),
    ];

    public IReadOnlyList<string> MethodLabels { get; } = [AppText.Get("web.admin.history.filter.allMethods"), .. MethodKeys.Skip(1).Select(AdminPlayMethod.Label)];

    public IReadOnlyList<string> ReasonLabels => [.. _reasons.Select(r => r.Label)];

    public bool HasPreferences => GroupIndex != 0 || MethodIndex != 0 || ReasonIndex != 0 ||
        _options.Client is not null || _options.Platform is not null || _options.Device is not null ||
        ProblemsPage.Kind is not null || RefusalsPage.Kind is not null ||
        GroupsPage.SizeIndex != 0 || ProblemsPage.SizeIndex != 0 || RefusalsPage.SizeIndex != 0;

    public int GroupIndex => _options.Group;

    public string GroupHeading => GroupLabels[GroupIndex];

    public int MethodIndex => _options.Method;

    public int ReasonIndex => _options.Reason;

    public ProblemPage GroupsPage => _options.Groups;

    public ProblemPage ProblemsPage => _options.Problems;

    public ProblemPage RefusalsPage => _options.Refusals;

    public Task SelectGroupAsync(int index) => index >= 0 && index < GroupKeys.Length
        ? ScopeAsync(_options with { Group = index }) : Task.CompletedTask;

    public Task SelectMethodAsync(int index) => index >= 0 && index < MethodKeys.Length
        ? ScopeAsync(_options with { Method = index }) : Task.CompletedTask;

    public Task SelectReasonAsync(int index) => index >= 0 && index < _reasons.Length
        ? ScopeAsync(_options with { Reason = index }) : Task.CompletedTask;

    public Task ApplyGroupAsync(ProblemGroupRow row) => row.CanFilter && Groups.Contains(row)
        ? ScopeAsync(WithGroup(GroupKeys[GroupIndex], row.Key)) : Task.CompletedTask;

    public Task RemoveChipAsync(ProblemChip chip) => ScopeAsync(WithGroup(chip.Field, null));

    public Task ChangePageAsync(ProblemList list, int direction) => PageAsync(_options.Page(list).Move(direction));

    public Task ResizeAsync(ProblemList list, int index) => PageAsync(_options.Page(list).Resize(index));

    public Task FilterKindAsync(ProblemList list, string? kind)
    {
        bool valid = list switch
        {
            ProblemList.Problems => ProblemChart.Available && (kind is null or "problems" || ProblemChart.SessionKinds.Contains(kind)),
            ProblemList.Refusals => RefusalChart.Available && (kind is null || ProblemChart.RefusalKinds.Contains(kind)),
            _ => false,
        };
        return valid ? PageAsync(_options.Page(list).First() with { Kind = kind }) : Task.CompletedTask;
    }

    private Task PageAsync(ProblemPage? page) => page is null || IsLoading || !HasReport
        ? Task.CompletedTask : ReadAsync(_options.With(page));

    private Task ScopeAsync(ProblemOptions selected) => IsLoading || !HasReport || selected == _options
        ? Task.CompletedTask : ReadAsync(selected.First());

    private ProblemOptions WithGroup(string key, string? value)
    {
        int method = value is null ? 0 : Array.IndexOf(MethodKeys, value);
        int reason = ReasonIndexOf(value);
        return key switch
        {
            "client" => _options with { Client = value },
            "platform" => _options with { Platform = value },
            "device" => _options with { Device = value },
            "play_method" when method > 0 => _options with { Method = method },
            "adaptation_reason" when reason > 0 => _options with { Reason = reason },
            _ => _options,
        };
    }

    private int ReasonIndexOf(string? code) => Array.FindIndex(_reasons, reason => reason.Code == code);

    private string ReasonLabel(string code) => _reasons.FirstOrDefault(reason => reason.Code == code).Label ?? code;

    private ProblemGroupRow GroupOf(AdminProblemGroup group)
    {
        string key = group.Key ?? "";
        string label = (GroupKeys[GroupIndex], key) switch
        {
            ("play_method" or "adaptation_reason", "unknown") => AppText.Get("web.admin.insights.problems.group.unknown"),
            ("play_method", _) => AdminPlayMethod.Label(key),
            ("adaptation_reason", "none") => AppText.Get("web.admin.insights.problems.group.noConversion"),
            ("adaptation_reason", _) => ReasonLabel(key),
            _ => AdminInsightRow.DisplayName(key),
        };
        string buffering = AdminText.Count(group.HeavyBuffering);
        if (group.UnverifiedWebSessions > 0)
        {
            buffering += " " + AppText.Get("web.admin.insights.problems.group.unverified", ("count", AdminText.Count(group.UnverifiedWebSessions)));
        }
        bool canFilter = !string.IsNullOrWhiteSpace(key) && WithGroup(GroupKeys[GroupIndex], key) != _options;
        return new(key, label, canFilter, AdminText.Count(group.Sessions),
            AdminText.Count(group.PicturedSessions), AdminText.Count(group.FailedStarts), AdminText.Count(group.EndedBeforePicture),
            buffering, AdminText.Count(group.RefusedStarts));
    }

    private IReadOnlyList<ProblemChip> ActiveChips()
    {
        List<ProblemChip> chips = [];
        if (_options.Client is { } client)
        {
            chips.Add(new("client", AppText.Get("web.admin.history.filter.activeChip.client", ("value", AdminInsightRow.DisplayName(client)))));
        }
        if (_options.Platform is { } platform)
        {
            chips.Add(new("platform", AppText.Get("web.admin.history.filter.activeChip.platform", ("value", AdminInsightRow.DisplayName(platform)))));
        }
        if (_options.Device is { } device)
        {
            chips.Add(new("device", AppText.Get("web.admin.insights.problems.chip.device", ("value", AdminInsightRow.DisplayName(device)))));
        }
        return chips;
    }

    private QueryBuilder Query(InsightFilters filters, ProblemOptions options, bool refresh)
    {
        var query = filters.Query(refresh).Add("group_by", GroupKeys[options.Group])
            .Add("client_name", options.Client).Add("device_platform", options.Platform).Add("device_model", options.Device)
            .Add("play_method", MethodKeys[options.Method]).Add("adaptation_reason", _reasons[options.Reason].Code);
        if (_paged)
        {
            query.AddFlag("include_total", true).Add("problem_kind", options.Problems.Kind).Add("refusal_kind", options.Refusals.Kind);
            options.Groups.Include(query, "groups");
            options.Problems.Include(query, "problems");
            options.Refusals.Include(query, "refusals");
        }
        return query;
    }

    private void NotifyChoices()
    {
        OnPropertyChanged(nameof(HasPreferences));
        OnPropertyChanged(nameof(GroupIndex));
        OnPropertyChanged(nameof(GroupHeading));
        OnPropertyChanged(nameof(MethodIndex));
        OnPropertyChanged(nameof(ReasonIndex));
        OnPropertyChanged(nameof(GroupsPage));
        OnPropertyChanged(nameof(ProblemsPage));
        OnPropertyChanged(nameof(RefusalsPage));
    }
}
