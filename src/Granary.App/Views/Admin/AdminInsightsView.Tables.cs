using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Granary.App.Views.Admin;

public sealed partial class AdminInsightsView
{
    private readonly HashSet<string> _expandedUsers = [];

    private HyperlinkButton ActionLink(string label, string? name = null, string? icon = null)
    {
        var link = new HyperlinkButton
        {
            Content = icon is null ? Label(label, 12, "Medium", "Foreground")
                : AdminIcon.Line(icon, Label(label, 12, "Medium", "Foreground"), brush: Brush("Foreground")),
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(0),
            MinHeight = 24,
            MinWidth = 0,
        };
        AutomationProperties.SetName(link, name ?? label);
        return link;
    }

    private HyperlinkButton HistoryLink(InsightHistoryFilter filter, string? text = null, string? icon = null)
    {
        var link = ActionLink(text ?? Text("openHistory"), icon: icon);
        link.Click += async (_, _) =>
        {
            if (!BusyReading)
            {
                await OpenAsync(Text("action.history"), null, filter);
            }
        };
        return link;
    }

    private static SolidColorBrush Tint(Brush brush, byte opacity)
    {
        var color = ((SolidColorBrush)brush).Color;
        return new SolidColorBrush(Color.FromArgb(opacity, color.R, color.G, color.B));
    }

    private static Border Badge(string text)
    {
        bool jellyfin = text == AppText.Get("web.player.jellyfinSession.label");
        bool direct = text == AppText.Get("web.player.routeBadge.siloDirect");
        bool active = text == Text("downloads.active");
        var color = jellyfin ? new SolidColorBrush(Color.FromArgb(255, 170, 92, 195))
            : Brush(text == Text("people.liveBadge") ? "Success" : text == Text("downloads.atPlaybackSpeed") ? "Warning"
                : direct ? "Primary" : active ? "Foreground" : "Muted");
        var label = Label(text, 10, "SemiBold");
        label.Foreground = color;
        var badge = new Border
        {
            Child = label,
            Padding = new Thickness(6, 2, 6, 2),
            Background = active ? null : Tint(color, 32),
            BorderBrush = active ? Brush("Border") : Tint(color, 60),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
        };
        if (jellyfin || direct)
        {
            ToolTipService.SetToolTip(badge, AppText.Get(jellyfin ? "web.player.jellyfinSession.title" : "web.player.routeBadge.siloDirectTitle"));
        }
        return badge;
    }

