using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What an On Now row draws on Home.</summary>
public enum HomeOnNowState
{
    /// <summary>Nothing, without any room: not read yet where no cards stood last time, or no channels to show.</summary>
    Nothing,

    /// <summary>Empty cards, where cards stood last time.</summary>
    Places,

    Cards,

    /// <summary>The channels could not be read; Retry asks again.</summary>
    Failure,
}

/// <summary>
/// A Home row of what Live TV has on now (the web's <c>HomeOnNowRow.tsx</c>): the profile's favorites, a collection or a group. Its
/// channels are read when it comes near the screen, and again as programs on it end while it is there.
/// </summary>
public sealed partial class HomeOnNowRowViewModel : ObservableObject
{
    // The most cards a row shows, whatever its limit says.
    private const int MostCards = 50;

    private readonly HomeOnNowViewModel _home;
    // Cards stood here the last time: their places are held until they are read.
    private readonly bool _isHeld;
    private TvHomeRow? _row;
    private bool _isNear;

    internal HomeOnNowRowViewModel(HomeOnNowViewModel home, HomeOnNowPlace place, bool isHeld)
    {
        _home = home;
        _isHeld = isHeld;
        Id = place.Id;
        After = place.After;
        Show();
    }

    public string Id { get; }

    /// <summary>The Home section it stands right after; null at the top.</summary>
    public string? After { get; private set; }

    /// <summary>"On Now", or the row's own name; empty while only its place is known.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    /// <summary>The channels; null while only the row's place is known.</summary>
    [ObservableProperty]
    public partial OnNowList? List { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDrawn))]
    public partial HomeOnNowState State { get; private set; }

    /// <summary>It takes room on the page.</summary>
    public bool IsDrawn => State != HomeOnNowState.Nothing;

    /// <summary>"See all 34"; empty until the channels are counted.</summary>
    [ObservableProperty]
    public partial string SeeAllText { get; private set; } = "";

    /// <summary>The row came near the screen, or left it: only then are its channels read.</summary>
    public void SetNear(bool isNear)
    {
        _isNear = isNear;
        FollowNear();
    }

    /// <summary>Opens Live TV on the same channels.</summary>
    [RelayCommand]
    private void SeeAll()
    {
        if (_row is not null)
        {
            _home.SeeAll(_row.Filter);
        }
    }

    /// <summary>Takes the row as the server describes it now; its channels are read afresh only when it lists others.</summary>
    internal void Take(TvHomeRow row)
    {
        After = row.After;
        Title = string.IsNullOrWhiteSpace(row.Title) ? AppText.Get("web.home.rows.kinds.tvOnNow") : row.Title;
        bool isSame = List is not null && _row?.Filter == row.Filter && _row.ItemLimit == row.ItemLimit;
        _row = row;
        if (isSame)
        {
            return;
        }
        Close();
        var list = _home.NewList(row.Filter, Math.Clamp(row.ItemLimit, 1, MostCards));
        list.PropertyChanged += OnListChanged;
        List = list;
        Show();
        FollowNear();
    }

    /// <summary>The row went from Home.</summary>
    internal void Close()
    {
        if (List is { } list)
        {
            list.PropertyChanged -= OnListChanged;
            list.Close();
            List = null;
        }
    }

    private void FollowNear()
    {
        if (List is not { } list)
        {
            return;
        }
        list.SetInView(_isNear);
        if (_isNear && list.State == LibraryLoadState.Idle)
        {
            // Its failure shows as the list's own error.
            _ = list.LoadMoreCommand.ExecuteAsync(null);
        }
    }

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OnNowList.State))
        {
            Show();
            if (List?.State is LibraryLoadState.Ready or LibraryLoadState.Empty)
            {
                _home.Note(this, hasCards: State == HomeOnNowState.Cards);
            }
        }
        else if (e.PropertyName == nameof(OnNowList.Total))
        {
            SeeAllText = List?.Total is { } total and > 0 ? AppText.Get("web.tv.onNow.seeAll", ("count", AppText.Number(total))) : "";
        }
    }

    private void Show() => State = List?.State switch
    {
        LibraryLoadState.Ready => HomeOnNowState.Cards,
        LibraryLoadState.Empty => HomeOnNowState.Nothing,
        LibraryLoadState.Error => HomeOnNowState.Failure,
        // A failed row stays while it is tried again.
        _ when State == HomeOnNowState.Failure => HomeOnNowState.Failure,
        _ => _isHeld ? HomeOnNowState.Places : HomeOnNowState.Nothing,
    };
}
