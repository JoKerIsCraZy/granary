using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels;

/// <summary>
/// The picker of a long season, as the web's <c>EpisodePicker.tsx</c>: its ranges, a search by number, title or date, and the
/// ways to the next and the latest episode. It lists the season as it was when it opened.
/// </summary>
public sealed partial class EpisodePickerViewModel : ObservableObject
{
    private const int PageSize = 20;

    private readonly ItemPageViewModel _page;
    private readonly IReadOnlyList<Episode> _rows;
    private readonly string? _targetId;
    private IReadOnlyList<EpisodeMatch> _found = [];
    private int _limit = PageSize;

    internal EpisodePickerViewModel(ItemPageViewModel page, IReadOnlyList<Episode> rows, IReadOnlyList<DetailEpisodeEntry> entries, int range,
        string? targetId, string targetCode)
    {
        _page = page;
        _rows = rows;
        _targetId = targetId;
        Ranges = [.. Enumerable.Range(0, SeriesNavigation.LastRange(entries.Count) + 1).Select(i => new EpisodeRangeChoice(i,
            SeriesNavigation.RangeLabel(entries, i), i == range,
            entries.Skip(i * SeriesNavigation.EpisodesPerRange).Take(SeriesNavigation.EpisodesPerRange)
                .All(entry => entry is DetailEpisode { Card.IsWatched: true })))];
        NextUpText = targetId is null ? "" : $"{AppText.Get("web.home.rows.kinds.nextUp")} {targetCode}";
        LatestText = rows.Count == 0 ? "" : $"{AppText.Get("web.notifications.series.sortLatestEpisode")} {DetailText.EpisodeCode(rows[^1])}";
    }

    public IReadOnlyList<EpisodeRangeChoice> Ranges { get; }

    /// <summary>"Next up S01E05"; empty when the season has nothing to play.</summary>
    public string NextUpText { get; }

    /// <summary>"Latest episode S02E100".</summary>
    public string LatestText { get; }

    /// <summary>The words searched; the ranges show while it is blank.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching))]
    public partial string Query { get; set; } = "";

    public bool IsSearching => !string.IsNullOrWhiteSpace(Query);

    /// <summary>The episodes found, 20 at first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FindsNothing), nameof(HasMore))]
    public partial IReadOnlyList<EpisodeMatch> Matches { get; private set; } = [];

    public bool FindsNothing => IsSearching && Matches.Count == 0;

    public bool HasMore => Matches.Count < _found.Count;

    /// <summary>What the Enter key opens; null while nothing is found.</summary>
    public EpisodeMatch? First => _found.Count > 0 ? _found[0] : null;

    public void ShowRange(EpisodeRangeChoice range)
    {
        ArgumentNullException.ThrowIfNull(range);
        _page.ShowRange(range.Range);
    }

    public void Open(EpisodeMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        _page.OpenEpisode(match.Id);
    }

    /// <summary>Next up puts its episode in the page's hero; under the series it only shows it in the row.</summary>
    public bool NextUpOpensEpisode => _page.TargetTakesHero;

    /// <summary>The episode <see cref="NextUpText"/> names, also when the page has another to play by now.</summary>
    public void ShowNextUp() => _page.ShowTarget(_targetId);

    public void OpenLatest()
    {
        if (_rows.Count > 0)
        {
            _page.OpenEpisode(_rows[^1].ContentId);
        }
    }

    [RelayCommand]
    private void LoadMore()
    {
        _limit += PageSize;
        ShowMatches();
    }

    partial void OnQueryChanged(string value)
    {
        _found = SeriesNavigation.Find(_rows, value);
        _limit = PageSize;
        ShowMatches();
        OnPropertyChanged(nameof(FindsNothing));
    }

    private void ShowMatches() => Matches = [.. _found.Take(_limit)];
}
