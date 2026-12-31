using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Home;
using Granary.Core.Api.Settings;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

/// <summary>A visit to Settings → Home Screen is pinned to one server, account and profile, including its dialogs.</summary>
public sealed partial class HomeScreenViewModel(ISessionManager session, IUiDispatcher ui, HomeScreenApi api,
    ViewerStateChanges changes, TimeProvider clock) : ObservableObject
{
    private CancellationTokenSource? _visit;
    private HomeViewer? _viewer;
    private IReadOnlyList<RowOverride> _stored = [];
    private EffectiveSettings? _preferences;
    private HomeFlags? _flags;
    private HomeCapabilities? _capabilities;
    private string? _tvVersion;
    private bool _loaded;
    private bool _librariesLoaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ready))]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ready))]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool Active { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsError { get; private set; }

    public bool Ready => Active && !Busy;
    public bool HasMessage => Message.Length != 0;
    public bool CanEdit => Ready && _loaded;
    public bool CanAdd => CanEdit && _flags?.AllowProfileCustomSections != false &&
        Rows.Count(r => !r.IsLive) < 500 && !Rows.Any(r => !r.IsLive && r.Position == int.MaxValue);
    public bool CanTransfer => Ready && _librariesLoaded;
    public bool HasPreferences => _preferences is not null;
    public bool HasLive => _tvVersion is not null;
    public int MaxItems => _capabilities?.RowItemLimitMax is > 0 and <= 500 ? _capabilities.RowItemLimitMax : 100;
    public string? LibraryId { get; private set; }
    public IReadOnlyList<Library> Libraries { get; private set; } = [];
    public IReadOnlyList<HomeSection> Rows { get; private set; } = [];
    public IReadOnlyList<RowPreset> Presets { get; private set; } = [];
    public HomeSeasons? Seasons { get; private set; }
    public IReadOnlyList<CatalogItem> Titles { get; private set; } = [];
    public IReadOnlyList<HomeCollection> Collections { get; private set; } = [];
    public IReadOnlyList<RowChoice> Choices { get; private set; } = [];
    public IReadOnlyList<CatalogItem> Preview { get; private set; } = [];
    public Uri? Server => _viewer?.Server;
    public bool HideWatched => _preferences?.Find(HomeScreenApi.HideWatched)?.ValueKind == JsonValueKind.True;
    public bool NewFirst => _preferences?.Find(HomeScreenApi.NewFirst)?.ValueKind == JsonValueKind.True;
    public string NextUp => _preferences?.Find(HomeScreenApi.NextUp) is { ValueKind: JsonValueKind.String } mode
        ? mode.GetString() ?? "combined" : "combined";
    public bool OwnPreference(string key) => _preferences?.Items.Any(item => item.Key == key && item.Source == "profile") == true;
    public bool HasPreference(string key) => _preferences?.Find(key) is { ValueKind: JsonValueKind.True or JsonValueKind.False or JsonValueKind.String };

    private HomeViewer? Current() => session is { State: SessionState.Ready, ActiveServer: { } server,
        Account.Id: { Length: > 0 } account, ProfileId: { Length: > 0 } profile } ? new(server.BaseUri, account, profile) : null;

    private bool Live(CancellationToken token) => !token.IsCancellationRequested && _viewer is not null && _viewer == Current();
    private static bool Expected(Exception ex) => LibraryErrors.IsExpected(ex) || ex is ProfileChangedException or IOException or UnauthorizedAccessException;
    private static bool Recoverable(Exception ex) => Expected(ex) && ex is not (ProfileChangedException or SiloApiException { Status: 401 or 403 });
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id is not ("." or "..");

    public Task ActivateAsync()
    {
        Deactivate();
        _viewer = Current();
        if (_viewer is null)
        {
            Notice(LibraryErrors.Denied, true);
            return Task.CompletedTask;
        }
        _visit = new CancellationTokenSource();
        session.Changed += SessionChanged;
        Active = true;
        return RefreshAsync();
    }

    public void Deactivate()
    {
        session.Changed -= SessionChanged;
        var old = _visit;
        _visit = null;
        _viewer = null;
        old?.Cancel();
        old?.Dispose();
        ClearPage();
        LibraryId = null;
        Libraries = [];
        _librariesLoaded = false;
        _preferences = null;
        _flags = null;
        _capabilities = null;
        Active = false;
        Busy = false;
        Notice("");
    }

    private void ClearPage()
    {
        Plan = null;
        ExportData = null;
        _loaded = false;
        _tvVersion = null;
        Rows = [];
        _stored = [];
        Preview = [];
        Seasons = null;
        Titles = [];
        Collections = [];
        Presets = [];
        Choices = [];
    }

    private void SessionChanged(object? sender, EventArgs args)
    {
        var old = _visit;
        if (ui.HasThreadAccess)
        {
            Check();
        }
        else
        {
            ui.Post(Check);
        }
        void Check()
        {
            if (ReferenceEquals(old, _visit) && Current() != _viewer)
            {
                Deny();
            }
        }
    }

    private void Deny()
    {
        Deactivate();
        Notice(LibraryErrors.Denied, true);
    }

    private void Notice(string message, bool error = false)
    {
        IsError = error;
        Message = message;
    }

    private async Task ExecuteAsync(Func<HomeViewer, CancellationToken, Task> run)
    {
        if (Busy || _visit is not { } visit || _viewer is not { } actor)
        {
            return;
        }
        if (actor != Current())
        {
            Deny();
            return;
        }
        Busy = true;
        Notice("");
        var token = visit.Token;
        try
        {
            await run(actor, token);
        }
        catch (Exception ex) when (Expected(ex))
        {
            if (!ReferenceEquals(visit, _visit))
            {
                return;
            }
            if (!Recoverable(ex))
            {
                Deny();
            }
            else
            {
                Notice(LibraryErrors.Describe(ex), true);
            }
        }
        finally
        {
            if (ReferenceEquals(visit, _visit))
            {
                if (actor != Current())
                {
                    Deny();
                }
                else
                {
                    Busy = false;
                }
            }
        }
    }

    private static async Task<T?> OptionalAsync<T>(Task<T> read, CancellationToken ct) where T : class
    {
        try
        {
            return await read;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && Recoverable(ex))
        {
            return null;
        }
    }

    public Task RefreshAsync() => ExecuteAsync(async (actor, ct) =>
    {
        ClearPage();
        _librariesLoaded = false;
        var libraries = OptionalAsync(api.LibrariesAsync(actor, ct), ct);
        var flags = OptionalAsync(api.FlagsAsync(actor, ct), ct);
        var capabilities = OptionalAsync(api.CapabilitiesAsync(actor, ct), ct);
        var preferences = OptionalAsync(api.PreferencesAsync(actor, ct), ct);
        await Task.WhenAll(libraries, flags, capabilities, preferences);
        if (!Live(ct))
        {
            return;
        }

        var result = await libraries;
        if (result?.Items is { } list && list.All(l => l is not null && Id(l.Id) && l.Name is not null && l.Type is not null)
            && list.DistinctBy(l => l.Id).Count() == list.Count && result.Page?.HasMore != true)
        {
            Libraries = list.OrderBy(l => l.SortOrder).ToArray();
            _librariesLoaded = true;
        }
        else
        {
            Libraries = [];
            Notice(AppText.Get("web.home.layout.transfer.librariesFailed"), true);
        }
        if (!Libraries.Any(l => l.Id == LibraryId))
        {
            LibraryId = null;
        }
        _flags = await flags;
        _capabilities = await capabilities;
        _preferences = ValidPreferences(await preferences);
        await ReadPageAsync(actor, ct);
    });

    public Task OpenPageAsync(string? id)
    {
        if (!Ready || id == LibraryId || (id is not null && !Libraries.Any(l => l.Id == id)))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync((actor, ct) =>
        {
            LibraryId = id;
            return ReadPageAsync(actor, ct);
        });
    }

    private async Task ReadPageAsync(HomeViewer actor, CancellationToken ct)
    {
        ClearPage();
        string? library = LibraryId;
        var visible = api.SectionsAsync(actor, library, ct);
        var saved = OptionalAsync(api.OverridesAsync(actor, library, ct), ct);
        var tv = library is null ? ReadTvAsync(actor, ct) : Task.FromResult<TvSupport?>(null);
        await Task.WhenAll(visible, saved, tv);
        if (!Live(ct))
        {
            return;
        }
        var page = await visible;
        if (page.Items is null || page.Page?.HasMore == true || page.Items.Count > 500 ||
            page.Items.Any(row => row is null || !Id(row.Id) || !Id(row.SectionType)) ||
            page.Items.DistinctBy(s => s.Id).Count() != page.Items.Count)
        {
            throw new JsonException();
        }

        Rows = page.Items;
        var raw = await saved;
        if (raw is null || !ValidOverrides(raw) || (library is null && await tv is null))
        {
            Notice(AppText.Get("web.settings.homeScreen.overridesFailed"), true);
            return;
        }
        _stored = raw.Items;
        if (await tv is { HomeRows: true, Allowed: true, State: "available" })
        {
            var slots = await api.LiveAsync(actor, ct);
            if (!Live(ct))
            {
                return;
            }
            if (slots.Value.Items is not { } items || slots.Value.Page?.HasMore == true ||
                items.Any(r => r is null || !Id(r.Id) || !Id(r.Source) || r.Title is null) ||
                items.DistinctBy(r => r.Id).Count() != items.Count || !Strong(slots.Version))
            {
                throw new JsonException();
            }
            _tvVersion = slots.Version;
            Rows = HomeOverrides.Interleave(Rows, items);
            if (Rows.DistinctBy(r => r.Id).Count() != Rows.Count)
            {
                throw new JsonException();
            }
        }
        _loaded = true;
    }

    private async Task<TvSupport?> ReadTvAsync(HomeViewer actor, CancellationToken ct)
    {
        try
        {
            return await api.TvAsync(actor, ct);
        }
        catch (SiloApiException ex) when (ex.Status is 403 or 404)
        {
            // An older server, or a viewer without Live TV access, has no editable On Now rows.
            return new(false, "unsupported", false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && Recoverable(ex))
        {
            return null;
        }
    }

    private static bool Strong(string? version) => !string.IsNullOrEmpty(version) && version.Length > 2 && version[0] == '"' && version[^1] == '"';
    private static bool ValidOverrides(HomeItems<RowOverride> raw) =>
        raw.Page?.HasMore != true && raw.Items is { Count: <= 500 } rows &&
        rows.All(r => r is not null && (Id(r.SectionId) || Id(r.Id))) &&
        rows.Select(r => string.IsNullOrEmpty(r.SectionId) ? r.Id : r.SectionId).Distinct().Count() == rows.Count;

    private static EffectiveSettings? ValidPreferences(EffectiveSettings? settings) =>
        settings?.Items is { } items && items.All(i => i is not null && Id(i.Key)) ? settings : null;

    public Task PreferenceAsync(string key, string? value)
    {
        if (!Ready || !HasPreference(key) || key switch
        {
            HomeScreenApi.NextUp => value is not (null or "combined" or "separate"),
            HomeScreenApi.HideWatched or HomeScreenApi.NewFirst => value is not (null or "true" or "false"),
            _ => true,
        })
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, ct) =>
        {
            bool failed = false;
            try
            {
                await api.SetAsync(actor, key, value, ct);
            }
            catch (Exception ex) when (Recoverable(ex) && Live(ct))
            {
                failed = true;
            }
            if (!Live(ct))
            {
                return;
            }
            changes.Report();
            _preferences = null;
            if (key == HomeScreenApi.NextUp)
            {
                // Combined / separate changes which server rows exist. This also applies after a reset or a lost reply.
                await ReadPageAsync(actor, ct);
                if (!Live(ct))
                {
                    return;
                }
            }
            var result = await api.PreferencesAsync(actor, ct);
            if (!Live(ct))
            {
                return;
            }
            _preferences = ValidPreferences(result);
            if (failed)
            {
                Notice(AppText.Get(value is null ? "web.settings.homeScreen.resetPreferenceFailed" : "web.settings.homeScreen.saveFailed"), true);
            }
        });
    }

    internal DateTimeOffset ExportTime => clock.GetUtcNow();
}
