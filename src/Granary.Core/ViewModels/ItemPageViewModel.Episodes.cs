using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels;

/// <summary>What the series page shows under its hero.</summary>
public enum EpisodesState
{
    /// <summary>Nothing: a movie, or a series without seasons.</summary>
    None,
    LoadingSeasons,
    SeasonsFailed,

    /// <summary>The series has no season of the number the link names.</summary>
    SeasonNotFound,
    LoadingEpisodes,
    EpisodesFailed,
    NoEpisodes,
    Ready,
}

// The seasons and episodes under a series' hero, as the web's SeasonPicker.tsx, EpisodeCarousel.tsx and EpisodePicker.tsx:
// a pill for each season, and the season's episodes in a row, a long season's in ranges of 50. The page opens on the season
// of the episode Play starts, that episode marked and one card before it in view. The row moves only when the viewer picks a
// season, a range or an episode, never when a watched mark or a stop changes its cards.
public sealed partial class ItemPageViewModel
{
    // A card before the current one stays in view, for where it is in the season.
    private const int CardsBefore = 1;

    // Each season opened, by its number: one picked again shows at once.
    private readonly Dictionary<int, ItemDetailViewModel> _seasonItems = [];

    // The season a link names; null opens the one to play.
    private int? _wantedSeason;
    private int? _seasonNumber;

    // Where the viewer went in the row: a range, and the card in it to lead with. Null follows the current episode.
    private (int Range, int Index)? _browsed;
    private CancellationTokenSource? _episodeRead;

    /// <summary>The first card to show after <see cref="Repositioned"/>, as an index of <see cref="Slides"/>.</summary>
    public int LeadingSlide { get; private set; }

    /// <summary>The row goes to <see cref="LeadingSlide"/>: another season, range or episode was picked, or cards came before the current one.</summary>
    public event EventHandler? Repositioned;

    /// <summary>
    /// A run of missing episodes was unfolded or folded, after <see cref="Repositioned"/>: the card at <see cref="LeadingSlide"/>
    /// takes the focus, as the one that had it is gone.
    /// </summary>
    public event EventHandler? Refolded;

    [ObservableProperty]
    public partial EpisodesState EpisodesState { get; private set; }

    /// <summary>The season whose episodes show, with its own actions and details for the panel behind "…".</summary>
    [ObservableProperty]
    public partial ItemDetailViewModel? Season { get; private set; }

    /// <summary>A pill for each season, in the server's order; empty for a series of one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSeasonPills))]
    public partial IReadOnlyList<SeasonPill> SeasonPills { get; private set; } = [];

    public bool HasSeasonPills => SeasonPills.Count > 0;

    /// <summary>"4 of 8 episodes" of the shown season.</summary>
    [ObservableProperty]
    public partial string SeasonProgress { get; private set; } = "";

    /// <summary>The name of the "…" button for screen readers: "Season 3·More".</summary>
    [ObservableProperty]
    public partial string SeasonMoreLabel { get; private set; } = "";

    /// <summary>The season's panel is open.</summary>
    [ObservableProperty]
    public partial bool IsSeasonPanelOpen { get; private set; }

    /// <summary>The shown range's episodes and the cards of missing and upcoming ones. It changes in place while the season and the range stay.</summary>
    [ObservableProperty]
    public partial ObservableCollection<DetailEpisodeEntry> Slides { get; private set; } = [];

    /// <summary>The row of the chosen episode, else of the one to play: its card is marked.</summary>
    [ObservableProperty]
    public partial string? CurrentSlideId { get; private set; }

    /// <summary>Where the range starts in the season, for a card's place in it.</summary>
    public int FirstSlide => Range * SeriesNavigation.EpisodesPerRange;

    /// <summary>Every entry of the season.</summary>
    public int SlideCount => Entries.Count;

    /// <summary>The shown range, from 0.</summary>
    [ObservableProperty]
    public partial int Range { get; private set; }

    /// <summary>The season has more than one range: the picker and the bar under the row show.</summary>
    [ObservableProperty]
    public partial bool HasRanges { get; private set; }

    /// <summary>"1–50".</summary>
    [ObservableProperty]
    public partial string RangeLabel { get; private set; } = "";

    /// <summary>The range before, "1–50"; empty in the first.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowPreviousRangeCommand))]
    public partial string PreviousRangeLabel { get; private set; } = "";

