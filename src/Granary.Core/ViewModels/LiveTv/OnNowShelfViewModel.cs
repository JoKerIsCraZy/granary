using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// One shelf of On Now: the favorites or a collection, with its first channels side by side (the web's
/// <c>ShelfCards.tsx</c>). Its cards are read once it comes near the screen, and at most one more page as it is scrolled;
/// "See all" narrows the page to it.
/// </summary>
public sealed partial class OnNowShelfViewModel : ObservableObject
{
    /// <summary>Cards of a shelf's page; a longer one offers "See all".</summary>
    public const int PageSize = 8;

    internal const int MaxPages = 2;

    private readonly Func<TvFilter, Task> _seeAll;

    internal OnNowShelfViewModel(string name, int count, OnNowList list, Func<TvFilter, Task> seeAll)
    {
        Name = name;
        Count = count;
        List = list;
        _seeAll = seeAll;
    }

    public OnNowList List { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SeeAllLabel))]
    public partial string Name { get; internal set; }

    /// <summary>How many channels it holds, which can be more than the cards shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText), nameof(HasMoreThanShown), nameof(SeeAllText), nameof(SeeAllLabel))]
    public partial int Count { get; internal set; }

    public string CountText => AppText.Number(Count);

    public bool HasMoreThanShown => Count > PageSize;

    /// <summary>"See all 34".</summary>
    public string SeeAllText => AppText.Get("web.tv.onNow.seeAll", ("count", CountText));

    /// <summary>"See all 34 channels in News", for a screen reader.</summary>
    public string SeeAllLabel => AppText.Get("web.tv.onNow.seeAllIn", ("count", Count), ("name", Name));

    /// <summary>Reads the first cards, once the shelf comes near the screen.</summary>
    public Task ShowAsync() => List.State == LibraryLoadState.Idle ? List.LoadMoreCommand.ExecuteAsync(null) : Task.CompletedTask;

    [RelayCommand]
    private Task SeeAllAsync() => _seeAll(List.Filter);
}
