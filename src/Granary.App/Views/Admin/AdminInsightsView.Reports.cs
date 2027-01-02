using Granary.App.Controls;
using Granary.Core.Abstractions;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

// Native equivalents of the web's InsightKpiCard, notice, BarList, ShareBar and scrollable tables.
public sealed partial class AdminInsightsView
{
    private static Brush Brush(string role) => (Brush)Application.Current.Resources[$"Silo{role}Brush"];

    private static TextBlock Label(string? text, double size = 12, string font = "Regular", string color = "Muted") =>
        new()
        {
            Text = text ?? "",
            FontFamily = (FontFamily)Application.Current.Resources["SiloFont" + font],
            FontWeight = font switch
            {
                "Medium" => FontWeights.Medium,
                "SemiBold" => FontWeights.SemiBold,
                "Bold" => FontWeights.Bold,
                "ExtraBold" => FontWeights.ExtraBold,
                _ => FontWeights.Normal,
            },
            FontSize = size,
            Foreground = Brush(color),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

    private static Border Panel(UIElement child, double padding = 16) => new()
    {
        Child = child,
        Padding = new Thickness(padding),
        Background = Brush("SurfaceRaised"),
        BorderBrush = Brush("Border"),
        BorderThickness = new Thickness(0, 1, 0, 0),
        CornerRadius = new CornerRadius(20),
    };

    private static Border Banner(string text)
    {
        var notice = new Grid { ColumnSpacing = 10 };
        notice.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        notice.ColumnDefinitions.Add(new ColumnDefinition());
        notice.Children.Add(new FontIcon { Glyph = "\uE946", FontSize = 14, Foreground = Brush("Muted") });
        var message = Label(text);
        Grid.SetColumn(message, 1);
        notice.Children.Add(message);
        var banner = Panel(notice, 12);
        banner.BorderBrush = Brush("Border");
        banner.BorderThickness = new Thickness(1);
        return banner;
    }

    private void Draw(StackPanel metrics, StackPanel body, InsightReport report)
    {
        metrics.Children.Clear();
        body.Children.Clear();
        if (!string.IsNullOrEmpty(report.Notice))
        {
            metrics.Children.Add(Banner(report.Notice));
        }
        if (report.Cards.Length > 0)
        {
            var cards = new ColumnsPanel { Spacing = 12, EvenRows = true, MaxColumns = 4, MinColumnWidth = 206 };
            foreach (var card in report.Cards)
            {
                var content = new StackPanel { Spacing = 4 };
                content.Children.Add(Label(card.Label, 12, "Medium"));
                content.Children.Add(Label(card.Value, 24, "ExtraBold", card.Accent));
                if (!string.IsNullOrWhiteSpace(card.Hint))
                {
                    content.Children.Add(Label(card.Hint));
                }
                var tile = Panel(content);
                tile.MinHeight = 104;
                cards.Children.Add(tile);
            }
            metrics.Children.Add(cards);
        }
        metrics.Visibility = Show(metrics.Children.Count > 0);
        for (int i = 0; i < report.Sections.Length; i++)
        {
            var section = report.Sections[i];
            if (section.Downloads)
            {
                // Its panel shows it; see ShowDownloads.
                continue;
            }
            if (section.People && section.Headers is { } headers)
            {
                AccountsTable.Children.Clear();
                AccountsTable.Children.Add(section.Rows.Length == 0 ? List(section) : Table(headers, section));
            }
            else if (!section.Wide && i + 1 < report.Sections.Length && !report.Sections[i + 1].Wide)
            {
                var pair = new ColumnsPanel { Spacing = 20, MaxColumns = 2, MinColumnWidth = 360 };
                pair.Children.Add(Section(section));
                pair.Children.Add(Section(report.Sections[++i]));
                body.Children.Add(pair);
            }
            else
            {
                body.Children.Add(Section(section));
            }
        }
    }

    private Border Section(InsightSection section)
    {
        var stack = new StackPanel { Spacing = 24 };
        var actions = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 4 };
        if (section.WidgetId is { } widget)
        {
            AddPin(actions, widget, section.Title);
        }
        if (section.History is { } history)
        {
            actions.Children.Add(HistoryLink(history));
        }
        if (section.Matrix)
        {
            AddSort(actions, section.Title, [Text("devices.matrix.minSessions"), Text("devices.matrix.allSamples")]);
        }
        if (section.Title.Length > 0)
        {
            var heading = new StackPanel { Spacing = 2 };
            var title = Label(section.Title, 14, "Bold", "Foreground");
            AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            heading.Children.Add(title);
            if (!string.IsNullOrEmpty(section.Hint))
            {
                heading.Children.Add(Label(section.Hint));
            }
            stack.Children.Add(new InsightPair(heading, actions));
        }
        if (section.Groups is { Length: > 0 } groups)
        {
            var columns = new ColumnsPanel { Spacing = 20, MinColumnWidth = 246, MaxColumns = groups.Length };
            foreach (var group in groups)
            {
                var column = new StackPanel { Spacing = 8 };
                column.Children.Add(Label(group.Title, 12, "SemiBold"));
                column.Children.Add(List(group));
                if (!string.IsNullOrEmpty(group.Footer))
                {
                    column.Children.Add(Label(group.Footer));
                }
                columns.Children.Add(column);
            }
            stack.Children.Add(columns);
        }
        else if (section.Plots is { Length: > 0 } plots)
        {
            AddChart(stack, plots, actions);
        }
        else if (section.Heatmap && section.Rows.Length > 0)
        {
            stack.Children.Add(Heatmap(section.Rows));
        }
        else if (section.Headers is { } headers && section.Rows.Length > 0)
        {
            stack.Children.Add(Table(headers, section));
        }
        else
        {
            stack.Children.Add(List(section));
        }
        if (!string.IsNullOrWhiteSpace(section.Footer))
        {
            stack.Children.Add(Label(section.Footer));
        }
        return Panel(stack, 24);
    }

