using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>One collection and whether the profile's lists show it.</summary>
public sealed partial class LiveTvCollectionRow : ObservableObject
{
    private readonly Func<LiveTvCollectionRow, bool, Task> _set;
    private bool _isTelling;

    internal LiveTvCollectionRow(TvCollection collection, Func<LiveTvCollectionRow, bool, Task> set)
    {
        Collection = collection;
        IsShown = !collection.Hidden;
        _set = set;
    }

    internal TvCollection Collection { get; }

    public string Name => Collection.Name;

    /// <summary>Its switch: turning it asks the server, and turns back when that fails.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Detail))]
    public partial bool IsShown { get; set; }

    /// <summary>One change at a time.</summary>
    [ObservableProperty]
    public partial bool CanChange { get; internal set; } = true;

    /// <summary>"34 channels", or "Hidden".</summary>
    public string Detail => IsShown ? AppText.Get("web.tv.guide.channelCount", ("count", Collection.ChannelCount)) : AppText.Get("web.tv.collections.hidden");

    internal Task Setting { get; private set; } = Task.CompletedTask;

    internal void Tell(bool isShown)
    {
        _isTelling = true;
        IsShown = isShown;
        _isTelling = false;
    }

    partial void OnIsShownChanged(bool value)
    {
        if (!_isTelling && _set is not null)
        {
            Setting = _set(this, value);
        }
    }
}

/// <summary>
/// Every collection the profile is offered, the ones it hid too, each with a switch (the web's <c>CollectionsDialog.tsx</c>).
/// Hiding is the profile's own mark: it changes what its lists show, and nothing it may watch.
/// </summary>
public sealed partial class LiveTvCollectionsViewModel : ObservableObject
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<TvCollection>>> _read;
    private readonly Func<string, bool, Task<Exception?>> _setHidden;
    private readonly ILogger _logger;

    internal LiveTvCollectionsViewModel(Func<CancellationToken, Task<IReadOnlyList<TvCollection>>> read, Func<string, bool, Task<Exception?>> setHidden,
        ILogger logger)
    {
        _read = read;
        _setHidden = setHidden;
        _logger = logger;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(HasMessage))]
    public partial LibraryLoadState State { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<LiveTvCollectionRow> Rows { get; private set; } = [];

    /// <summary>That there are none, or why they could not be read.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>A switch that could not be saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; private set; } = "";

    public bool IsLoading => State is LibraryLoadState.Idle or LibraryLoadState.Loading;

    public bool HasMessage => State is LibraryLoadState.Empty or LibraryLoadState.Error;

    public bool HasError => Error.Length > 0;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken token)
    {
        State = LibraryLoadState.Loading;
        try
        {
            var collections = await _read(token);
            Rows = [.. collections.Select(collection => new LiveTvCollectionRow(collection, SetAsync))];
            Message = AppText.Get("web.tv.collections.empty");
            State = Rows.Count == 0 ? LibraryLoadState.Empty : LibraryLoadState.Ready;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The dialog was closed.
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning(ex, "Could not read the channel collections");
            Message = BrowseFailureText.Describe(ex, AppText.Get("web.tv.collections.loadFailed"));
            State = LibraryLoadState.Error;
        }
    }

    private async Task SetAsync(LiveTvCollectionRow row, bool isShown)
    {
        Error = "";
        SetCanChange(false);
        try
        {
            if (await _setHidden(row.Collection.Id, !isShown) is { } failure)
            {
                row.Tell(!isShown);
                Error = BrowseFailureText.Describe(failure, AppText.Get("web.tv.collections.saveFailed"));
            }
        }
        finally
        {
            SetCanChange(true);
        }
    }

    private void SetCanChange(bool canChange)
    {
        foreach (var row in Rows)
        {
            row.CanChange = canChange;
        }
    }
}
