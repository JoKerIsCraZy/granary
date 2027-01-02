using System.Globalization;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using static Granary.Core.ViewModels.Admin.DownloadStorageText;

namespace Granary.App.Views.Admin;

public sealed partial class AdminDownloadsView
{
    private static Brush Paint(string key) => (Brush)Application.Current.Resources[key];
    private static SolidColorBrush Color(byte r, byte g, byte b) =>
        new(Windows.UI.Color.FromArgb(255, r, g, b));

    private static TextBlock Label(string value, int size = 13, bool muted = false, bool bold = false) => new()
    {
        Text = value,
        Foreground = Paint(muted ? "SiloMutedBrush" : "SiloForegroundBrush"),
        FontSize = size,
        FontFamily = (FontFamily)Application.Current.Resources[bold ? "SiloFontSemiBold" : "SiloFontRegular"],
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static StackPanel Lines(string title, string? subtitle = null)
    {
        var stack = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(Label(title, bold: true));
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            stack.Children.Add(Label(subtitle, 12, muted: true));
        }
        return stack;
    }

    // An icon without a label is all the button shows: its caller names it.
    private Button Action(string label, Func<Task> click, bool enabled = true, string style = "AdminSmallOutlineButtonStyle",
        string? icon = null, double iconSize = 14)
    {
        var button = new Button
        {
            Content = label,
            IsEnabled = enabled,
            Style = (Style)Resources[style],
            Padding = new Thickness(10, 6, 10, 6),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (icon is not null && label.Length > 0)
        {
            AdminIcon.Put(button, icon, label, iconSize, iconSize < 14 ? 4 : 6);
        }
        else if (icon is not null)
        {
            button.Content = AdminIcon.Draw(icon, iconSize);
        }
        button.Click += async (_, _) =>
        {
            if (_active && ViewModel.Ready)
            {
                await click();
            }
        };
        return button;
    }

    private static Border Card(UIElement body, int padding = 16) => new()
    {
        Background = Paint("SiloSurfaceBrush"),
        BorderBrush = Paint("SiloSettingsHairlineBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(padding),
        Child = body,
    };

    private static Grid Tiles(int columns, params FrameworkElement[] children)
    {
        var grid = new Grid { RowSpacing = 12, ColumnSpacing = 12 };
        for (int i = 0; i < columns; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
        }
        for (int i = 0; i < children.Length; i++)
        {
            if (i % columns == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            Grid.SetColumn(children[i], i % columns);
            Grid.SetRow(children[i], i / columns);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    private static Border Stat(string label, string value, string hint, Brush? accent = null, FrameworkElement? link = null)
    {
        var body = new StackPanel { Spacing = 5 };
        body.Children.Add(Label(label, 12, true));
        var number = Label(value, 22, bold: true);
        if (accent is not null)
        {
            number.Foreground = accent;
        }
        body.Children.Add(number);
        body.Children.Add(link ?? Label(hint, 12, true));
        return Card(body);
    }

    // Same columns for headings and rows. Below the desktop breakpoint each row becomes a labelled card.
    private StackPanel Table(params (string Heading, double Width)[] cols)
    {
        var rows = new StackPanel { Tag = cols, Spacing = _columns < 4 ? 10 : 0 };
        if (_columns >= 4)
        {
            rows.Children.Add(Columns(cols, cols.Select(c => (FrameworkElement)Label(c.Heading, 11, true, true)).ToArray()));
            ContentRows.Children.Add(Card(rows, 0));
        }
        else
        {
            ContentRows.Children.Add(rows);
        }
        return rows;
    }

    private static Grid Columns((string Heading, double Width)[] cols, FrameworkElement[] items)
    {
        var grid = new Grid
        {
            ColumnSpacing = 10,
            Padding = new Thickness(12, 10, 12, 10),
            BorderBrush = Paint("SiloSettingsHairlineBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
        };
        for (int i = 0; i < cols.Length; i++)
        {
            var width = cols[i].Width;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Abs(width),
                width < 0 ? GridUnitType.Pixel : GridUnitType.Star) });
            Grid.SetColumn(items[i], i);
            grid.Children.Add(items[i]);
        }
        return grid;
    }

    private void Row(StackPanel table, params FrameworkElement[] cells)
    {
        var cols = ((string Heading, double Width)[])table.Tag;
        if (_columns >= 4)
        {
            table.Children.Add(Columns(cols, cells));
            return;
        }
        var stack = new StackPanel { Spacing = 8 };
        for (int i = 0; i < cells.Length; i++)
        {
            if (cols[i].Heading.Length > 0)
            {
                stack.Children.Add(Label(cols[i].Heading, 11, true));
            }
            stack.Children.Add(cells[i]);
        }
        table.Children.Add(Card(stack));
    }

    private CheckBox Check(string id, string title, bool enabled)
    {
        var box = new CheckBox
        {
            MinWidth = 26,
            Padding = new Thickness(0),
            IsEnabled = enabled,
            IsChecked = ViewModel.Chosen.Contains(id),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, title);
        box.Click += (_, _) =>
        {
            ViewModel.Select(id, box.IsChecked == true);
            box.IsChecked = ViewModel.Chosen.Contains(id);
            DrawTools();
        };
        return box;
    }

    private static readonly (string Value, string Label)[] Reasons =
    [
        ("cache_expired", "cacheExpired"), ("budget", "budget"), ("disk_ceiling", "diskCeiling"),
        ("admin_delete", "adminDelete"), ("untracked", "untracked"), ("missing", "missing"),
        ("revoked", "revoked"), ("device_removed", "deviceRemoved"),
    ];

    private void BuildFilters()
    {
        if (Query.Tab is "files" or "devices" or "preparation")
        {
            string prompt = T(Query.Tab switch
            {
                "files" => "preparedFiles.search", "devices" => "deviceCopies.search", _ => "preparation.filter.placeholder",
            });
            _search = new TextBox
            {
                Text = Query.Search ?? "", PlaceholderText = prompt, MaxLength = 200,
                Style = (Style)Resources["AdminTextBoxStyle"],
            };
            AutomationProperties.SetName(_search, prompt);
            _search.TextChanged += (sender, _) =>
            {
                if (_building || !_active || !ReferenceEquals(sender, _search))
                {
                    return;
                }
                _pending = true;
                _delay.Stop();
                _delay.Start();
            };
            Filters.Children.Add(new AdminSearchBox(_search));
        }
        if (Query.Tab == "history")
        {
            Select(T("history.reasonLabel"), Query.Kind,
                [("", T("history.everyReason")), .. Reasons.Select(k => (k.Value, T("presentation.reason." + k.Label)))],
                value => Query with { Kind = value });
        }
        if (Query.Tab is "files" or "history")
        {
            var places = (ViewModel.Storage?.Locations ?? []).Select(l => (l.Key, l.Name)).ToList();
            places.Insert(0, ("", T(Query.Tab == "files" ? "preparedFiles.allLocations" : "history.allLocations")));
            if (Query.Tab == "history")
            {
                places.Add(("device", T("history.devices")));
            }
            Select(T(Query.Tab == "files" ? "preparedFiles.locationFilter" : "history.locationLabel"), Query.Location,
                places.ToArray(), value => Query with { Location = value });
        }
        switch (Query.Tab)
        {
            case "files":
                Select(T("preparedFiles.stateFilter"), Query.Kind,
                    [("", T("preparedFiles.state.all")), ("cached", T("preparedFiles.state.cached")),
                    ("in_use", T("preparedFiles.state.inUse")), ("expired", T("preparedFiles.state.expired"))],
                    value => Query with { Kind = value });
                Select(T("preparedFiles.formatFilter"), Query.Format,
                    [("", T("preparedFiles.allFormats")), ("remux", T("preparedFiles.formatRemux")), ("transcode", T("preparedFiles.formatTranscode"))],
                    value => Query with { Format = value });
                Select(T("preparedFiles.sortFilter"), Query.Sort,
                    [("size", T("preparedFiles.sort.size")), ("last_used", T("preparedFiles.sort.lastUsed")), ("created", T("preparedFiles.sort.created"))],
                    value => Query with { Sort = value });
                break;
            case "history":
                Select(T("history.whenLabel"), Query.Days.ToString(CultureInfo.InvariantCulture),
                    [.. new[] { 1, 7, 30, 0 }.Select(d => (d.ToString(CultureInfo.InvariantCulture),
                        d == 0 ? T("history.allKept") : T("history.lastDays", ("count", d))))],
                    value => Query with { Days = int.Parse(value, CultureInfo.InvariantCulture) });
                break;
            case "devices":
                Select(T("deviceCopies.sort"), Query.Sort,
                    [("last_seen", T("deviceCopies.sortLastSeen")), ("size", T("deviceCopies.sortSize"))],
                    value => Query with { Sort = value });
                int days = ViewModel.Storage?.StaleDeviceDays ?? 14;
                var stale = new CheckBox { IsChecked = Query.Stale, Content = T("deviceCopies.staleFilter",
                    ("days", days), ("days_text", AppText.Number(days))) };
                stale.Click += async (_, _) =>
                {
                    if (ViewModel.Ready)
                    {
                        await FilterAsync(Query with { Stale = stale.IsChecked == true });
                    }
                    else
                    {
                        stale.IsChecked = Query.Stale;
                    }
                };
                Filters.Children.Add(stale);
                break;
        }
    }

    private Task FilterAsync(DownloadQuery next) => OpenAsync(next with { Search = _search?.Text.Trim() });

    private void Select(string label, string? value, (string Id, string Text)[] options, Func<string, DownloadQuery> update)
    {
        var field = new ComboBox { Style = (Style)Resources["AdminSelectStyle"], MaxWidth = 264 };
        AutomationProperties.SetName(field, label);
        foreach (var option in options)
        {
            field.Items.Add(option.Text);
        }
        field.SelectedIndex = Math.Max(0, Array.FindIndex(options, item => item.Id == value));
        int last = field.SelectedIndex;
        field.SelectionChanged += async (_, _) =>
        {
            if (_building || field.SelectedIndex < 0 || field.SelectedIndex == last)
            {
                return;
            }
            if (!ViewModel.Ready)
            {
                field.SelectedIndex = last;
                return;
            }
            last = field.SelectedIndex;
            await FilterAsync(update(options[last].Id));
        };
        Filters.Children.Add(field);
    }

    private async Task<bool> ConfirmAsync(string title, UIElement body, string primary, Func<bool>? valid = null, Action<ContentDialog>? configure = null)
    {
        if (!_active || !ViewModel.Ready || _dialog is not null || XamlRoot is null)
        {
            return false;
        }
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = title,
            PrimaryButtonText = primary,
            CloseButtonText = primary.Length > 0 ? AppText.Get("common.cancel") : T("location.close"),
            DefaultButton = ContentDialogButton.Close,
            Content = new ScrollViewer
            {
                Content = body, MaxHeight = Math.Max(160, XamlRoot.Size.Height - 230),
                HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
        };
        AdminDialogs.Dress(dialog, AdminDialogs.Default);
        configure?.Invoke(dialog);
        if (valid is not null)
        {
            dialog.PrimaryButtonClick += (_, e) => e.Cancel = !valid();
        }
        _dialog = dialog;
        try
        {
            var response = await dialog.ShowLocalizedAsync();
            return _active && ViewModel.Ready && response == ContentDialogResult.Primary;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
        finally
        {
            _dialog = null;
        }
    }
}