    // BarList uses the entire row as the track. Only a non-zero measurement gets a minimum visible width.
    private FrameworkElement List(InsightSection section) => RankedRows(section, OnRow);

    private static FrameworkElement RankedRows(InsightSection section, RoutedEventHandler? navigate)
    {
        if (section.Rows.Length == 0)
        {
            var empty = Label(section.Empty ?? Text("activity.volume.empty"));
            if (section.EmptyIcon is { } icon)
            {
                return AdminIcon.Empty(icon, empty, 40, 0.5);
            }
            empty.Margin = new Thickness(0, 24, 0, 24);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            return empty;
        }
        var items = new StackPanel { Spacing = 4 };
        double maximum = section.Maximum;
        int rank = 0;
        foreach (var row in section.Rows)
        {
            bool ranked = row.Amount.HasValue;
            var line = new Grid { MinHeight = 32, CornerRadius = new CornerRadius(8) };
            var text = new Grid { ColumnSpacing = 8, Padding = ranked ? new Thickness(8, 6, 8, 6) : new Thickness(0, 8, 0, 8) };
            if (ranked)
            {
                double share = InsightSection.Fraction(row, maximum);
                if (share > 0)
                {
                    var track = new Grid { IsHitTestVisible = false };
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star), MinWidth = 6 });
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
                    track.Children.Add(new Border { Background = Series(section.Series), Opacity = 0.18, CornerRadius = new CornerRadius(4) });
                    line.Children.Add(track);
                }
                text.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                text.Children.Add(Label(NumberText.Grouped(++rank), 11));
            }
            else if (items.Children.Count != 0)
            {
                line.BorderThickness = new Thickness(0, 1, 0, 0);
                line.BorderBrush = Brush("Border");
            }
            var values = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 2 };
            values.Children.Add(Label(row.Cells.FirstOrDefault(), ranked ? 13 : 12, ranked ? "SemiBold" : "Regular",
                ranked ? "Foreground" : "Muted"));
            if (row.Cells.Length > 1)
            {
                values.Children.Add(Label(string.Join(" · ", row.Cells.Skip(1)), 11));
            }
            FrameworkElement caption = EntryLabel(row, ranked ? 14 : 12, ranked, navigate);
            if (!string.IsNullOrEmpty(row.Detail))
            {
                var description = new StackPanel { Spacing = 2 };
                description.Children.Add(caption);
                description.Children.Add(Label(row.Detail, 11));
                caption = description;
            }
            var pair = new InsightPair(caption, values, 94, true);
            Grid.SetColumn(pair, text.ColumnDefinitions.Count);
            text.ColumnDefinitions.Add(new ColumnDefinition());
            text.Children.Add(pair);
            line.Children.Add(text);
            items.Children.Add(line);
        }
        return items;
    }

    private FrameworkElement RowLabel(InsightRow row) => EntryLabel(row, 12, false, OnRow);

    private static FrameworkElement EntryLabel(InsightRow row, double size, bool trim, RoutedEventHandler? navigate)
    {
        var label = Label(row.Label, size, "Medium", "Foreground");
        if (trim)
        {
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTipService.SetToolTip(label, row.Label);
        }
        if (row.Link is null || navigate is null)
        {
            return label;
        }
        var button = new HyperlinkButton
        {
            Content = label, Padding = new Thickness(0), Tag = row, HorizontalAlignment = HorizontalAlignment.Left,
            MinHeight = 0, MinWidth = 0, BorderThickness = new Thickness(0),
        };
        AutomationProperties.SetName(button, row.Label);
        button.Click += navigate;
        return button;
    }

    private async void OnRow(object sender, RoutedEventArgs e)
    {
        if (!BusyReading && sender is HyperlinkButton { Tag: InsightRow { Link: { } link } row })
        {
            if (link.History is { } history)
            {
                await OpenAsync(Text("action.history"), null, history);
                return;
            }
            if (link.ItemId is { Length: > 0 } item)
            {
                _detail?.Hide();
                App.Services.GetRequiredService<INavigationService>().NavigateTo(AppRoute.Item, item);
                return;
            }
            if (link.LibraryId is { } library)
            {
                int index = _model.Libraries.ToList().FindIndex(l => l.Id == library);
                if (index >= 0)
                {
                    Libraries.SelectedIndex = index + 1;
                }
                return;
            }
            await OpenAsync(row.Label, link);
        }
    }

    private async void OnHistory(object sender, RoutedEventArgs e) => await OpenAsync(Text("action.history"), null);

    private void OnDialogClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        _dialogVersion++;
        _model.CloseDialog();
    }

    private async Task OpenAsync(string title, InsightLink? link, InsightHistoryFilter? history = null)
    {
        int version = _version;
        int dialog = ++_dialogVersion;
        bool Current() => _active && version == _version && dialog == _dialogVersion;
        try
        {
            var result = await (link is null ? _model.HistoryAsync(filter: history) : _model.DetailAsync(link));
            if (!Current() || result == InsightReport.Empty)
            {
                return;
            }
            var metrics = new StackPanel { Spacing = 16 };
            var sections = new StackPanel { Spacing = 16 };
            Draw(metrics, sections, result);
            // The scroll bar's gutter, as in the other admin dialogs.
            var content = new StackPanel { Spacing = 16, Padding = new Thickness(0, 0, AdminDialogs.Gutter, 0) };
            if (link is not null && result.Scope is { } scope)
            {
                AddDetailActions(content, link, scope, result.Title ?? title);
            }
            else if (link is not null)
            {
                var retry = ActionLink(AppText.Get("common.retry"));
                retry.Click += async (_, _) => await OpenAsync(title, link);
                content.Children.Add(retry);
            }
            else
            {
                AddDirectFilter(content, title, history);
            }
            content.Children.Add(metrics);
            content.Children.Add(sections);
            if (link is null && _model.HasMoreHistory)
            {
                var more = new Button { Content = AppText.Get("web.admin.activity.ipLookup.loadMore"), Style = (Style)Resources["SiloSettingsOutlineButtonStyle"] };
                more.Click += async (_, _) =>
                {
                    if (!Current())
                    {
                        return;
                    }
                    more.IsEnabled = false;
                    try
                    {
                        var page = await _model.HistoryAsync(true);
                        if (!Current() || page == InsightReport.Empty)
                        {
                            return;
                        }
                        if (page.Notice is { } message)
                        {
                            sections.Children.Add(Label(message));
                        }
                        foreach (var section in page.Sections)
                        {
                            sections.Children.Add(Section(section));
                        }
                        more.Visibility = Show(_model.HasMoreHistory);
                    }
                    catch (Exception)
                    {
                        if (Current())
                        {
                            sections.Children.Add(Label(Text("loadError")));
                        }
                    }
                    finally
                    {
                        if (Current())
                        {
                            more.IsEnabled = true;
                        }
                    }
                };
                content.Children.Add(more);
            }
            if (_detail is not null)
            {
                _detail.Title = result.Title ?? title;
                _detail.Content = new ScrollViewer { Content = content, MaxHeight = Math.Max(180, XamlRoot.Size.Height - 220) };
                return;
            }
            _detail = new ContentDialog
            {
                Title = result.Title ?? title,
                Content = new ScrollViewer { Content = content, MaxHeight = Math.Max(180, XamlRoot.Size.Height - 220) },
                CloseButtonText = AppText.Get("web.ui.close"),
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme,
            };
            AdminDialogs.Dress(_detail, 960);
            _detail.Closing += OnDialogClosing;
            try
            {
                await _detail.ShowLocalizedAsync();
            }
            finally
            {
                _detail.Closing -= OnDialogClosing;
                _detail = null;
            }
        }
        catch (Exception)
        {
            if (Current())
            {
                Error.Text = Text("loadError");
                Error.Visibility = Visibility.Visible;
            }
        }
    }
}