    /// <summary>The range after; empty in the last.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowNextRangeCommand))]
    public partial string NextRangeLabel { get; private set; } = "";

    /// <summary>"S01E05", the season's episode to play; empty when it has none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTarget))]
    public partial string TargetCode { get; private set; } = "";

    public bool HasTarget => TargetCode.Length > 0;

    private IReadOnlyList<DetailEpisodeEntry> Entries => Season?.EpisodeGrid ?? [];

    private IReadOnlyList<Episode> Rows => Season?.EpisodeRows ?? [];

    private Season? ShownSeason => _seasonNumber is { } number ? Main.SeasonList?.FirstOrDefault(s => s.SeasonNumber == number) : null;

    // The viewer's choice, the one on its way included.
    private string? SelectedId => PendingEpisodeId ?? Episode?.ContentId;

    // The episode the shown season would play: the one the series' Play starts when it is in it, else the season's own next.
    private string? TargetId => SeriesNavigation.RowOf(Rows, Main.PlayTargetId) is not null ? Main.PlayTargetId : ShownSeason?.PlayContentId;

    /// <summary>A season's pill: its episodes in the row, and the series in the hero again.</summary>
    [RelayCommand]
    private void SelectSeason(SeasonPill? pill)
    {
        if (pill is null || Main.SeasonList?.FirstOrDefault(s => s.SeasonNumber == pill.SeasonNumber) is not { } season)
        {
            return;
        }
        LeaveEpisode();
        ShowSeason(season);
        _navigation.ReplaceParameter(LinkOf(season));
    }

    /// <summary>"← Back to …": the series in the hero, its season still in the row.</summary>
    [RelayCommand]
    private void ShowSeries()
    {
        if (!ShowsEpisode)
        {
            return;
        }
        LeaveEpisode();
        ShowSlides(repositions: true);
        _navigation.ReplaceParameter(ShownSeason is { } season ? LinkOf(season) : Main.ContentId);
    }

    /// <summary>A card's click: the episode in the hero; the one shown already only comes into view.</summary>
    [RelayCommand]
    private void SelectEpisode(DetailEpisode? episode)
    {
        if (episode is not null)
        {
            OpenEpisode(episode.Id);
        }
    }

    /// <summary>The target's button and "Next up": the episode to play, in view under a series, in the hero under an episode.</summary>
    [RelayCommand]
    private void ShowTarget() => ShowTarget(TargetId);

    /// <summary>Whether an episode is in the hero, or on its way there: the episode to play then takes its place.</summary>
    internal bool TargetTakesHero => SelectedId is not null;

    internal void ShowTarget(string? id)
    {
        if (id is null || SeriesNavigation.RowOf(Rows, id) is not { } row)
        {
            return;
        }
        if (SelectedId is null)
        {
            Reveal(row.ContentId);
        }
        else
        {
            OpenEpisode(id);
        }
    }

    [RelayCommand(CanExecute = nameof(HasPreviousRange))]
    private void ShowPreviousRange() => ShowRange(Range - 1);

    [RelayCommand(CanExecute = nameof(HasNextRange))]
    private void ShowNextRange() => ShowRange(Range + 1);

    private bool HasPreviousRange() => PreviousRangeLabel.Length > 0;

    private bool HasNextRange() => NextRangeLabel.Length > 0;

    /// <summary>A range of the season, at its first card, or its last when the row was paged back into it.</summary>
    public void ShowRange(int range, bool atEnd = false)
    {
        if (range < 0 || range > SeriesNavigation.LastRange(Entries.Count))
        {
            return;
        }
        _browsed = (range, atEnd ? SeriesNavigation.EpisodesPerRange - 1 : 0);
        ShowSlides(repositions: true);
    }

    /// <summary>A stack's press: its missing episodes in its place, from the first one.</summary>
    [RelayCommand]
    private void Unfold(DetailMissingStack? stack)
    {
        if (stack is not null)
        {
            Refold(stack.First, folds: false, entry => entry is DetailEpisodePlaceholder { Run: { } run } && run.First == stack.First);
        }
    }

    /// <summary>Fold, on the first or last card of an unfolded run: one card again.</summary>
    [RelayCommand]
    private void Fold(MissingRun? run)
    {
        if (run is not null)
        {
            Refold(run.First, folds: true, entry => entry is DetailMissingStack stack && stack.First == run.First);
        }
    }

