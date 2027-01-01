using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminDevicesView
{
    private readonly Dictionary<string, Button> _pivots = [];
    private readonly Dictionary<string, Button> _saved = [];
    private readonly Dictionary<string, CheckBox> _checks = [];
    private readonly Dictionary<string, TextBlock> _counts = [];
    private Button _all = null!;
    private Button _custom = null!;

    private void BuildFilters()
    {
        foreach (string key in new[] { "user", "platform", "activity" })
        {
            var button = ActionButton(Text("groupBy." + key));
            button.Click += (_, _) => Queue(_filter with { GroupBy = key });
            Grouping.Children.Add(button);
            _pivots[key] = button;
        }
        _all = ActionButton(Text("scope.allDevices"));
        _custom = ActionButton(Text("scope.withOverrides"));
        _all.Click += (_, _) => Queue(_filter with { OverridesOnly = false });
        _custom.Click += (_, _) => Queue(_filter with { OverridesOnly = true });
        DeviceScope.Children.Add(_all);
        DeviceScope.Children.Add(_custom);
        Section("savedViews", DeviceFleet.Views);
        Section("platform", DeviceFleet.Platforms);
        Section("overrideCount", DeviceFleet.Ranges);
        Section("lastSeen", DeviceFleet.Ages);

        void Section(string section, IReadOnlyList<string> options)
        {
            var rows = new StackPanel { Spacing = 3, Padding = new Thickness(8, 0, 8, 6) };
            string title = AppText.Upper(Text("filters." + section));
            var clear = ActionButton(Text("filters.clear"));
            clear.MinHeight = 22;
            clear.Padding = new Thickness(4, 1, 4, 1);
            AutomationProperties.SetName(clear, title + " · " + Text("filters.clear"));
            clear.Click += (_, _) => Queue(section switch
            {
                "savedViews" => _filter with { View = "" },
                "platform" => _filter with { Platforms = null },
                "overrideCount" => _filter with { Ranges = null },
                _ => _filter with { Ages = null },
            });
            rows.Children.Add(Pair(Label(title, 11, muted: true, strong: true), clear));
            foreach (string key in options)
            {
                string name = section == "platform" ? AppText.Get($"web.common.devicePlatform.kind.{key}")
                    : key is "1-2" or "3-5" or "6+" ? key : Text("filters." + key);
                var count = Label("", 11, muted: true);
                _counts[key] = count;
                if (section == "savedViews")
                {
                    var line = AdminIcon.Line(AdminIcons.DeviceView(key), Label(name, 12),
                        brush: Paint(key == "anomalies" ? "SiloDestructiveBrush" : "SiloMutedBrush"), spacing: 8);
                    var button = ActionButton(Pair(line, count), name);
                    button.HorizontalAlignment = HorizontalAlignment.Stretch;
                    button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    button.Click += (_, _) => Queue(_filter with { View = _filter.View == key ? "" : key });
                    _saved[key] = button;
                    rows.Children.Add(button);
                }
                else
                {
                    var check = new CheckBox
                    {
                        Content = name, FontSize = 12, MinWidth = 0, MinHeight = 30, CornerRadius = new CornerRadius(3),
                        // WinUI's own padding hangs the text from the top of the box, for a larger font.
                        Padding = new Thickness(8, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center,
                    };
                    _checks[key] = check;
                    check.Click += (_, _) =>
                    {
                        string[] selected = options.Where(k => _checks[k].IsChecked == true).ToArray();
                        Queue(section switch
                        {
                            "platform" => _filter with { Platforms = selected },
                            "overrideCount" => _filter with { Ranges = selected },
                            _ => _filter with { Ages = selected },
                        });
                    };
                    rows.Children.Add(Pair(check, count));
                }
            }
            Facets.Children.Add(rows);
        }
    }

    private void DrawFilters()
    {
        var totals = ViewModel.Totals;
        foreach (var (key, button) in _pivots)
        {
            Highlight(button, _filter.GroupBy == key);
        }
        foreach (var (key, button) in _saved)
        {
            Highlight(button, _filter.View == key);
        }
        foreach (var (key, check) in _checks)
        {
            check.IsChecked = _filter.Platforms?.Contains(key) == true || _filter.Ranges?.Contains(key) == true || _filter.Ages?.Contains(key) == true;
        }
        foreach (var (key, count) in _counts)
        {
            count.Text = AdminText.Count(ViewModel.Facets.Count(key));
        }
        _all.Content = Text("scope.allDevices") + "   " + AdminText.Count(totals.Devices);
        _custom.Content = Text("scope.withOverrides") + "   " + AdminText.Count(totals.WithOverrides);
        Highlight(_all, !_filter.OverridesOnly);
        Highlight(_custom, _filter.OverridesOnly);
        Stats.Children.Clear();
        Stat("users", totals.Users);
        Stat("devices", totals.Devices);
        Stat("profiles", totals.Profiles);
        Stat("overrides", totals.Overrides);
        if (totals.Count("anomalies") > 0)
        {
            Stat("anomalies", totals.Count("anomalies"));
        }

        // Thin the ordered distribution to the same 28 slots as Silo without allocating one item per device.
        Histogram.Children.Clear();
        int max = totals.Density.Count > 0 ? Math.Max(1, totals.Density[0].Overrides) : 1;
        const int bars = 28;
        int index = 0;
        long start = 0;
        for (long i = 0; i < bars; i++)
        {
            long position = totals.Devices <= bars ? i : (long)((double)i * totals.Devices / bars);
            while (index < totals.Density.Count && position >= start + totals.Density[index].Devices)
            {
                start += totals.Density[index++].Devices;
            }
            int n = index < totals.Density.Count ? totals.Density[index].Overrides : 0;
            Histogram.Children.Add(new Border
            {
                Width = 3,
                Height = 24 * Math.Max(n > 0 ? 0.16 : 0.06, (double)n / max),
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = Paint(n >= 0.6 * max ? "SiloForegroundBrush" : n > 0 ? "SiloMutedBrush" : "SiloBorderBrush"),
                Opacity = n >= 0.6 * max ? 0.85 : n > 0 ? 0.7 : 0.6,
                CornerRadius = new CornerRadius(1),
            });
        }

        void Stat(string key, long count)
        {
            var box = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            var number = Label(AdminText.Count(count), 14, strong: true);
            if (key == "anomalies")
            {
                number.Foreground = Paint("SiloDestructiveBrush");
            }
            box.Children.Add(number);
            box.Children.Add(Label(AppText.Get($"web.admin.devices.stats.{key}", "count", count), 12, muted: true));
            Stats.Children.Add(box);
        }
    }

    private void DrawDirectory()
    {
        long shown = ViewModel.More ? ViewModel.Totals.Devices : ViewModel.Groups.Sum(g => g.Count);
        CountLabel.Text = AppText.Upper(string.Concat(AppText.Runs("web.admin.devices.list.countOfTotal",
            ("count", shown), ("count_text", AdminText.Count(shown)), ("total", AdminText.Count(ViewModel.Totals.Devices))).Select(r => r.Text)));
        ClearAll.Visibility = _filter.Query.Length > 0 || _filter.OverridesOnly || _filter.View.Length > 0 ||
            _filter.Platforms is { Count: > 0 } || _filter.Ages is { Count: > 0 } || _filter.Ranges is { Count: > 0 }
                ? Visibility.Visible : Visibility.Collapsed;
        Groups.Children.Clear();
        if (ViewModel.Groups.Count == 0)
        {
            string hint = ViewModel.Totals.Devices == 0 ? "empty.noDevices" : "empty.noMatch";
            var empty = new StackPanel { Padding = new Thickness(18, 46, 18, 46), Spacing = 8 };
            empty.Children.Add(Label(Text(hint + "Title"), 14, strong: true));
            empty.Children.Add(Label(Text(hint + "Body"), muted: true));
            Groups.Children.Add(empty);
        }
        foreach (var group in ViewModel.Groups)
        {
            var box = new StackPanel
            {
                Padding = new Thickness(6, 5, 6, 5),
                BorderBrush = Paint("SiloSettingsHairlineBrush"),
                BorderThickness = new Thickness(0, 0, 0, 1),
            };
            var name = AdminIcon.Line(group.Expanded ? "ChevronDown" : "ChevronRight", Label(group.Title, strong: true), 12, Paint("SiloMutedBrush"));
            var head = ActionButton(Pair(name, Label(group.Meta, 10, muted: true)), group.Title + " · " + group.Meta);
            head.HorizontalAlignment = head.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            head.Click += async (_, _) =>
            {
                if (!ViewModel.Ready)
                {
                    return;
                }
                await ViewModel.ToggleAsync(group);
                Restore("group/" + group.Key);
            };
            head.Tag = "group/" + group.Key;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            if (group.Anomalies > 0)
            {
                var number = Label(AdminText.Count(group.Anomalies), 11);
                number.Foreground = Paint("SiloDestructiveBrush");
                // What the icon says is counted, for a screen reader.
                AutomationProperties.SetName(number, number.Text + " " + AppText.Get("web.admin.devices.stats.anomalies", "count", group.Anomalies));
                actions.Children.Add(AdminIcon.Line("AlertTriangle", number, 10, Paint("SiloDestructiveBrush"), 4));
            }
            if (group.UserId is { } id)
            {
                var user = ActionButton(new FontIcon { Glyph = "\uE8A7", FontSize = 12 },
                    AppText.Get("web.admin.devices.group.open", "name", group.Title), "AdminRowIconButtonStyle");
                user.Click += (_, _) => UserRequested?.Invoke(id);
                actions.Children.Add(user);
            }
            box.Children.Add(Pair(head, actions));
            if (group.Expanded)
            {
                foreach (var row in group.Devices)
                {
                    box.Children.Add(DeviceButton(row));
                }
            }
            Groups.Children.Add(box);
        }
    }

    private Button DeviceButton(RegisteredDevice row)
    {
        var identity = new StackPanel { Spacing = 3 };
        var title = Label(row.Name, strong: true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.MaxLines = 1;
        identity.Children.Add(title);
        identity.Children.Add(Label(string.Join(" · ", new[] { row.Device.DevicePlatform, row.Version, row.LastUpdate }
            .Where(v => !string.IsNullOrWhiteSpace(v))), 11, muted: true));
        var trend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        int count = row.Device.OverrideCount;
        for (int i = 0; i < 5; i++)
        {
            trend.Children.Add(new Border
            {
                Width = 3, Height = 12, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(1),
                Background = Paint(i >= count ? "SiloBorderBrush" : "SiloForegroundBrush"),
                Opacity = 0.85,
            });
        }
        trend.Children.Add(Label(" " + AdminText.Count(count), 12, muted: true));
        string glyph = row.Platform switch { "tv" => "\uE7F4", "mobile" => "\uE8EA", "tablet" => "\uE70A", "desktop" => "\uE7F8", _ => "\uE772" };
        var grid = Pair(identity, trend);
        grid.Margin = new Thickness(32, 0, 0, 0);
        var body = new Grid();
        body.Children.Add(new FontIcon { Glyph = glyph, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 18,
            Foreground = Paint(row.Anomaly ? "SiloDestructiveBrush" : "SiloMutedBrush") });
        body.Children.Add(grid);
        var button = ActionButton(body, row.Name + " · " + row.Owner + " · " + row.PlatformName);
        button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Tag = (row.Device.UserId, row.Device.DeviceId);
        if (row.Anomaly)
        {
            ToolTipService.SetToolTip(button, row.Explanation);
        }
        if (ViewModel.Selected is { } current && current.UserId == row.Device.UserId && current.DeviceId == row.Device.DeviceId)
        {
            button.Background = WebBadge.Fill(BadgeTone.Secondary);
            button.BorderBrush = Paint("SiloForegroundBrush");
            button.BorderThickness = new Thickness(2, 0, 0, 0);
        }
        button.Click += async (_, _) =>
        {
            if (!ViewModel.Ready)
            {
                return;
            }
            await ViewModel.SelectAsync(row);
            if (!_active)
            {
                return;
            }
            DetailScroll.ChangeView(null, 0, null, true);
            Restore(button.Tag);
            if (Grid.GetRow(DetailsCard) > 0)
            {
                DetailsCard.StartBringIntoView();
            }
        };
        return button;
    }

    private void Restore(object tag)
    {
        if (!_active)
        {
            return;
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_active)
            {
                return;
            }
            foreach (var section in Groups.Children.OfType<StackPanel>())
            {
                foreach (var child in section.Children)
                {
                    var button = child as Button ?? (child as Grid)?.Children.OfType<Button>().FirstOrDefault();
                    if (button is not null && Equals(button.Tag, tag))
                    {
                        button.Focus(FocusState.Programmatic);
                        return;
                    }
                }
            }
        });
    }
}
