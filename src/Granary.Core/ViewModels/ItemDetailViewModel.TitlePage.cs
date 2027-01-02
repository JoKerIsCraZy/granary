using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Catalog;
using Granary.Core.Playback.Themes;
using Granary.Core.Settings;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels;

// The profile's Title Pages settings on this page (Settings → Title Pages, the web's TitlePagesSettings.tsx): the title
// named with its logo or in text, the advisory age among the facts, and the theme music while the page shows (ThemeMusic
// decides when it plays). An open page follows a change.
public sealed partial class ItemDetailViewModel
{
    // The counts the sections brought for the facts, kept so they can be written again when a setting changes.
    private IReadOnlyList<Season>? _factSeasons;
    private int? _factListedEpisodes;

    /// <summary>How long a title with a logo is held for the profile's choice of title art before its logo shows anyway.</summary>
    public static readonly TimeSpan TitleHoldLimit = TimeSpan.FromMilliseconds(1500);

    // The title's logo, which LogoUrl shows while title art is on.
    private Uri? _titleLogo;
    private ITimer? _titleHold;
    // The hold gave way for this title: the logo shows until the profile's choice is known.
    private bool _titleHoldOver;

    private static readonly ThemeSongSet NoThemes = new();

    // What this page is to the theme music: a token of its own, so the app-wide player never holds the page.
    private readonly object _themePage = new();

    /// <summary>
    /// The title has a logo and the profile's choice of title art is not known yet: neither the logo nor the text shows, as
    /// the web's DetailHero holds the title rather than flash the wrong one.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTitleText))]
    public partial bool HoldsTitle { get; private set; }

    // A page made without the settings keeps the contract's defaults, the logo among them.
    private TitlePagePrefs TitlePage => _titlePage?.Shown ?? TitlePagePrefs.Defaults;

    private void ResetTitlePage()
    {
        _factSeasons = null;
        _factListedEpisodes = null;
        _titleLogo = null;
        StopTitleHold();
        _titleHoldOver = false;
        HoldsTitle = false;
        Facts = [];
    }

    private void FollowTitlePage()
    {
        _titlePage?.PropertyChanged += OnTitlePageChanged;
        ShowTitlePage();
        ShowThemes();
    }

    private void LeaveTitlePage()
    {
        _titlePage?.PropertyChanged -= OnTitlePageChanged;
        _themeMusic?.Hide(_themePage);
        StopTitleHold();
    }

    /// <summary>
    /// The page plays this item's themes: a movie's or a series'. A season or an episode shown with its series leaves them to
    /// it, so a theme goes on while the viewer goes from one episode to the next.
    /// </summary>
    internal bool PlaysThemes
    {
        get;
        set
        {
            field = value;
            if (!value)
            {
                _themeMusic?.Hide(_themePage);
            }
            ShowThemes();
        }
    } = true;

    // As the web's useThemeMusic: no themes while the page loads, which pauses the one playing, the series of a season or an
    // episode included; the item's once it is in; none for a title that failed.
    private void ShowThemes()
    {
        if (!_isActive || !PlaysThemes || _themeMusic is null)
        {
            return;
        }
        _themeMusic.Show(_themePage, State switch
        {
            ItemDetailState.Loading => null,
            ItemDetailState.Ready when _item is { Type: CatalogItemTypes.Season or CatalogItemTypes.Episode, SeriesId.Length: > 0 } => null,
            ItemDetailState.Ready => _item?.Themes ?? NoThemes,
            _ => NoThemes,
        });
    }

    // The two-value hook: the one-value hook is the Watch Party offer's (ItemDetailViewModel.WatchParty.cs).
    partial void OnStateChanged(ItemDetailState oldValue, ItemDetailState newValue) => ShowThemes();

    private void OnTitlePageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TitlePageSettings.Shown))
        {
            ShowTitlePage();
        }
    }

    private void ShowTitlePage()
    {
        ShowTitleArt();
        ShowFacts();
    }

    // As the web's DetailHero: the logo while title art is on, the name in text while it is off, neither until it is known. A
    // read that keeps the page waiting gives way after TitleHoldLimit to the contract's default, the logo, until it answers.
    private void ShowTitleArt()
    {
        bool? titleArt = TitlePage.ShowsTitleArt ?? (_titleHoldOver ? true : null);
        LogoUrl = titleArt == true ? _titleLogo : null;
        HoldsTitle = titleArt is null && _titleLogo is not null;
        if (HoldsTitle)
        {
            if (_titleHold is null)
            {
                ITimer? hold = null;
                hold = _titleHold = _time.CreateTimer(_ => OnTitleHoldOver(hold), null, TitleHoldLimit, Timeout.InfiniteTimeSpan);
            }
        }
        else
        {
            StopTitleHold();
        }
    }

    // Only the hold that runs now gives way: one stopped after its tick was posted leaves the next one alone.
    private void OnTitleHoldOver(ITimer? hold) => OnUiThread(() =>
    {
        if (hold is null || !ReferenceEquals(_titleHold, hold))
        {
            return;
        }
        StopTitleHold();
        _titleHoldOver = true;
        ShowTitleArt();
    });

    private void StopTitleHold()
    {
        _titleHold?.Dispose();
        _titleHold = null;
    }

    // The advisory age follows the rating while the profile asked for it, as the web's MetadataBadges shows it.
    private void ShowFacts(IReadOnlyList<Season>? seasons = null, int? listedEpisodes = null)
    {
        _factSeasons = seasons ?? _factSeasons;
        _factListedEpisodes = listedEpisodes ?? _factListedEpisodes;
        if (_item is { } item)
        {
            Facts = Kept(Facts, DetailFacts.Facts(item, _factSeasons, _factListedEpisodes, TitlePage.ShowsAdvisoryAge, _rangeRow));
        }
    }

    // The list on screen when nothing in it changed: the page reads its item again after every mark, and drawing the same
    // names anew would take the keyboard's focus off one.
    private static IReadOnlyList<T> Kept<T>(IReadOnlyList<T> shown, IReadOnlyList<T> read) => shown.SequenceEqual(read) ? shown : read;
}