    // The other end of a long run may be in another range: the row goes to the card that takes the pressed one's place.
    private void Refold(int first, bool folds, Func<DetailEpisodeEntry, bool> takesItsPlace)
    {
        if (Season is not { } season)
        {
            return;
        }
        // The row stays where it is while its cards change.
        _browsed ??= (Range, LeadingSlide);
        season.FoldMissing(first, folds);
        if (Entries.Select((entry, index) => (entry, index)).FirstOrDefault(slide => takesItsPlace(slide.entry)) is not { entry: not null } target)
        {
            return;
        }
        _browsed = (target.index / SeriesNavigation.EpisodesPerRange, target.index % SeriesNavigation.EpisodesPerRange);
        ShowSlides(repositions: true);
        Refolded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"…": the season's panel, whose details are read as it opens.</summary>
    [RelayCommand]
    private void ToggleSeasonPanel()
    {
        IsSeasonPanelOpen = !IsSeasonPanelOpen && Season is not null;
        if (IsSeasonPanelOpen)
        {
            Season!.ReadSeasonDetailsCommand.Execute(null);
        }
    }

    [RelayCommand]
    private Task RetrySeasonsAsync() => Main.ReadSeasonsAgainAsync(_reads.Token);

    [RelayCommand]
    private void RetryEpisodes()
    {
        if (ShownSeason is { } season)
        {
            if (_seasonItems.Remove(season.SeasonNumber, out var failed))
            {
                Leave(failed);
            }
            ShowSeason(season);
        }
    }

    /// <summary>The picker for a long season: its ranges, and a search in its episodes.</summary>
    public EpisodePickerViewModel CreatePicker() => new(this, Rows, Entries, Range, HasTarget ? TargetId : null, TargetCode);

    /// <summary>The episode in the hero, in the place of the one shown; the hero keeps the last title until it is read.</summary>
    internal void OpenEpisode(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }
        if (SelectedId == id)
        {
            if (SeriesNavigation.RowOf(Rows, id) is { } row)
            {
                Reveal(row.ContentId);
            }
            return;
        }
        Choosing = OpenEpisodeAsync(id);
    }

    private async Task OpenEpisodeAsync(string id)
    {
        DropEpisodeRead();
        var read = CancellationTokenSource.CreateLinkedTokenSource(_reads.Token);
        _episodeRead = read;
        int generation = _generation;
        PendingEpisodeId = id;
        _browsed = null;
        ShowSlides(repositions: true);
        _navigation.ReplaceParameter(id);
        var episode = NewItem(playsThemes: false);
        var opened = await episode.OpenAsync(id, read.Token);
        if (generation != _generation || read.IsCancellationRequested)
        {
            Leave(episode);
            return;
        }
        PendingEpisodeId = null;
        if (opened is null)
        {
            // The page stays as it was, and says why the episode did not open.
            Leave(episode);
            _navigation.ReplaceParameter(Episode?.ContentId ?? (ShownSeason is { } season ? LinkOf(season) : Main.ContentId));
            ShowSlides(repositions: false);
            Hero.ShowError(episode.State switch
            {
                ItemDetailState.NotFound => AppText.Get("web.detail.page.unavailableBody"),
                ItemDetailState.Failed => episode.LoadErrorText,
                _ => "",
            });
            return;
        }
        ShowEpisode(episode);
        ShowSlides(repositions: false);
        await episode.LoadRestAsync(opened, read.Token);
    }

    // The hero shows the series again, and an episode on its way no longer comes.
    private void LeaveEpisode()
    {
        DropEpisodeRead();
        PendingEpisodeId = null;
        _browsed = null;
        if (Episode is { } episode)
        {
            Episode = null;
            Hero = Main;
            Leave(episode);
        }
    }

    private void DropEpisodeRead()
    {
        _episodeRead?.Cancel();
        _episodeRead?.Dispose();
        _episodeRead = null;
    }

    private void ResetEpisodes()
    {
        DropEpisodeRead();
        ShowSeasonItem(null);
        _seasonItems.Clear();
        _wantedSeason = null;
        _seasonNumber = null;
        _browsed = null;
        SeasonPills = [];
        SeasonProgress = "";
        SeasonMoreLabel = "";
        ShowEpisodesState();
        ShowSlides(repositions: false);
    }

