using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;
using Granary.Core.ViewModels.Settings;

namespace Granary.Core.ViewModels;

// A file that holds several episodes (S01E04-E05): the season's listing has one row for its first episode, with the last
// number and the later episodes (docs/api-contract.md, 7.7). That episode's page names the whole range and gives each
// episode's description a tab when they differ; a later episode's page points to the row that plays it. As the web's
// pages/ItemDetail/EpisodeContent.tsx and components/EpisodeParts.tsx.
public sealed partial class ItemDetailViewModel
{
    // The season of the episode's crumb, once the series' seasons are read; the row of several episodes the page is about.
    private Season? _crumbSeason;
    private Episode? _rangeRow;

    // Each tab's description, by the episode's content id.
    private Dictionary<string, string> _partOverviews = [];

    // The Info dialog leaves the episode's own description out (ShowOverview), apart from the tab that shows.
    private bool _infoOverviewHidden;

    /// <summary>"Part of S01E04–E05 · Title" on the page of a later episode of a row, which opens the row's page; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPartOf))]
    public partial DetailCrumb? PartOf { get; private set; }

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
        _crumbSeason = null;
        _rangeRow = null;
        _partOverviews = [];
        _infoOverviewHidden = false;
        PartOf = null;
        OverviewParts = [];
        SelectedOverviewPart = null;
    }

    // From the season's rows as last read: the row this episode leads, or the row that plays it.
    private void ShowEpisodeRange()
    {
        if (_item is not { Type: CatalogItemTypes.Episode } item)
        {
            return;
        }
        var row = _siblings.FirstOrDefault(e => e.ContentId == _contentId && e.SpannedEpisodes.Count > 0);
        var holder = row is null ? _siblings.FirstOrDefault(e => e.SpannedEpisodes.Any(part => part.ContentId == _contentId)) : null;
        _rangeRow = row;
        ShowEpisodeCrumbs(item);
        ShowMetaLine();
        PartOf = holder is null
            ? null
            : new DetailCrumb(AppText.Get("web.detail.episodes.partOf", ("code", DetailText.EpisodeCode(holder)), ("title", holder.Title)),
                holder.ContentId, IsFirst: true);
        ShowOverviewParts(item, row);
    }

    private void ShowEpisodeCrumbs(CatalogItemDetail item)
    {
        var crumbs = DetailFacts.Breadcrumbs(item, _crumbSeason, _rangeRow?.RangeEnd);
        if (!crumbs.SequenceEqual(Breadcrumbs))
        {
            Breadcrumbs = crumbs;
        }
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
                Overview = own;
                ShowOverview();
            }
            return;
        }
        var parts = new List<(string Id, int Number, string Title, string Overview)> { (row.ContentId, row.EpisodeNumber, row.Title, own) };
        parts.AddRange(row.SpannedEpisodes.Select(part => (part.ContentId, part.EpisodeNumber, part.Title, part.Overview?.Trim() ?? "")));
        _partOverviews = parts.ToDictionary(part => part.Id, part => part.Overview, StringComparer.Ordinal);
        IReadOnlyList<SettingChoice> tabs = [.. parts.Select(part => new SettingChoice(part.Id, string.Join(" · ",
            AppText.Get("web.detail.episodes.partCode", ("episode", part.Number.ToString("00", System.Globalization.CultureInfo.InvariantCulture))),
            string.IsNullOrWhiteSpace(part.Title) ? AppText.Get("web.detail.episodes.numbered", ("episode", part.Number)) : part.Title.Trim())))];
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
