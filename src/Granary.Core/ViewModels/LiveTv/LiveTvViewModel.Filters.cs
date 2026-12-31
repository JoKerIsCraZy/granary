using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What narrows the page: the search, favorites, one collection or one group, and the kind of program on now.</summary>
public sealed partial class LiveTvViewModel
{
    /// <summary>A search is sent after this pause in typing.</summary>
    internal static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(250);

    // A lineup longer than this opens as shelves until the profile picks a layout.
    private const int LongLineup = 40;

    // Set while the page puts back what the profile left, which is not a choice to act on.
    private bool _restoring;
    private CancellationTokenSource? _searching;
    // The search the lists were asked for; what stands in the box may be ahead of it.
    private string _searched = "";
    private OnNowLayout? _pickedLayout;
    // Counts the choices of what the page is narrowed to.
    private int _narrowed;

    /// <summary>The search box; it finds channels by name and number, and by what they show now or in the next 24 hours.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearch))]
    public partial string Search { get; set; } = "";

    public bool HasSearch => Search.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAll))]
    public partial bool FavoritesOnly { get; private set; }

    /// <summary>The collection the page is narrowed to. A collection and a group are one pick, so never both.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAll), nameof(ChosenName), nameof(HasChosen), nameof(OffersPicker), nameof(RemoveLabel), nameof(CanHideCollection))]
    [NotifyCanExecuteChangedFor(nameof(HideCollectionCommand))]
    public partial string? CollectionId { get; private set; }

    /// <summary>The group the page is narrowed to, by its name; it goes with the favorites.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAll), nameof(ChosenName), nameof(HasChosen), nameof(OffersPicker), nameof(RemoveLabel))]
    public partial string? Group { get; private set; }

    /// <summary>Only channels with a program of this kind on now; a passing choice, not kept for the next visit.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAll), nameof(KindText), nameof(KindLabel), nameof(HasKind))]
    public partial string? Kind { get; private set; }

    /// <summary>Every channel: the "All" chip is the one in use.</summary>
    public bool ShowsAll => !FavoritesOnly && CollectionId is null && Group is null && Kind is null;

    /// <summary>What the picker's chip names: the group, or else the collection; null for neither.</summary>
    public string? ChosenName => Group is { } group
        ? _groups.FirstOrDefault(known => TvGroups.IsSame(known.Name, group))?.Name ?? group
        : ActiveCollection?.Name;

    public bool HasChosen => ChosenName is not null;

    /// <summary>"Stop showing only News", the cross on the chip.</summary>
    public string RemoveLabel => ChosenName is { } name ? AppText.Get("web.tv.groups.remove", ("group", name)) : "";

    /// <summary>One way into the collections and groups, while none is chosen; not for a lineup that has neither.</summary>
    public bool OffersPicker => !HasChosen && (_groups.Count > 0 || _collections is { Count: > 0 });

    /// <summary>"Collections and groups"; "Collections" for a lineup without groups.</summary>
    public string PickerTitle => AppText.Get(_groups.Count == 0 ? "web.tv.picker.collections" : "web.tv.picker.title");

    public bool HasKind => Kind is not null;

    /// <summary>"Sports", or "Program type" while none is chosen.</summary>
    public string KindText => TvText.KindName(Kind) ?? AppText.Get("web.tv.typeFilter.label");

    /// <summary>"Program type: Sports", for a screen reader.</summary>
    public string KindLabel => TvText.KindName(Kind) is { } name ? AppText.Get("web.tv.typeFilter.named", ("type", name)) : KindText;

    /// <summary>How the channels are listed: the profile's pick, else by the size of the lineup. Null until that is known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCards), nameof(IsShelves), nameof(IsList))]
    public partial OnNowLayout? Layout { get; private set; }

    public bool IsCards => Layout == OnNowLayout.Cards;

    public bool IsShelves => Layout == OnNowLayout.Shelves;

    public bool IsList => Layout == OnNowLayout.List;

    private TvCollection? ActiveCollection => CollectionId is { } id ? _collections?.FirstOrDefault(collection => collection.Id == id) : null;

    // What the lists are asked for, without the search's words.
    private bool IsNarrowed => !ShowsAll || _searched.Length > 0;

    // The viewer looks for something among all channels, by its words or its type.
    private bool IsSearching => Kind is not null || !string.IsNullOrWhiteSpace(Search);

    /// <summary>The wait for a pause in typing, for tests.</summary>
    internal Task SearchPause { get; private set; } = Task.CompletedTask;

    [RelayCommand]
    private void SetLayout(OnNowLayout layout)
    {
        _pickedLayout = layout;
        _choices.Remember(choice => choice with { Layout = layout });
        Arrange();
    }

    /// <summary>"All" is every channel: no collection, no favorites, no group, whatever is on.</summary>
    [RelayCommand]
    private void ShowAll()
    {
        Kind = null;
        Narrow(favorites: false, collection: null, group: null);
    }

    /// <summary>The favorites; of the chosen group, when there is one.</summary>
    [RelayCommand]
    private void ShowFavorites() => Narrow(favorites: true, collection: null, Group);

    [RelayCommand]
    private void ChooseKind(string? kind)
    {
        Kind = TvProgramKinds.Known(kind);
        Arrange();
    }

    /// <summary>Takes the collection or the group off again; favorites stay.</summary>
    [RelayCommand]
    private void RemoveChosen() => Narrow(FavoritesOnly, collection: null, group: null);

    [RelayCommand]
    private void ClearSearch() => Search = "";

    /// <summary>The way out of a page with nothing on it, when it offers one.</summary>
    [RelayCommand]
    private void LeaveEmpty()
    {
        if (_searched.Length > 0)
        {
            Search = "";
        }
        else if (Kind is not null)
        {
            ChooseKind(null);
        }
        else
        {
            RemoveChosen();
        }
    }

    /// <summary>The collections and groups to pick one from, as the dialog lists them.</summary>
    public LiveTvPickerViewModel NewPicker() => new(_collections ?? [], _groups, CollectionId, Group, entry =>
    {
        if (entry.CollectionId is { } collection)
        {
            Narrow(favorites: false, collection, group: null);
        }
        else if (entry.Group is { } group)
        {
            Narrow(FavoritesOnly, collection: null, group);
        }
        else if (CollectionId is not null)
        {
            ShowAll();
        }
        else
        {
            RemoveChosen();
        }
    });

    private void Narrow(bool favorites, string? collection, string? group)
    {
        _narrowed++;
        FavoritesOnly = favorites;
        CollectionId = collection;
        Group = group;
        _choices.Remember(choice => choice with { FavoritesOnly = favorites, CollectionId = collection, Group = group });
        Arrange();
    }

    // How the profile left the page. A collection and a group were two picks once: the group is the narrower.
    private void RestoreChoices()
    {
        var choice = _choices.Current;
        _searching?.Cancel();
        _searching = null;
        _restoring = true;
        try
        {
            View = choice.View ?? LiveTvView.FullGuide;
            _pickedLayout = choice.Layout;
            Layout = choice.Layout;
            FavoritesOnly = choice.FavoritesOnly;
            Group = choice.Group;
            CollectionId = choice.Group is null && !choice.FavoritesOnly ? choice.CollectionId : null;
            Kind = null;
            Search = "";
            _searched = "";
            TakeAskedFor();
        }
        finally
        {
            _restoring = false;
        }
    }

    // A collection the profile is no longer offered cannot narrow anything, now or next time.
    private void DropGoneCollection()
    {
        if (CollectionId is not null && _collections is not null && ActiveCollection is null)
        {
            Narrow(FavoritesOnly, collection: null, Group);
        }
    }

    partial void OnKindChanged(string? value) => ShowContinue();

    partial void OnSearchChanged(string value)
    {
        ShowContinue();
        if (_restoring)
        {
            return;
        }
        _searching?.Cancel();
        _searching = null;
        string search = value.Trim();
        if (search == _searched)
        {
            return;
        }
        if (search.Length == 0)
        {
            ApplySearch("");
            return;
        }
        _searching = new CancellationTokenSource();
        SearchPause = SearchLaterAsync(search, _searching.Token);
    }

    private async Task SearchLaterAsync(string search, CancellationToken token)
    {
        try
        {
            await Task.Delay(SearchDelay, _time, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        ApplySearch(search);
    }

    private void ApplySearch(string search)
    {
        _searched = search;
        Arrange();
    }
}
