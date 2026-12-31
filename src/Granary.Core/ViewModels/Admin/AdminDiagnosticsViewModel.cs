using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.IO;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Admin → Client Diagnostics. The draft filters never alter the meaning of the current page's cursor.</summary>
public sealed partial class AdminDiagnosticsViewModel(ISessionManager session, IUiDispatcher dispatcher, AdminDiagnosticsApi api)
    : AdminPageModel(session, dispatcher)
{
    private DiagnosticFilter _applied = new();
    private string? _version;
    private string? _next;
    private string?[] _pages = [null];

    [ObservableProperty]
    public partial IReadOnlyList<DiagnosticRow> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial DiagnosticRow? Selected { get; private set; }

    [ObservableProperty]
    public partial bool UploadsEnabled { get; private set; }

    [ObservableProperty]
    public partial bool CanToggle { get; private set; }

    [ObservableProperty]
    public partial string Retention { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBanner))]
    public partial string Banner { get; private set; } = "";

    [ObservableProperty]
    public partial string Page { get; private set; } = "";

    [ObservableProperty]
    public partial bool HasNext { get; private set; }

    [ObservableProperty]
    public partial bool HasPrevious { get; private set; }

    [ObservableProperty]
    public partial bool Empty { get; private set; }

    [ObservableProperty]
    public partial bool Filtered { get; private set; }

    public bool HasBanner => Banner.Length > 0;
    public string EmptyText => AppText.Get(Filtered ? "web.admin.diagnostics.empty.filtered" : "web.admin.diagnostics.empty.unfiltered");

    protected override void Clear()
    {
        Rows = [];
        Selected = null;
        _applied = new();
        _pages = [null];
        _next = _version = null;
        HasPrevious = HasNext = Filtered = Empty = CanToggle = UploadsEnabled = false;
        Banner = Page = Retention = "";
    }

    protected override async Task ReadAsync(AdminActor actor, CancellationToken token)
    {
        await ReadSwitchAsync(actor, token);
        if (Live(token))
        {
            await LoadAsync(actor, _applied, _pages, token);
        }
    }

    private async Task ReadSwitchAsync(AdminActor actor, CancellationToken token)
    {
        _version = null;
        CanToggle = false;
        try
        {
            var status = await api.StatusAsync(actor, token);
            if (!Live(token))
            {
                return;
            }
            UploadsEnabled = status.Status is "available" or "storage_unavailable";
            Retention = AppText.Get("web.admin.diagnostics.page.retentionDays", ("count", status.RetentionDays),
                ("count_text", AdminText.Count(status.RetentionDays)));
            Banner = status.Status switch
            {
                "disabled" => AppText.Get("web.admin.diagnostics.banner.disabled"),
                "storage_unavailable" => AppText.Get("web.admin.diagnostics.banner.storageUnavailable"),
                "available" => "",
                _ => LibraryErrors.Generic,
            };
            if (status.Status is "available" or "disabled" or "storage_unavailable")
            {
                string? version = await api.VersionAsync(actor, UploadsEnabled, token);
                if (Live(token))
                {
                    _version = version;
                    CanToggle = version is not null;
                    if (!CanToggle)
                    {
                        Notify(AppText.Get("web.admin.settings.hooks.settings.conflict.title"), error: true);
                    }
                }
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 } && Live(token))
        {
            // A missing capability or validator cannot authorize a change. Keep access to older reports.
            Notify(LibraryErrors.Describe(ex), error: true);
        }
    }

    public Task SetUploadsAsync(bool enabled)
    {
        if (!CanToggle || enabled == UploadsEnabled || _version is not { } version)
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            _version = null;
            CanToggle = false;
            try
            {
                await api.SetAsync(actor, enabled, version, token);
                if (Live(token))
                {
                    Notify(AppText.Get(enabled ? "web.admin.diagnostics.hooks.diagnostics.uploadsEnabled" :
                        "web.admin.diagnostics.hooks.diagnostics.uploadsDisabled"));
                }
            }
            catch (Exception ex) when (LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 } && Live(token))
            {
                Notify(ex is SiloApiException { Status: 412 }
                    ? AppText.Get("web.admin.settings.hooks.settings.conflict.title") : LibraryErrors.Describe(ex), error: true);
            }
            if (Live(token))
            {
                await ReadSwitchAsync(actor, token);
            }
        });
    }

    public Task ApplyAsync(DiagnosticFilter filter)
    {
        string? id = filter.UserId?.Trim();
        if (!string.IsNullOrEmpty(id) && (id[0] == '0' ||
            !long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out long number) || number is <= 0 or > 9_007_199_254_740_991))
        {
            Notify(AppText.Get("web.admin.diagnostics.filters.invalidUserId"), error: true);
            return Task.CompletedTask;
        }
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        var applied = filter with { UserId = Clean(id), Platform = Clean(filter.Platform), ReportType = Clean(filter.ReportType), ShortId = Clean(filter.ShortId) };
        return ExecuteAsync((actor, token) => LoadAsync(actor, applied, [null], token));
    }

    public Task NextAsync() => HasNext ? ExecuteAsync((actor, token) => LoadAsync(actor, _applied, [.. _pages, _next], token)) : Task.CompletedTask;

    public Task PreviousAsync() => HasPrevious ? ExecuteAsync((actor, token) => LoadAsync(actor, _applied, _pages[..^1], token)) : Task.CompletedTask;

    private async Task LoadAsync(AdminActor actor, DiagnosticFilter filter, string?[] pages, CancellationToken token)
    {
        var data = await api.ListAsync(actor, filter, pages[^1], token);
        if (!Live(token))
        {
            return;
        }
        _applied = filter;
        _pages = pages;
        _next = data.Page is { HasMore: true, NextCursor.Length: > 0 } page && !pages.Contains(page.NextCursor) ? page.NextCursor : null;
        HasPrevious = pages.Length > 1;
        HasNext = _next is not null;
        Filtered = filter != new DiagnosticFilter();
        OnPropertyChanged(nameof(EmptyText));
        Page = AppText.Get(HasNext ? "web.admin.diagnostics.pagination.pageWithMore" : "web.admin.diagnostics.pagination.page", "page", pages.Length);
        Selected = null;
        Rows = (data.Items ?? []).Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Id) && r.Id is not ("." or ".."))
            .Select(r => new DiagnosticRow(r)).ToArray();
        Empty = Rows.Count == 0;
    }

    public Task OpenAsync(DiagnosticRow row) => Rows.Any(item => ReferenceEquals(item, row)) ? ExecuteAsync(async (actor, token) =>
    {
        Selected = null;
        var result = await api.DetailAsync(actor, row.Id, token);
        if (Live(token) && result.Id == row.Id)
        {
            Selected = new DiagnosticRow(result);
        }
        else if (Live(token))
        {
            Notify(AppText.Get("web.admin.diagnostics.sheet.loadError"), error: true);
        }
    }, AppText.Get("web.admin.diagnostics.sheet.loadError")) : Task.CompletedTask;

    public void CloseDetail() => Selected = null;

    public Task DeleteAsync(DiagnosticRow row) => ReferenceEquals(Selected, row) ? ExecuteAsync(async (actor, token) =>
    {
        await api.DeleteAsync(actor, row.Id, token);
        if (!Live(token))
        {
            return;
        }
        Selected = null;
        Rows = Rows.Where(r => r.Id != row.Id).ToArray();
        Notify(AppText.Get("web.admin.diagnostics.hooks.diagnostics.reportDeleted"));
        await LoadAsync(actor, _applied, Rows.Count == 0 && HasPrevious ? _pages[..^1] : _pages, token);
    }) : Task.CompletedTask;

    public Task SaveBundleAsync(DiagnosticRow row, string path) =>
        ReferenceEquals(Selected, row) && row.Ready ? ExecuteAsync(async (actor, token) =>
        {
            var bytes = await api.BundleAsync(actor, row.Report, token);
            if (Live(token) && ReferenceEquals(Selected, row))
            {
                await Task.Run(() => SafeFile.WriteWhole(path, temp =>
                {
                    File.WriteAllBytes(temp, bytes);
                    token.ThrowIfCancellationRequested();
                }, token.ThrowIfCancellationRequested), token);
            }
        }, AppText.Get("web.admin.diagnostics.detail.downloadFailed")) : Task.CompletedTask;
}