    // The series' seasons are read, or read again with the viewer's state.
    private void ShowSeasons()
    {
        if (Main.SeasonList is not { } seasons)
        {
            return;
        }
        if (Season is null && SeriesNavigation.SelectSeason(seasons, _wantedSeason, Main.Item?.PlaySeasonNumber, Main.PlayTargetId) is { } first)
        {
            ShowSeason(first);
            return;
        }
        ShowPills(seasons);
        ShowEpisodesState();
        ShowSlides(repositions: false);
    }

    private void ShowSeason(Season season)
    {
        _seasonNumber = season.SeasonNumber;
        bool isNew = !_seasonItems.TryGetValue(season.SeasonNumber, out var item);
        item ??= _seasonItems[season.SeasonNumber] = NewItem(playsThemes: false);
        if (!ReferenceEquals(Season, item))
        {
            IsSeasonPanelOpen = false;
            _browsed = null;
            ShowSeasonItem(item);
        }
        // Shown at once by what the list says, its episodes after.
        if (isNew && Main.Item is { } series)
        {
            Choosing = OpenSeasonAsync(item, season, series);
        }
        ShowPills(Main.SeasonList ?? []);
        ShowSlides(repositions: true);
    }

    private async Task OpenSeasonAsync(ItemDetailViewModel item, Season season, CatalogItemDetail series)
    {
        var cancellationToken = _reads.Token;
        var opened = await item.OpenSeasonAsync(season, series, Main.ContentId, Main.TakeReadAhead(season.ContentId), cancellationToken);
        // Its panel was opened before there was a season to read the details of.
        if (opened is not null && IsSeasonPanelOpen && ReferenceEquals(Season, item))
        {
            item.ReadSeasonDetailsCommand.Execute(null);
        }
        await item.LoadRestAsync(opened, cancellationToken);
    }

    // The last season stops reading the viewer's state while another one shows.
    private void ShowSeasonItem(ItemDetailViewModel? item)
    {
        if (Season is { } last)
        {
            last.PropertyChanged -= OnSeasonChanged;
            last.IsSuspended = true;
            // A season shown again starts folded.
            last.FoldEveryMissing();
        }
        Season = item;
        if (item is not null)
        {
            item.SeriesPoster = Main.Poster;
            item.PropertyChanged += OnSeasonChanged;
            item.IsSuspended = false;
        }
        ShowEpisodesState();
        ShowPlayTarget();
        Episode?.ShowSeasonRows(Rows);
    }

