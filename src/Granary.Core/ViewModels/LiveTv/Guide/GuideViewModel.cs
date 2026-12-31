using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>What the guide works with, besides the page it is on.</summary>
internal sealed record GuideParts(LiveTvApi Api, LiveTvChoices Choices, LastTvChannel Last, INavigationService Navigation, IUiDispatcher Dispatcher, TimeProvider Time,
    ILogger Logger);

/// <summary>
/// The Full Guide: every channel's schedule on a time grid, with the details of the picked program beside it (the web's
/// <c>pages/tv/FullGuideView.tsx</c>). A search or a program type is a list of its own: the channels stay where they were for when it
/// ends. This part holds the lists and how the guide is shown; the time and the picked program are in the other parts.
/// </summary>
public sealed partial class GuideViewModel : ObservableObject, IGuideGridHost, IDisposable
{
    // The server keeps the schedule around now. A guide that was opened longer ago than this opens anew when the viewer is back.
    internal static readonly TimeSpan RenewAfter = TimeSpan.FromHours(12);

    private readonly IOnNowHost _host;
    private readonly IGuideSource _source;
    private readonly GuideParts _parts;
    private readonly CancellationTokenSource _closed = new();
    private GuideFrame _frame;
    private DateTimeOffset _openedAt;
    private TvFilter _filter = TvFilter.All;
    private bool _isShown;
    private bool _isActive = true;
    // The channels the page is narrowed to, and what a search or a type finds among them.
    private GuideSheet? _listed;
    private GuideSheet? _found;
    private GuideSheet? _sheet;
    private (TvFilter Filter, CancellationTokenSource Stop)? _opening;
    // The channel the guide opens at: the one a program was asked for on, else the one watched last on this PC.
    private Task<string?>? _lastChannel;
    private string? _openingChannel;
    private (string ChannelId, DateTimeOffset At)? _target;
    // The channel a program was asked for on, until a list opened at it.
    private string? _asked;

    internal GuideViewModel(IOnNowHost host, IGuideSource source, GuideParts parts)
    {
        _host = host;
        _source = source;
        _parts = parts;
        _awaiting = new WatchTimer(parts.Time, parts.Dispatcher);
        Grid = new GuideGridViewModel(this);
        var choice = parts.Choices.Current;
        IsCompact = choice.CompactRows;
        ColorBy = choice.ColorBy ?? GuideColorBy.Type;
        IsDetailsOpen = !choice.HidesDetails;
        Grid.SetCompact(IsCompact);
        Grid.SetColumn(parts.Choices.GuideColumn ?? GuideGridViewModel.UsualColumn);
        Hover = new GuideHoverViewModel(this, parts.Time, parts.Dispatcher);
        _frame = Begin();
        ReadLastChannel();
    }

    /// <summary>How the guide or what it says of its state changed.</summary>
    internal event EventHandler? StateChanged;

    public GuideGridViewModel Grid { get; }

    /// <summary>The details of the program the mouse asks about.</summary>
    public GuideHoverViewModel Hover { get; }

    /// <summary>Low rows with one line of text.</summary>
    [ObservableProperty]
    public partial bool IsCompact { get; private set; }

    /// <summary>What the programs are tinted by.</summary>
    [ObservableProperty]
    public partial GuideColorBy ColorBy { get; private set; }

    /// <summary>The kind of program the page is narrowed to: later programs of another kind step back.</summary>
    [ObservableProperty]
    public partial string? OnlyKind { get; private set; }

    /// <summary>The window has room for the details beside the grid; else a bar under it names the picked program.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPanel), nameof(ShowsBar))]
    public partial bool IsRoomy { get; private set; } = true;

    /// <summary>The viewer wants the details beside the grid; kept for the profile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPanel))]
    public partial bool IsDetailsOpen { get; private set; }

    /// <summary>The details lie over the page: how they are shown where they have no room beside the grid.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Sheet))]
    public partial bool IsSheetOpen { get; private set; }

    internal LibraryLoadState State { get; private set; } = LibraryLoadState.Loading;

    /// <summary>Why nothing could be read.</summary>
    internal string Error { get; private set; } = "";

    internal bool IsSearchRefused { get; private set; }

    /// <summary>The server is still building its index of titles: more may be found in a moment.</summary>
    internal bool IsSearchPartial { get; private set; }

    internal DateTimeOffset Now => _host.Now;

    DateTimeOffset IGuideGridHost.Now => _host.Now;

    TvZone IGuideGridHost.Zone => _host.Zone;

    Uri IGuideGridHost.Server => _host.Server;

    /// <summary>The look for the channel the guide opens at, for tests.</summary>
    internal Task Opening { get; private set; } = Task.CompletedTask;

    internal Task Reading => _sheet?.Reading ?? Task.CompletedTask;

    private bool IsNarrowed => _filter.Kind is not null || _filter.Search is not null;

    /// <summary>Shows the channels of <paramref name="filter"/>; those shown already stay as they are.</summary>
    internal void Show(TvFilter filter)
    {
        if (_isShown && _filter == filter)
        {
            return;
        }
        (_filter, _isShown) = (filter, true);
        OnlyKind = filter.Kind;
        // A jump keeps no other list's details waiting.
        if (_awaited?.Filter is { } asked && asked != filter)
        {
            DropAwaited();
        }
        Arrange();
    }