    private FrameworkElement TableName(InsightSection section, InsightRow row, StackPanel? children, bool profile)
    {
        var line = new Grid { ColumnSpacing = 6 };
        if (section.People)
        {
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(profile ? 40 : 24) });
            if (children is not null && row.Link?.UserId is { } id)
            {
                var toggle = new Button
                {
                    Style = (Style)Resources["SiloSettingsGhostButtonStyle"],
                    MinWidth = 24, MinHeight = 24, Padding = new Thickness(3),
                };
                void Display(bool open)
                {
                    children.Visibility = Show(open);
                    toggle.Content = new FontIcon { Glyph = open ? "\uE70D" : "\uE76C", FontSize = 12, MirroredWhenRightToLeft = true };
                    AutomationProperties.SetName(toggle, AppText.Get(
                        open ? "web.admin.insights.people.collapseProfiles" : "web.admin.insights.people.expandProfiles",
                        ("account", row.Label)));
                }
                Display(_expandedUsers.Contains(id));
                toggle.Click += (_, _) =>
                {
                    if (!_expandedUsers.Remove(id))
                    {
                        _expandedUsers.Add(id);
                    }
                    Display(_expandedUsers.Contains(id));
                };
                line.Children.Add(toggle);
            }
        }
        var content = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var name = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 2 };
        if (section.People && !profile && row.Link?.UserId is { } user)
        {
            var account = ActionLink(row.Label);
            account.Click += (_, _) => RequestUser(user);
            name.Children.Add(account);
        }
        else
        {
            name.Children.Add(RowLabel(row));
        }
        foreach (var badge in row.Badges ?? [])
        {
            name.Children.Add(Badge(badge));
        }
        content.Children.Add(name);
        if (!string.IsNullOrEmpty(row.Detail))
        {
            content.Children.Add(Label(row.Detail, 11));
        }
        Grid.SetColumn(content, line.ColumnDefinitions.Count);
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(content);
        return line;
    }

    private FrameworkElement MatrixValue(InsightRow row, int i)
    {
        var count = row.Counts?[i];
        if (string.IsNullOrEmpty(count))
        {
            var missing = Label(AdminText.None);
            missing.HorizontalAlignment = HorizontalAlignment.Center;
            return missing;
        }
        var values = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center };
        var value = Label(row.Cells[i], 12, "Bold", "Foreground");
        var number = Label(count, 10);
        value.HorizontalAlignment = number.HorizontalAlignment = HorizontalAlignment.Center;
        values.Children.Add(value);
        values.Children.Add(number);
        if (row.CellHistory?.ElementAtOrDefault(i) is not { } history)
        {
            values.HorizontalAlignment = HorizontalAlignment.Right;
            return values;
        }
        double rate = row.Values![i];
        var color = Brush(rate >= 0.85 ? "Success" : rate >= 0.5 ? "Warning" : "Destructive");
        value.Foreground = number.Foreground = color;
        number.Opacity = 0.84;
        var cell = new Button
        {
            Style = (Style)Resources["SiloSettingsGhostButtonStyle"],
            Background = Tint(color, 38), BorderBrush = Tint(color, 64), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Content = values, HorizontalAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(8, 4, 8, 4), MinWidth = 72,
        };
        string tooltip = row.Tooltips![i];
        ToolTipService.SetToolTip(cell, tooltip);
        AutomationProperties.SetName(cell, tooltip);
        cell.Click += async (_, _) =>
        {
            if (!BusyReading)
            {
                await OpenAsync(Text("action.history"), null, history);
            }
        };
        return cell;
    }

    private static Grid ShareBar(string text, double amount)
    {
        double share = double.IsFinite(amount) ? Math.Clamp(amount, 0, 1) : 0;
        var group = new Grid { ColumnSpacing = 8 };
        group.ColumnDefinitions.Add(new ColumnDefinition());
        group.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var track = new Grid { Background = Brush("Border"), CornerRadius = new CornerRadius(3), Height = 6 };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        track.Children.Add(new Border { Background = Brush("Primary"), CornerRadius = new CornerRadius(3) });
        group.Children.Add(track);
        var label = Label(text, 12, "Medium", "Foreground");
        Grid.SetColumn(label, 1);
        group.Children.Add(label);
        return group;
    }

    private FrameworkElement TableCell(InsightSection section, InsightRow row, int i)
    {
        if (section.Matrix)
        {
            return MatrixValue(row, i);
        }
        if (section.ShareColumn == i && row.Share is { } share)
        {
            return ShareBar(row.Cells[i], share);
        }
        if (row.Stacked?.ElementAtOrDefault(i) is { } lines)
        {
            return StackedCell(lines, HorizontalAlignment.Right);
        }
        var label = Label(row.Cells[i], 12, "Regular", "Foreground");
        label.TextAlignment = TextAlignment.End;
        if (row.Tooltips?.ElementAtOrDefault(i) is { Length: > 0 } tooltip)
        {
            ToolTipService.SetToolTip(label, tooltip);
        }
        return label;
    }

    private FrameworkElement Heading(string text, int column, InsightSection section)
    {
        var label = Label(text, 12, "Medium");
        label.TextAlignment = column == 0 ? TextAlignment.Start : section.Matrix && column < section.Headers!.Length - 1
            ? TextAlignment.Center : TextAlignment.End;
        if (!section.People || column == 0 || column > AccountSorts.Length)
        {
            return label;
        }
        int index = column - 1;
        bool sorted = index == _sortIndex;
        // The name still says the order, which the icon only shows.
        string order = sorted ? _ascending ? " ↑" : " ↓" : " ↕";
        var line = AdminIcon.Line(sorted ? _ascending ? "ArrowUp" : "ArrowDown" : "ArrowUpDown", label, 12, Brush(sorted ? "Primary" : "Muted"), 4);
        line.IsTrailing = true;
        var button = new Button
        {
            Content = line, Style = (Style)Resources["SiloSettingsGhostButtonStyle"],
            Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 0,
        };
        button.Click += async (_, _) =>
        {
            _ascending = index == _sortIndex && !_ascending;
            _sortIndex = index;
            await LoadAsync();
        };
        AutomationProperties.SetName(button, text + order);
        return button;
    }

    private static ScrollView Sideways(StackPanel table)
    {
        var scroller = new ScrollView { Content = table };
        SidewaysTable.SetLeastWidth(scroller, table.MinWidth);
        return scroller;
    }

    private ScrollView Table(string[] headers, InsightSection section)
    {
        double minimum = section.Matrix ? 86 : headers.Length <= 4 ? 88 : 102;
        var stack = new StackPanel { MinWidth = 160 + Math.Max(0, headers.Length - 1) * minimum + (section.People ? 88 : 0) };
        Grid Line(InsightRow? row, StackPanel? children = null, bool profile = false)
        {
            var grid = new Grid
            {
                ColumnSpacing = 12, Padding = new Thickness(4, section.Matrix ? 6 : 10, 4, section.Matrix ? 6 : 10),
                BorderBrush = Brush("Border"), BorderThickness = new Thickness(0, 0, 0, 1),
            };
            for (int i = 0; i < headers.Length; i++)
            {
                double width = i == 0 ? 1.8 : (section.People && i == headers.Length - 1) || section.ShareColumn == i - 1 ? 1.5 : 1;
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
                if (row is null)
                {
                    var head = Heading(headers[i], i, section);
                    Grid.SetColumn(head, i);
                    grid.Children.Add(head);
                }
            }
            if (row is null)
            {
                return grid;
            }
            grid.Children.Add(TableName(section, row, children, profile));
            int column = 1;
            for (int i = 0; i < row.Cells.Length && column < headers.Length; i++)
            {
                var cell = TableCell(section, row, i);
                int span = i == 1 ? Math.Clamp(row.Span ?? 1, 1, headers.Length - column) : 1;
                Grid.SetColumn(cell, column);
                Grid.SetColumnSpan(cell, span);
                grid.Children.Add(cell);
                column += span;
            }
            if (section.People)
            {
                var links = new WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 2, HorizontalAlignment = HorizontalAlignment.Right };
                var details = ActionLink(Text("people.action.details"), AppText.Get("web.admin.insights.people.action.detailsFor", ("name", row.Label)));
                details.Tag = row;
                details.Click += OnRow;
                links.Children.Add(details);
                if (row.History is { } scope)
                {
                    links.Children.Add(HistoryLink(scope));
                }
                Grid.SetColumn(links, headers.Length - 1);
                grid.Children.Add(links);
            }
            return grid;
        }

        stack.Children.Add(Line(null));
        foreach (var row in section.Rows)
        {
            var children = row.Children is { Length: > 0 } ? new StackPanel() : null;
            stack.Children.Add(Line(row, children));
            if (children is not null)
            {
                foreach (var child in row.Children!)
                {
                    children.Children.Add(Line(child, profile: true));
                }
                stack.Children.Add(children);
            }
        }
        return Sideways(stack);
    }
}