    private void OnSeasonChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ItemDetailViewModel.EpisodeGrid):
                ShowEpisodesState();
                ShowPlayTarget();
                Episode?.ShowSeasonRows(Rows);
                ShowSlides(repositions: false);
                break;
            case nameof(ItemDetailViewModel.ShowsNoEpisodes):
            case nameof(ItemDetailViewModel.EpisodesFailed):
            case nameof(ItemDetailViewModel.State):
                ShowEpisodesState();
                ShowPlayTarget();
                break;
        }
    }

    // The episode the series' Play names, once the shown season is read: most often it is in it, and needs no read of its own.
    private void ShowPlayTarget()
    {
        if (Season is { ShowsNoEpisodes: false, EpisodesFailed: false } && Rows.Count == 0 || Season is null)
        {
            return;
        }
        var rows = _seasonItems.Values.Select(season => season.EpisodeRows)
            .FirstOrDefault(episodes => SeriesNavigation.RowOf(episodes, Main.PlayTargetId) is not null) ?? Rows;
        _ = Main.ShowPlayTargetAsync(rows, _reads.Token);
    }

    private void ShowPills(IReadOnlyList<Season> seasons)
    {
        var shown = ShownSeason;
        // A series of one season has nothing to choose.
        IReadOnlyList<SeasonPill> pills = seasons.Count < 2 ? []
            : [.. seasons.Select(s => new SeasonPill(s.ContentId, s.SeasonNumber, DetailText.SeasonDisplayTitle(s), s.SeasonNumber == shown?.SeasonNumber))];
        if (!pills.SequenceEqual(SeasonPills))
        {
            SeasonPills = pills;
        }
        SeasonProgress = shown is null ? "" : AppText.Get("web.detail.seasons.watchedProgress", ("count", shown.EpisodeCount),
            ("count_text", AppText.Number(shown.EpisodeCount)), ("watched", AppText.Number(shown.UserData?.WatchedCount ?? 0)));
        SeasonMoreLabel = shown is null ? ""
            : string.Join(AppText.Get("web.detail.separator.dot"), DetailText.SeasonDisplayTitle(shown), AppText.Get("web.detail.actions.more"));
    }

    private void ShowEpisodesState() => EpisodesState = Main switch
    {
        { Type: not CatalogItemTypes.Series } => EpisodesState.None,
        { SeasonsFailed: true } => EpisodesState.SeasonsFailed,
        { SeasonList: null } => EpisodesState.LoadingSeasons,
        _ => Season switch
        {
            null => _wantedSeason is not null ? EpisodesState.SeasonNotFound : EpisodesState.None,
            { EpisodesFailed: true } => EpisodesState.EpisodesFailed,
            { EpisodeGrid.Count: > 0 } => EpisodesState.Ready,
            { ShowsNoEpisodes: true } => EpisodesState.NoEpisodes,
            _ => EpisodesState.LoadingEpisodes,
        },
    };

    // The row's cards. A pick goes where it points; a season read again keeps its range and its place, and only cards that
    // come before the current one move the row back to it.
    private void ShowSlides(bool repositions)
    {
        var entries = Entries;
        string? currentId = SeriesNavigation.RowOf(Rows, SelectedId ?? TargetId)?.ContentId;
        int current = IndexOf(entries, currentId);
        int lastRange = SeriesNavigation.LastRange(entries.Count);
        var (item, last) = _shown;
        bool isAnother = !ReferenceEquals(item, Season);
        bool hasOthers = last.Count != entries.Count;
        repositions |= isAnother || (hasOthers && _browsed is null && (last.Count == 0 || IndexOf(last, currentId) != current));
        int range = _browsed is { } browsed ? Math.Min(browsed.Range, lastRange)
            : repositions ? Math.Max(0, current) / SeriesNavigation.EpisodesPerRange
            : Math.Min(Range, lastRange);
        int start = range * SeriesNavigation.EpisodesPerRange;
        List<DetailEpisodeEntry> slides = [.. entries.Skip(start).Take(SeriesNavigation.EpisodesPerRange)];
        bool isAnotherRange = isAnother || range != Range;
        _shown = (Season, entries);
        Range = range;
        if (isAnotherRange)
        {
            Slides = [.. slides];
        }
        else
        {
            EpisodeSlides.Show(Slides, slides);
        }
        if (hasOthers)
        {
            OnPropertyChanged(nameof(SlideCount));
        }
        CurrentSlideId = currentId;
        HasRanges = lastRange > 0;
        RangeLabel = SeriesNavigation.RangeLabel(entries, range);
        PreviousRangeLabel = SeriesNavigation.RangeLabel(entries, range - 1);
        NextRangeLabel = SeriesNavigation.RangeLabel(entries, range + 1);
        string? targetId = TargetId;
        TargetCode = SeriesNavigation.RowOf(Rows, targetId) is { } target ? SeriesNavigation.CodeOf(target, targetId) : "";
        if (repositions && slides.Count > 0)
        {
            int leading = _browsed?.Index ?? (current >= start ? current - start - CardsBefore : 0);
            LeadingSlide = Math.Clamp(leading, 0, slides.Count - 1);
            Repositioned?.Invoke(this, EventArgs.Empty);
        }
    }

    // What the row showed last: a season's item and its entries.
    private (ItemDetailViewModel? Season, IReadOnlyList<DetailEpisodeEntry> Entries) _shown = (null, []);

    // A card shown already comes into view, one card before it.
    private void Reveal(string rowId)
    {
        int index = IndexOf(Entries, rowId);
        if (index >= 0)
        {
            _browsed = (index / SeriesNavigation.EpisodesPerRange, Math.Max(0, (index % SeriesNavigation.EpisodesPerRange) - CardsBefore));
            ShowSlides(repositions: true);
        }
    }

    private static int IndexOf(IReadOnlyList<DetailEpisodeEntry> entries, string? id)
    {
        for (int i = 0; id is not null && i < entries.Count; i++)
        {
            if (entries[i] is DetailEpisode episode && episode.Id == id)
            {
                return i;
            }
        }
        return -1;
    }

    private string LinkOf(Season season) => season.ContentId.Length > 0 ? season.ContentId : Main.ContentId;
}