    /// <summary>Opens the guide at a program: its channel in the middle, its time on screen and its details beside it.</summary>
    internal void OpenAt(string channelId, DateTimeOffset at)
    {
        _target = (channelId, at);
        _openingChannel = _asked = channelId;
        // The one watched last may still be on its way: it is not where the guide opens any more.
        _lastChannel = null;
        Drop(ref _listed);
        Drop(ref _found);
        StopOpening();
        if (_isShown)
        {
            Arrange();
        }
    }

    /// <summary>The page goes out of sight, or is back.</summary>
    internal void SetActive(bool isActive)
    {
        if (_isActive == isActive)
        {
            return;
        }
        _isActive = isActive;
        if (!isActive)
        {
            _sheet?.SetActive(false);
            StopOpening();
            Hover.Close();
            _details?.Stop();
            return;
        }
        if (_parts.Time.GetUtcNow() - _openedAt >= RenewAfter)
        {
            Drop(ref _listed);
            Drop(ref _found);
            _picked = null;
            _lastDefault = null;
            DropAwaited();
            _frame = Begin();
        }
        Tick();
        if (_isShown)
        {
            Arrange();
        }
    }

    /// <summary>The page shows its other view: the guide reads nothing until it is back, and its details do not lie over that view.</summary>
    internal void Hide()
    {
        IsSheetOpen = false;
        SetActive(false);
    }

    /// <summary>What was read may be out of date.</summary>
    internal void Invalidate()
    {
        _listed?.Invalidate();
        _found?.Invalidate();
        _details?.Refresh();
    }

    internal void CheckLineup()
    {
        _listed?.CheckLineup();
        _found?.CheckLineup();
    }

    /// <summary>Another channel is watched now: until the viewer picks, the details are of what it shows.</summary>
    internal void ReadLastChannel()
    {
        if (_target is null)
        {
            _lastChannel = _parts.Last.ReadAsync(_closed.Token);
            _ = TakeAsync(_lastChannel);
        }

        async Task TakeAsync(Task<string?> read)
        {
            string? channel = await read;
            if (read == _lastChannel && !_closed.IsCancellationRequested)
            {
                _openingChannel = channel;
                Choose();
            }
        }
    }

    internal void Retry()
    {
        _sheet?.Retry();
        ShowState();
    }

    /// <summary>Time went on.</summary>
    internal void Tick()
    {
        FollowNow();
        ShowJumps();
        ShowDay();
        Choose();
        ShowMatches();
        _details?.Tick();
        Hover.Tick();
        Grid.Tick();
    }

    internal void TurnFavorite(string channelId, bool favorite)
    {
        _listed?.TurnFavorite(channelId, favorite);
        _found?.TurnFavorite(channelId, favorite);
        _details?.TurnFavorite(channelId, favorite);
        Hover.Card?.TurnFavorite(channelId, favorite);
    }

    /// <summary>Whether the window has room for the details beside the grid.</summary>
    public void SetRoomy(bool isRoomy)
    {
        IsRoomy = isRoomy;
        if (isRoomy)
        {
            // It belongs to the narrow layout, and does not come back at the next narrowing.
            IsSheetOpen = false;
        }
    }

    [RelayCommand]
    private void ToggleCompact()
    {
        IsCompact = !IsCompact;
        Grid.SetCompact(IsCompact);
        _parts.Choices.Remember(choice => choice with { CompactRows = IsCompact });
    }

    [RelayCommand]
    private void ColorPrograms(GuideColorBy by)
    {
        ColorBy = by;
        _parts.Choices.Remember(choice => choice with { ColorBy = by });
        Grid.Tick();
    }

    /// <summary>The viewer let go of the edge of the channels' column, or set it back.</summary>
    public void KeepColumn() => _parts.Choices.GuideColumn = Grid.ColumnWidth is var width && width == GuideGridViewModel.UsualColumn ? null : (int)width;

    [RelayCommand]
    private void ShowDetails()
    {
        if (IsRoomy)
        {
            SetDetails(true);
        }
        else
        {
            IsSheetOpen = true;
        }
    }

    [RelayCommand]
    private void CloseDetails()
    {
        if (IsRoomy)
        {
            SetDetails(false);
        }
        else
        {
            IsSheetOpen = false;
        }
    }

    [RelayCommand]
    private void ToggleDetails() => SetDetails(!IsDetailsOpen);

    public void Dispose()
    {
        _closed.Cancel();
        StopOpening();
        DropAwaited();
        Drop(ref _listed);
        Drop(ref _found);
        Hover.Close();
        _details?.Dispose();
    }

    void IGuideGridHost.OnMeasured()
    {
        if (_isShown && _isActive)
        {
            Arrange();
        }
    }

    void IGuideGridHost.ShowDetails() => ShowDetails();

    void IGuideGridHost.Watch(TvChannel channel) => _ = _host.WatchAsync(channel.Id);

