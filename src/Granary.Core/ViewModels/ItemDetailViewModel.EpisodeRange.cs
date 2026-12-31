using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;
using Granary.Core.ViewModels.Settings;

namespace Granary.Core.ViewModels;

// What an episode takes from its series and its season's rows, which the page read already (the web's
// pages/ItemDetail/EpisodeContent.tsx): the series' logo above its title, the series' backdrop and description where it has
// none of its own, and its row. A file that holds several episodes (S01E04-E05) has one row for its first episode, with the
// last number and the later episodes (docs/api-contract.md, 7.7): that episode names the whole range and gives each
// episode's description a tab when they differ; a later one points to the row that plays it (components/EpisodeParts.tsx).
public sealed partial class ItemDetailViewModel
{
    // The row of several episodes the page is about.
    private Episode? _rangeRow;

    // The series, whose backdrop and description stand in for the episode's.
    private CatalogItemDetail? _series;
    private bool _showsSeriesOverview;

    // Each tab's description, by the episode's content id.
    private Dictionary<string, string> _partOverviews = [];

    // The Info dialog leaves the episode's own description out (ShowOverview), apart from the tab that shows.
    private bool _infoOverviewHidden;

    /// <summary>"Part of S01E04–E05 · Title" on the page of a later episode of a row, which opens the row's page; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPartOf))]
    public partial DetailLink? PartOf { get; private set; }

    public bool HasPartOf => PartOf is not null;

    /// <summary>
    /// "E04 · Title", "E05 · Title": a tab for each episode of the row, while their descriptions differ (the web's
    /// episodePartsDiffer); empty otherwise, and the page shows its one description.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOverviewParts))]
    public partial IReadOnlyList<SettingChoice> OverviewParts { get; private set; } = [];

    public bool HasOverviewParts => OverviewParts.Count > 0;

    /// <summary>The tab whose description <see cref="Overview"/> shows.</summary>
    [ObservableProperty]
    public partial SettingChoice? SelectedOverviewPart { get; set; }

    partial void OnSelectedOverviewPartChanged(SettingChoice? value)
    {
        if (value is not null && _partOverviews.TryGetValue(value.Value, out string? overview))
        {
            Overview = overview;
            ShowOverview();
        }
    }

    private void ResetEpisodeRange()
    {
        _rangeRow = null;
        _series = null;
        _showsSeriesOverview = false;
        _partOverviews = [];
        _infoOverviewHidden = false;
        PartOf = null;
        OverviewParts = [];
        SelectedOverviewPart = null;
    }

    /// <summary>Gives an episode its series: the logo, and the backdrop and description it lacks.</summary>
    internal void ShowSeries(CatalogItemDetail series)
    {
        if (_item is not { Type: CatalogItemTypes.Episode } || _serverBase is not { } server)
        {
            return;
        }
        _series = series;
        _titleLogo = ArtworkUrl.Resolve(server, series.LogoUrl);
        ShowTitleArt();
        ShowBackdrop();
        if (!HasOverviewParts)
        {
            ShowOwnOverview();
        }
    }

    /// <summary>The season's rows as last read: the row this episode leads, or the row that plays it.</summary>
    internal void ShowSeasonRows(IReadOnlyList<Episode> rows)
    {
        if (_item is not { Type: CatalogItemTypes.Episode } item)
        {
            return;
        }
        var row = rows.FirstOrDefault(e => e.ContentId == _contentId && e.SpannedEpisodes.Count > 0);
        var holder = row is null ? rows.FirstOrDefault(e => e.SpannedEpisodes.Any(part => part.ContentId == _contentId)) : null;
        _rangeRow = row;
        // A row of several is named by its whole range, "S01E04–E05 · Title".
        DisplayTitle = row is null ? DetailFacts.DisplayTitle(item) : DetailText.RowTitle(row);
        ShowMetaLine();
        PartOf = holder is null
            ? null
            : new DetailLink(AppText.Get("web.detail.episodes.partOf", ("code", DetailText.EpisodeCode(holder)),
                ("title", DetailText.OwnTitle(holder.EpisodeNumber, holder.Title)
                    ?? AppText.Get("web.detail.episodes.numbered", ("episode", holder.EpisodeNumber)))),
                holder.ContentId);
        ShowOverviewParts(item, row);
    }

    // The episode's own backdrop, or the series' where it has none or the profile hides the still of an episode it has not
    // started: a backdrop is too large to blur into the page.
    private void ShowBackdrop()
    {
        if (_item is not { } item || _serverBase is not { } server)
        {
            return;
        }
        var source = item;
        if (_series is { } series && (string.IsNullOrWhiteSpace(item.BackdropUrl)
            || Spoilers.HidesImage(!IsWatched && EpisodeSpoilers.IsUnwatched(_watch), item.BackdropIsEpisodeStill)))
        {
            source = series;
        }
        BackdropUrl = ArtworkUrl.Resolve(server, source.BackdropUrl);
        BackdropThumbhash = source.BackdropThumbhash ?? "";
    }

    private void ShowOwnOverview()
    {
        string own = _item?.Overview?.Trim() ?? "";
        string shown = own.Length > 0 ? own : _series?.Overview?.Trim() ?? "";
        _showsSeriesOverview = own.Length == 0 && shown.Length > 0;
        Overview = shown;
        ShowOverview();
    }

    // The first tab is the page's own description; a later episode's is the row's. An episode without a title is
    // "Episode 5", as the web's titleOf.
    private void ShowOverviewParts(CatalogItemDetail item, Episode? row)
    {
        string own = item.Overview?.Trim() ?? "";
        bool differ = row is not null && row.SpannedEpisodes.Any(part => (part.Overview?.Trim() ?? "") != (row.Overview?.Trim() ?? ""));
        if (row is null || !differ)
        {
            if (HasOverviewParts)
            {
                _partOverviews = [];
                OverviewParts = [];
                SelectedOverviewPart = null;
                ShowOwnOverview();
            }
            return;
        }
        _showsSeriesOverview = false;
        var parts = new List<(string Id, int Number, string Title, string Overview)> { (row.ContentId, row.EpisodeNumber, row.Title, own) };
        parts.AddRange(row.SpannedEpisodes.Select(part => (part.ContentId, part.EpisodeNumber, part.Title, part.Overview?.Trim() ?? "")));
        _partOverviews = parts.ToDictionary(part => part.Id, part => part.Overview, StringComparer.Ordinal);
        IReadOnlyList<SettingChoice> tabs = [.. parts.Select(part => new SettingChoice(part.Id, string.Join(" · ",
            AppText.Get("web.detail.episodes.partCode", ("episode", part.Number.ToString("00", System.Globalization.CultureInfo.InvariantCulture))),
            DetailText.OwnTitle(part.Number, part.Title) ?? AppText.Get("web.detail.episodes.numbered", ("episode", part.Number)))))];
        if (!tabs.SequenceEqual(OverviewParts))
        {
            OverviewParts = tabs;
        }
        // The tab stays through a read of the rows; a row read for the first time opens on its first episode.
        var selected = tabs.FirstOrDefault(tab => tab.Value == SelectedOverviewPart?.Value) ?? tabs[0];
        if (selected != SelectedOverviewPart)
        {
            SelectedOverviewPart = selected;
        }
        else
        {
            OnSelectedOverviewPartChanged(selected);
        }
    }
}
