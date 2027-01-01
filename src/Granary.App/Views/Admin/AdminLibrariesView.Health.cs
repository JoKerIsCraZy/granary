using System.Text.Json;
using Granary.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminLibrariesView
{
    private readonly List<ComboBox> _healthFilters = [];
    private string? _healthArea;
    private TextBox? _healthSearch;
    private bool _searchPending;
    private readonly Dictionary<string, TextBlock> _healthCounts = new(StringComparer.Ordinal);

    private LibraryHealthQuery PendingQuery() => _healthSearch is null ? ViewModel.Query :
        ViewModel.Query with { Search = _healthSearch.Text.Trim() };

    private async void SearchHealth()
    {
        if (!_searchPending || _tab != "health" || !_active || !ViewModel.Ready || _dialog is not null)
        {
            return;
        }
        _searchPending = false;
        await ViewModel.HealthAsync(PendingQuery());
    }

    private async Task SelectHealthAsync(LibraryHealthQuery query)
    {
        if (!ViewModel.Ready || _drawing || _tab != "health")
        {
            return;
        }
        _delay.Stop();
        _searchPending = false;
        _healthArea = null;
        await ViewModel.HealthAsync(query);
    }

    private static string HealthText(string area, string suffix) => area switch
    {
        "unlinked-episode-files" => AppText.Get($"granary.admin.libraries.unlinkedEpisodeFiles.{suffix}"),
        "metadata-match-queue" => Editor($"matcher.{suffix}"),
        "roots" => T($"ambiguousRoots.{suffix}"),
        "skipped-roots" => T($"skippedRoots.{suffix}"),
        "stale-ids" => T($"staleIds.{suffix}"),
        _ => T($"unmatched.{suffix}"),
    };

    // The web's bg-red-500/10 and bg-amber-500/10.
    private static SolidColorBrush Tint(string area) => new(area == "stale-ids"
        ? Windows.UI.Color.FromArgb(26, 239, 68, 68) : Windows.UI.Color.FromArgb(26, 245, 158, 11));

    private void BuildHealthFilters(LibraryHealthQuery query)
    {
        _healthSearch = null;
        HealthControls.Children.Clear();
        _healthCounts.Clear();
        _healthFilters.Clear();
        _healthArea = query.Area;
        var tiles = Strip(10);
        var areas = new[] { "unmatched-items", "unlinked-episode-files", "metadata-match-queue", "roots", "skipped-roots", "stale-ids" };
        foreach (string area in areas)
        {
            if (area == "unlinked-episode-files" && ViewModel.Support?.UnlinkedEpisodeFiles != true)
            {
                continue;
            }
            var count = Label("", 19, bold: true);
            count.Foreground = area == "stale-ids" ? Color(239, 90, 90) : Amber;
            _healthCounts.Add(area, count);
            string title = HealthText(area, "title");
            var tile = Named(Action(title, () => SelectHealthAsync(new(area,
                LibraryId: area == "roots" ? ViewModel.Libraries.FirstOrDefault()?.Id : null))), title);
            tile.Width = _wide ? 148 : 138;
            tile.Height = double.NaN;
            tile.MinHeight = 82;
            tile.CornerRadius = new CornerRadius(12);
            tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var tint = area == "stale-ids" ? Color(248, 113, 113) : Amber;
            tile.Content = Stack(Label(title, 12, true, true), Pair(count, IconBox(AdminIcons.HealthArea(area), tint, Tint(area))));
            if (area == query.Area)
            {
                tile.BorderBrush = Amber;
                tile.Background = Paint("SiloSurfaceBrush");
            }
            tiles.Children.Add(tile);
        }
        HealthControls.Children.Add(tiles);
        HealthControls.Children.Add(Lines(HealthText(query.Area, "title"), HealthText(query.Area, "description")));
        if (query.Area == "metadata-match-queue")
        {
            return;
        }
        var fields = Strip(10);
        if (query.Area == "unmatched-items" && ViewModel.Support?.IgnoreUnmatched == true)
        {
            var view = Choices([("awaiting", T("unmatched.viewAwaiting")), ("ignored", T("unmatched.viewIgnored"))],
                query.Ignored ? "ignored" : "awaiting", T("unmatched.viewLabel"));
            view.SelectionChanged += async (_, _) =>
            {
                if (view.SelectedItem is ComboBoxItem { Tag: string mode } && !_drawing)
                {
                    await SelectHealthAsync(new("unmatched-items", Ignored: mode == "ignored"));
                }
            };
            _healthFilters.Add(view);
            fields.Children.Add(view);
        }
        if (query.Area == "roots")
        {
            var select = Choices(ViewModel.Libraries.Select(l => (l.Id, l.Name)), query.LibraryId, T("ambiguousRoots.selectLibrary"));
            select.PlaceholderText = T("ambiguousRoots.selectLibrary");
            select.MaxWidth = 310;
            select.SelectionChanged += async (_, _) =>
            {
                if (select.SelectedItem is ComboBoxItem { Tag: string id } && !_drawing)
                {
                    await SelectHealthAsync(new("roots", LibraryId: id));
                }
            };
            _healthFilters.Add(select);
            fields.Children.Add(select);
        }
        string prompt = query.Area == "unmatched-items" ? T(query.Ignored ? "unmatched.searchIgnored" : "unmatched.searchAwaiting")
            : HealthText(query.Area, "filterPlaceholder");
        var search = new TextBox { PlaceholderText = prompt, Text = query.Search ?? "" };
        AutomationProperties.SetName(search, prompt);
        _healthSearch = search;
        search.TextChanged += (sender, _) =>
        {
            if (!_active || _drawing || !ReferenceEquals(sender, _healthSearch))
            {
                return;
            }
            _searchPending = true;
            _delay.Stop();
            _delay.Start();
        };
        fields.Children.Add(new AdminSearchBox(search));
        HealthControls.Children.Add(fields);
    }

    private void DrawHealth()
    {
        var query = ViewModel.Query;
        if (_healthArea != query.Area)
        {
            BuildHealthFilters(query);
        }
        foreach (var (area, count) in _healthCounts)
        {
            count.Text = ViewModel.HealthCount(area) is { } total ? AdminText.Count(total) : T("health.inspect");
        }
        if (query.Area == "metadata-match-queue")
        {
            DrawQueues();
            return;
        }
        if (ViewModel.Issues.Count == 0)
        {
            if (ViewModel.IsError || ViewModel.Message == AdminLibrariesViewModel.SavedWarning)
            {
                return;
            }
            bool filtered = !string.IsNullOrWhiteSpace(query.Search);
            string empty = query.Area switch
            {
                "unlinked-episode-files" => HealthText(query.Area, filtered ? "noMatches" : "empty"),
                "unmatched-items" => T($"unmatched.empty{(query.Ignored ? "Ignored" : "Awaiting")}{(filtered ? "Search" : "")}"),
                "roots" => T(query.LibraryId is null ? "list.empty" : filtered ? "ambiguousRoots.noMatches" : "ambiguousRoots.empty"),
                "skipped-roots" => T("health.skippedEmpty"),
                _ => T("health.staleEmpty"),
            };
            Rows.Children.Add(Card(Label(empty, muted: true)));
            return;
        }
        var table = new StackPanel { Spacing = _wide ? 0 : 10 };
        var headings = query.Area switch
        {
            "roots" => new[] { "root", "type", "confidence", "files", "actions" },
            "stale-ids" => ["title", "library", "provider", "providerId", "actions"],
            "skipped-roots" => ["root", "library", "reason", "files", "lastSeen"],
            "unlinked-episode-files" => ["title", "library", "filePath"],
            _ => ["title", "library", "type", "status", "actions"],
        };
        string Caption(string key) => key == "filePath" ? AppText.Get("granary.admin.libraries.column.filePath") : T($"column.{key}");
        if (_wide)
        {
            table.Children.Add(Line(HealthColumns(headings.Select(h => (FrameworkElement)Label(Caption(h), 11, true, true)).ToArray()), false));
        }
        foreach (var item in ViewModel.Issues)
        {
            var cells = headings.Select(key => HealthCell(key, item)).ToArray();
            if (_wide)
            {
                table.Children.Add(Line(HealthColumns(cells)));
            }
            else
            {
                var card = Stack(cells[0]);
                for (int i = 1; i < headings.Length; i++)
                {
                    card.Children.Add(Columns((1, Label(Caption(headings[i]), 12, true)), (2, cells[i])));
                }
                table.Children.Add(Card(card));
            }
        }
        Rows.Children.Add(_wide ? Card(table, 0) : table);
        var shown = AppText.Get("web.admin.libraries.pagination.range", ("start", AdminText.Count(1)),
            ("end", AdminText.Count(ViewModel.Issues.Count)), ("total", AdminText.Count(ViewModel.IssueTotal)));
        Rows.Children.Add(ViewModel.MoreHealth ? Pair(Label(shown, 12, true), Action(T("loadMore"), ViewModel.MoreHealthAsync)) : Label(shown, 12, true));
    }

    private static Grid HealthColumns(FrameworkElement[] cells) => cells.Length == 3
        ? Columns((1.2, cells[0]), (1, cells[1]), (2, cells[2]))
        : Columns((1.8, cells[0]), (1, cells[1]), (1, cells[2]), (1, cells[3]), (-198, cells[4]));

    private FrameworkElement HealthCell(string key, CatalogIssue item)
    {
        string title = item.Title ?? item.ContentId ?? "—";
        switch (key)
        {
            case "title":
                return Lines(title, item.Year > 0 ? T("unmatched.year", ("year", item.Year)) : null);
            case "library": return Label(item.LibraryName ?? LibraryName(item.LibraryId));
            case "filePath": return PathLabel(item.FilePath ?? "—");
            case "type": return Label(LibraryDraft.TypeLabel(item.InferredType ?? item.ContentType ?? T("ambiguousRoots.unknownType")));
            case "status": return Badge(T($"unmatched.status.{(item.Status is "pending" or "ambiguous" ? item.Status : "unmatched")}"), Amber);
            case "confidence": return item.TypeConfidence is "high" or "medium" or "low"
                ? Badge(T($"ambiguousRoots.confidence.{item.TypeConfidence}"), item.TypeConfidence == "high" ? Green : Amber) : Label("—");
            case "files": return Label(AdminText.Count(ViewModel.Query.Area == "roots" ? item.ObservedFileCount : item.FileCount));
            case "provider": return Label(item.Provider ?? "—");
            case "providerId": return PathLabel(item.ProviderId ?? "—");
            case "reason": return Label(item.Reason ?? "—");
            case "lastSeen": return Label(Date(item.LastSeenAt), 12, true);
            case "root":
                var root = Stack(PathLabel(item.RootPath ?? "—"));
                if (!string.IsNullOrEmpty(item.SampleFilePath))
                {
                    root.Children.Add(PathLabel(item.SampleFilePath));
                }
                if (item.ActiveOverride is not null)
                {
                    root.Children.Add(Badge(T("ambiguousRoots.override"), Blue));
                }
                string evidence = Evidence(item.EvidenceJson);
                if (evidence.Length > 0)
                {
                    root.Children.Add(Label(evidence, 11, true));
                }
                return root;
            default:
                var actions = Strip();
                if (ViewModel.Query.Area == "roots")
                {
                    actions.Children.Add(Action(T("ambiguousRoots.override"), () => OverrideDialogAsync(item)));
                    if (item.ContentId is { Length: > 0 } id)
                    {
                        actions.Children.Add(Named(Action(T("ambiguousRoots.resolve"), () =>
                        {
                            App.Services.GetRequiredService<INavigationService>().NavigateTo(AppRoute.Item, id);
                            return Task.CompletedTask;
                        }), T("ambiguousRoots.resolveTitle")));
                    }
                    if (item.ActiveOverride is not null)
                    {
                        actions.Children.Add(Action(T("rootOverride.remove"), () => RemoveOverrideAsync(item)));
                    }
                }
                else
                {
                    actions.Children.Add(Action(T("match"), () => MatchDialogAsync(item), icon: "Search", iconSize: 12));
                    if (ViewModel.Query.Area == "unmatched-items" && ViewModel.Support?.IgnoreUnmatched == true)
                    {
                        string kind = ViewModel.Query.Ignored ? "restore" : "ignore";
                        actions.Children.Add(Named(Action(T($"unmatched.{kind}"), () => ViewModel.ToggleIgnoredAsync(item),
                            style: "AdminGhostButtonStyle", icon: kind == "restore" ? "Undo" : "EyeOff", iconSize: 12), T($"unmatched.{kind}Label", ("title", title))));
                    }
                }
                return actions;
        }
    }

    private static string Evidence(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return "";
        }
        string? Part(string key, string name) => value.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.Number &&
            p.TryGetInt64(out long n) && n > 0 ? Count($"ambiguousRoots.evidence.{name}", n) : null;
        string? ids = value.TryGetProperty("has_folder_ids", out var found) && found.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? T(found.GetBoolean() ? "ambiguousRoots.evidence.folderIds" : "ambiguousRoots.evidence.noFolderIds") : null;
        return Join(ids, Part("season_structure_files", "seasonFiles"), Part("movie_evidence_files", "movieFiles"),
            Part("wrapper_collapses", "wrapperCollapses"), Part("ancestor_promotions", "ancestorPromotions"));
    }

    private void DrawQueues()
    {
        if (ViewModel.Queues.All(q => q.TotalCount <= 0) && !ViewModel.IsError)
        {
            Rows.Children.Add(Card(Label(T("health.matcherEmpty"), muted: true)));
        }
        foreach (var queue in ViewModel.Queues.Where(q => q.TotalCount > 0))
        {
            var buttons = Strip();
            buttons.Children.Add(Action(T("health.inspect"), () => ViewModel.InspectAsync(queue)));
            buttons.Children.Add(Action(Editor("matcher.retryNow"), () => ViewModel.RetryQueueAsync(queue)));
            var status = Lines(LibraryName(queue.LibraryId), Join(Editor("matcher.pending") + " " + AdminText.Count(queue.PendingCount),
                Editor("matcher.parked") + " " + AdminText.Count(queue.ParkedCount)));
            var panel = Stack(_wide ? Pair(status, buttons) : Stack(status, buttons));
            if (ReferenceEquals(queue, ViewModel.ExpandedQueue))
            {
                foreach (var entry in ViewModel.Backlog)
                {
                    var location = entry.FilePath ?? entry.ObservedRootPath ?? entry.BaseTitle ?? "—";
                    panel.Children.Add(Line(Lines(location, Join(entry.FailureKind, entry.LastError,
                        Editor(entry.State == "parked" ? "matcher.stateParked" : "matcher.statePending"),
                        entry.LastAttemptedAt is null ? null : Date(entry.LastAttemptedAt)))));
                }
                if (ViewModel.MoreBacklog)
                {
                    panel.Children.Add(Action(T("loadMore"), ViewModel.MoreBacklogAsync));
                }
            }
            Rows.Children.Add(Card(panel));
        }
    }
}