    void IGuideGridHost.ToggleFavorite(TvChannel channel) => _ = _host.SetFavoriteAsync(channel.Id, !channel.Favorite);

    internal GuideDetailsViewModel NewDetails(GuideRow row, GuideCell cell) =>
        new(row, cell, _host, _parts.Api, _parts.Navigation, _parts.Dispatcher, _parts.Time, _parts.Logger);

    private void SetDetails(bool isOpen)
    {
        IsDetailsOpen = isOpen;
        _parts.Choices.Remember(choice => choice with { HidesDetails = !isOpen });
    }

    private GuideFrame Begin()
    {
        _openedAt = _parts.Time.GetUtcNow();
        var frame = GuideFrame.At(Now);
        (_way, _wayFrom) = (GuideWay.Now, null);
        Grid.Begin(frame.Span);
        ShowJumps();
        return frame;
    }

    // Shows the list the page asks for. Nothing is read before the grid's width says how much time that is.
    private void Arrange()
    {
        var plain = _filter with { Kind = null, Search = null };
        if (_listed is not null && _listed.Filter != plain)
        {
            Drop(ref _listed);
        }
        if (_found is not null && _found.Filter != _filter)
        {
            Drop(ref _found);
        }
        if (!_isActive || !Grid.IsMeasured)
        {
            Present(_sheet);
            return;
        }
        if (_target is { } target)
        {
            _target = null;
            ShowProgram(target.ChannelId, target.At, isOnAir: false);
        }
        if (IsNarrowed)
        {
            _listed?.SetActive(false);
            if (_found is null && _asked is not null)
            {
                Open(_filter);
                return;
            }
            StopOpening();
            bool isNew = _found is null;
            _found ??= NewSheet(_filter, null);
            _found.SetActive(true);
            Present(_found);
            if (isNew)
            {
                _found.Start();
            }
        }
        else if (_listed is not null)
        {
            StopOpening();
            _listed.SetActive(true);
            Present(_listed, _listed.FirstRow);
        }
        else
        {
            Open(plain);
        }
    }

    private void Open(TvFilter filter)
    {
        Present(null);
        if (_opening?.Filter != filter)
        {
            StopOpening();
            var stop = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
            _opening = (filter, stop);
            Opening = OpenAsync(filter, stop.Token);
        }
    }

    // The list opens at the channel watched last, or at its top where that is not in it. What a search or a type finds opens at its
    // top, unless a program was asked for there.
    private async Task OpenAsync(TvFilter filter, CancellationToken token)
    {
        int? row = null;
        try
        {
            string? channel = _openingChannel ?? (_lastChannel is { } last ? await last : null);
            if (channel is not null && !token.IsCancellationRequested)
            {
                row = (await _source.FindRowAsync(filter, channel, token))?.Offset;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _parts.Logger.LogWarning(ex, "Could not find the channel the guide opens at");
        }
        if (token.IsCancellationRequested)
        {
            return;
        }
        _opening = null;
        _asked = null;
        var sheet = NewSheet(filter, row);
        if (IsNarrowed)
        {
            _found = sheet;
        }
        else
        {
            _listed = sheet;
        }
        Present(sheet, row ?? 0, isCentered: row is not null);
        sheet.Start();
    }

    private GuideSheet NewSheet(TvFilter filter, int? row) => new(_source, filter, _frame, Grid.View, row, _parts.Time, _parts.Dispatcher, _parts.Logger);

    private void Present(GuideSheet? sheet, int row = 0, bool isCentered = false)
    {
        if (sheet != _sheet)
        {
            if (_sheet is { } old)
            {
                old.Changed -= OnSheetChanged;
            }
            _sheet = sheet;
            Hover.Close();
            Grid.Show(sheet, row, isCentered);
            if (sheet is not null)
            {
                sheet.Changed += OnSheetChanged;
            }
        }
        OnSheetChanged(sheet, EventArgs.Empty);
    }

    private void Drop(ref GuideSheet? sheet)
    {
        if (sheet is { } gone)
        {
            sheet = null;
            if (_sheet == gone)
            {
                Present(null);
            }
            gone.Dispose();
        }
    }

    private void StopOpening()
    {
        _opening?.Stop.Cancel();
        _opening = null;
    }

    private void OnSheetChanged(object? sender, EventArgs e)
    {
        ShowState();
        ShowDay();
        Choose();
        ShowMatches();
    }

    private void ShowState()
    {
        var failure = _sheet?.Failure;
        State = _sheet is { Total: > 0 } ? LibraryLoadState.Ready
            : failure is not null ? LibraryLoadState.Error
            : _sheet is { Total: 0, IsPartial: false } ? LibraryLoadState.Empty
            : LibraryLoadState.Loading;
        Error = failure is null ? "" : BrowseFailureText.Describe(failure, AppText.Get("web.tv.guide.loadFailed"));
        IsSearchRefused = _filter.Search is not null && failure is SiloApiException { Status: 400 or 422, Code: "validation_failed" };
        IsSearchPartial = _filter.Search is not null && failure is null && _sheet?.IsPartial == true;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
