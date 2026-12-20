using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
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
        Background = Brush("Surface"),
        CornerRadius = new CornerRadius(16),
    };

    private void Draw(StackPanel metrics, StackPanel body, InsightReport report)
    {
        metrics.Children.Clear();
        body.Children.Clear();
        if (!string.IsNullOrEmpty(report.Notice))
        {
            var notice = new Grid { ColumnSpacing = 10 };
            notice.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            notice.ColumnDefinitions.Add(new ColumnDefinition());
            notice.Children.Add(new FontIcon { Glyph = "\uE946", FontSize = 14, Foreground = Brush("Muted") });
            var message = Label(report.Notice);
            Grid.SetColumn(message, 1);
            notice.Children.Add(message);
            var banner = Panel(notice, 12);
            banner.BorderBrush = Brush("Border");
            banner.BorderThickness = new Thickness(1);
            metrics.Children.Add(banner);
        }
        if (report.Cards.Length > 0)
        {
            var cards = new ColumnsPanel { Spacing = 12, EvenRows = true, MaxColumns = 4, MinColumnWidth = 206 };
            foreach (var card in report.Cards)
            {
                var content = new StackPanel { Spacing = 4 };
                content.Children.Add(Label(card.Label, 11, "Medium"));
                content.Children.Add(Label(card.Value, 24, "ExtraBold", card.Accent));
                if (!string.IsNullOrWhiteSpace(card.Hint))
                {
                    content.Children.Add(Label(card.Hint));
                }
                cards.Children.Add(Panel(content));
            }
            metrics.Children.Add(cards);
        }
        metrics.Visibility = Show(metrics.Children.Count > 0);
        for (int i = 0; i < report.Sections.Length; i++)
        {
            var section = report.Sections[i];
            if (!section.Wide && i + 1 < report.Sections.Length && !report.Sections[i + 1].Wide)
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
        var stack = new StackPanel { Spacing = 12 };
        if (section.Title.Length > 0)
        {
            var heading = new StackPanel { Spacing = 4 };
            var title = Label(section.Title, 14, "Bold", "Foreground");
            AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            heading.Children.Add(title);
            if (!string.IsNullOrEmpty(section.Hint))
            {
                heading.Children.Add(Label(section.Hint));
            }
            stack.Children.Add(heading);
        }
        if (section.Plots is { Length: > 0 } plots)
        {
            AddChart(stack, plots);
        }
        else if (section.Rows.Length == 0)
        {
            var empty = Label(section.Empty ?? Text("activity.volume.empty"));
            empty.Margin = new Thickness(0, 28, 0, 28);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(empty);
        }
        else if (section.Heatmap)
        {
            stack.Children.Add(Heatmap(section.Rows));
        }
        else if (section.Headers is { } headers)
        {
            stack.Children.Add(Table(headers, section.Rows));
        }
        else
        {
            double max = section.Rows.Max(r => r.Amount ?? 0);
            foreach (var row in section.Rows)
            {
                var item = new StackPanel { Spacing = 6 };
                var line = new Grid { ColumnSpacing = 12 };
                line.ColumnDefinitions.Add(new ColumnDefinition());
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = RowLabel(row);
                line.Children.Add(name);
                var value = Label(row.Cells.FirstOrDefault(), 12, "SemiBold", "Foreground");
                Grid.SetColumn(value, 1);
                line.Children.Add(value);
                item.Children.Add(line);
                if (row.Cells.Length > 1)
                {
                    item.Children.Add(Label(string.Join(" · ", row.Cells.Skip(1)), 11));
                }
                if (row.Amount is { } amount)
                {
                    item.Children.Add(Bar(max > 0 ? amount / max : 0));
                }
                stack.Children.Add(item);
            }
        }
        return Panel(stack, 20);
    }

    private static Border Bar(double fraction)
    {
        var track = new Grid { Height = 6, Background = Brush("SurfaceRaised"), CornerRadius = new CornerRadius(3) };
        double share = Math.Clamp(fraction, 0, 1);
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        track.Children.Add(new Border { Background = Brush("Primary"), CornerRadius = new CornerRadius(3) });
        return new Border { Child = track };
    }

    private FrameworkElement RowLabel(InsightRow row)
    {
        var label = Label(row.Label, 13, "Medium", "Foreground");
        if (row.Link is null)
        {
            return label;
        }
        var button = new HyperlinkButton { Content = label, Padding = new Thickness(0), Tag = row, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(button, row.Label);
        button.Click += OnRow;
        return button;
    }

    private ScrollViewer Table(string[] headers, InsightRow[] rows)
    {
        var stack = new StackPanel { MinWidth = 180 + Math.Max(0, headers.Length - 1) * 104 };
        Grid Line(FrameworkElement first, IEnumerable<string> cells, bool heading = false)
        {
            var grid = new Grid
            {
                ColumnSpacing = 12,
                Padding = new Thickness(4, 10, 4, 10),
                BorderBrush = Brush("Border"),
                BorderThickness = new Thickness(0, 0, 0, 1),
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star) });
            grid.Children.Add(first);
            foreach (string cell in cells)
            {
                var label = Label(cell, heading ? 11 : 12, heading ? "SemiBold" : "Regular", heading ? "Muted" : "Foreground");
                label.TextAlignment = TextAlignment.End;
                Grid.SetColumn(label, grid.ColumnDefinitions.Count);
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.Children.Add(label);
            }
            return grid;
        }
        stack.Children.Add(Line(Label(headers[0], 11, "SemiBold"), headers.Skip(1), true));
        foreach (var row in rows)
        {
            var label = RowLabel(row);
            if (row.Children is not { Length: > 0 } profiles)
            {
                stack.Children.Add(Line(label, row.Cells));
                continue;
            }
            var children = new StackPanel { Visibility = Visibility.Collapsed, Background = Brush("SurfaceRaised") };
            var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var toggle = new Button { Content = "›", Style = (Style)Resources["SiloSettingsGhostButtonStyle"], Padding = new Thickness(6, 0, 6, 0) };
            AutomationProperties.SetName(toggle, AppText.Get("web.admin.insights.people.expandProfiles", ("account", row.Label)));
            toggle.Click += (_, _) =>
            {
                bool open = children.Visibility == Visibility.Collapsed;
                children.Visibility = Show(open);
                toggle.Content = open ? "⌄" : "›";
                AutomationProperties.SetName(toggle, AppText.Get(open ? "web.admin.insights.people.collapseProfiles" : "web.admin.insights.people.expandProfiles", ("account", row.Label)));
            };
            name.Children.Add(toggle);
            name.Children.Add(label);
            stack.Children.Add(Line(name, row.Cells));
            foreach (var profile in profiles)
            {
                var profileName = RowLabel(profile);
                profileName.Margin = new Thickness(28, 0, 0, 0);
                children.Children.Add(Line(profileName, profile.Cells));
            }
            stack.Children.Add(children);
        }
        return new ScrollViewer
        {
            Content = stack,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsTabStop = false,
        };
    }

    private async void OnRow(object sender, RoutedEventArgs e)
    {
        if (sender is HyperlinkButton { Tag: InsightRow { Link: { } link } row })
        {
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

    private async Task OpenAsync(string title, InsightLink? link)
    {
        int version = _version;
        int dialog = ++_dialogVersion;
        bool Current() => _active && version == _version && dialog == _dialogVersion;
        try
        {
            var result = await (link is null ? _model.HistoryAsync() : _model.DetailAsync(link));
            if (!Current() || result == InsightReport.Empty)
            {
                return;
            }
            var metrics = new StackPanel { Spacing = 16 };
            var sections = new StackPanel { Spacing = 16 };
            Draw(metrics, sections, result);
            var content = new StackPanel { Spacing = 16 };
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
                await _detail.ShowAsync();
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
