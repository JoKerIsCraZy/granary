using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.ViewModels.LiveTv;

namespace Granary.Core.ViewModels;

// Rows of what Live TV has on now among Home's own, as the web lays them (lib/homeRows/onNowRows.ts): each right after the section
// it names, in the server's order, and at the top when it names none or one Home does not show as a row.
public sealed partial class HomeViewModel
{
    // Home's sections as the server lists them, without the banner's: also those without cards, after which a row can stand. Null
    // until they are in: before that there is nothing for On Now rows to stand among.
    private IReadOnlyList<string>? _sections;

    /// <summary>What the page lists: Home's rows (<see cref="HomeRowViewModel"/>) and the On Now ones (<see cref="HomeOnNowRowViewModel"/>).</summary>
    [ObservableProperty]
    public partial ObservableCollection<object> Places { get; private set; } = [];

    /// <summary>The rows of what Live TV has on now; null where the view model was made without them.</summary>
    public HomeOnNowViewModel? OnNow { get; }

    private void OnOnNowChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(HomeOnNowViewModel.Rows):
                ArrangePlaces();
                ShowWhetherEmpty();
                break;
            case nameof(HomeOnNowViewModel.IsPending):
                ShowWhetherEmpty();
                break;
            case nameof(HomeOnNowViewModel.Notice):
                Notice = OnNow!.Notice;
                break;
        }
    }

    // Home's own rows are in, and what decides whether it is empty came after them.
    private void ShowWhetherEmpty()
    {
        if (!HasError && !IsLoading && Loading.IsCompleted && _shownFor is { IsReady: true })
        {
            ShowLoaded();
        }
    }

    // Home's own rows replace the list when they are others. On Now rows come and go in it, so the rest stays as it is and where it
    // was scrolled to.
    private void ArrangePlaces()
    {
        var next = Arranged();
        if (!Places.OfType<HomeRowViewModel>().SequenceEqual(Rows))
        {
            Places = [.. next];
            return;
        }
        var staying = Places.Where(next.Contains).ToList();
        // Rows that changed places come anew.
        bool isInOrder = staying.SequenceEqual(next.Where(staying.Contains));
        for (int at = Places.Count - 1; at >= 0; at--)
        {
            if (Places[at] is HomeOnNowRowViewModel && (!isInOrder || !next.Contains(Places[at])))
            {
                Places.RemoveAt(at);
            }
        }
        for (int at = 0; at < next.Count; at++)
        {
            if (at >= Places.Count || !ReferenceEquals(Places[at], next[at]))
            {
                Places.Insert(at, next[at]);
            }
        }
    }

    private void ShowNoRows()
    {
        _sections = null;
        Rows = [];
        ArrangePlaces();
    }

    private List<object> Arranged()
    {
        if (_sections is null)
        {
            return [];
        }
        IReadOnlyList<HomeOnNowRowViewModel> live = OnNow?.Rows ?? [];
        var places = new List<object>(live.Where(row => row.After is null || !_sections.Contains(row.After)));
        int at = 0;
        foreach (string section in _sections.Distinct(StringComparer.Ordinal))
        {
            while (at < Rows.Count && Rows[at].SectionId == section)
            {
                places.Add(Rows[at++]);
            }
            places.AddRange(live.Where(row => row.After == section));
        }
        places.AddRange(Rows.Skip(at));
        return places;
    }
}
