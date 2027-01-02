using Granary.App.Views.Admin;
using Granary.App.Controls;
using Granary.Core.Api.Home;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Settings;

public sealed partial class HomeScreenSettingsView
{
    private static string Rows(string key, params (string Key, object? Value)[] args) => AppText.Get($"web.home.rows.{key}", args);
    private static string Settings(string key, params (string Key, object? Value)[] args) => AppText.Get($"web.settings.homeScreen.{key}", args);
    private static string Form(string key, params (string Key, object? Value)[] args) => AppText.Get($"web.home.addRow.{key}", args);
    private static string Layout(string key, params (string Key, object? Value)[] args) => AppText.Get($"web.home.layout.{key}", args);
    private static string Tv(string key) => AppText.Get($"granary.home.onNow.{key}");
    private static Visibility Show(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
    private static Brush BrushFor(string key) => (Brush)Application.Current.Resources[key];
    private static FontIcon Icon(string glyph, double size = 15) => new() { Glyph = glyph, FontSize = size };
    private static TextBlock Text(string value, int size = 13, bool muted = false, bool bold = false) => new()
    {
        Text = value, TextWrapping = TextWrapping.Wrap, FontSize = size,
        FontFamily = (FontFamily)Application.Current.Resources[bold ? "SiloFontSemiBold" : "SiloFontRegular"],
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        Foreground = BrushFor(muted ? "SiloMutedBrush" : "SiloForegroundBrush"),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static StackPanel Stack(params UIElement[] children)
    {
        var stack = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }
        return stack;
    }

    private static StackPanel Lines(string title, string? description = null)
    {
        var body = Stack(Text(title, 14, bold: true));
        body.Spacing = 4;
        if (!string.IsNullOrWhiteSpace(description))
        {
            body.Children.Add(Text(description, muted: true));
        }
        return body;
    }

    private static Grid Columns(params (double Width, FrameworkElement Child)[] columns)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        foreach (var (width, child) in columns)
        {
            Grid.SetColumn(child, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? GridLength.Auto : new GridLength(width, GridUnitType.Star) });
            grid.Children.Add(child);
        }
        return grid;
    }

    private Button ButtonFor(string label, Func<Task> action, string style = "AdminSmallOutlineButtonStyle", bool enabled = true)
    {
        var control = new Button
        {
            Style = (Style)Resources[style], Content = label, IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center,
        };
        int visit = _visit;
        control.Click += async (_, _) =>
        {
            if (visit == _visit && ViewModel.Ready)
            {
                await action();
            }
        };
        return control;
    }

    private Button SymbolButton(string glyph, string label, Func<Task> action)
    {
        var control = ButtonFor(label, action, "AdminGhostButtonStyle");
        control.Content = Icon(glyph);
        control.Padding = new Thickness(8);
        AutomationProperties.SetName(control, label);
        ToolTipService.SetToolTip(control, label);
        return control;
    }

    private void Menu(MenuFlyout flyout, string label, Func<Task> action, bool enabled = true, bool destructive = false)
    {
        var item = new MenuFlyoutItem { Text = label, IsEnabled = enabled };
        int visit = _visit;
        if (destructive)
        {
            item.Foreground = BrushFor("SiloDestructiveBrush");
        }
        item.Click += async (_, _) =>
        {
            if (visit == _visit && ViewModel.Ready)
            {
                await action();
            }
        };
        flyout.Items.Add(item);
    }

    private ToggleSwitch Switch(string label, bool on)
    {
        var toggle = new ToggleSwitch { Style = (Style)Resources["SiloSettingsSwitchStyle"], IsOn = on, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(toggle, label);
        return toggle;
    }

    private static ComboBox Choice(string label, IEnumerable<(string Key, string Name)> options, string? selected, bool header = true)
    {
        var control = new ComboBox
        {
            Header = header ? label : null, PlaceholderText = label, HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(control, label);
        foreach (var (key, name) in options)
        {
            var item = new ComboBoxItem { Tag = key, Content = name };
            control.Items.Add(item);
            if (key == selected)
            {
                control.SelectedItem = item;
            }
        }
        return control;
    }

    private static string? Key(ComboBox choice) => (choice.SelectedItem as ComboBoxItem)?.Tag as string;

    // Keep input intact while a save is pending. Failed validation or a rejected command leaves the editor open.
    private async Task<bool> DialogAsync(string title, FrameworkElement body, string? accept = null, double width = 560,
        Func<Task<bool>>? submit = null, bool destructive = false, bool readOnly = false)
    {
        if (_dialog is not null || !ViewModel.Ready || XamlRoot is null)
        {
            return false;
        }
        int visit = _visit;
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ElementTheme.Dark };
        var footer = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        bool pending = false;
        bool accepted = false;
        var cancel = ButtonFor(AppText.Get(readOnly ? "common.done" : "common.cancel"), () =>
        {
            if (!pending)
            {
                dialog.Hide();
            }
            return Task.CompletedTask;
        });
        footer.Children.Add(cancel);
        var error = Text("", 13);
        error.Foreground = BrushFor("SiloDestructiveBrush");
        error.Visibility = Visibility.Collapsed;
        if (accept is not null)
        {
            var primary = ButtonFor(accept, async () =>
            {
                if (pending || !ViewModel.Ready || _dialog != dialog)
                {
                    return;
                }
                pending = true;
                footer.IsHitTestVisible = body.IsHitTestVisible = false;
                bool ok = submit is null || await submit();
                pending = false;
                if (visit != _visit || !ViewModel.Ready || _dialog != dialog)
                {
                    return;
                }
                if (ok)
                {
                    accepted = true;
                    dialog.Hide();
                    return;
                }
                footer.IsHitTestVisible = body.IsHitTestVisible = true;
                error.Text = ViewModel.IsError ? ViewModel.Message : Form("saveFailed");
                error.Visibility = Visibility.Visible;
            }, "AdminSmallPrimaryButtonStyle");
            if (destructive)
            {
                primary.Background = BrushFor("SiloDestructiveBrush");
            }
            footer.Children.Add(primary);
        }
        var scroller = new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, AdminDialogs.Gutter, 0),
        };
        var root = new Grid { RowSpacing = 16 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(Text(title, 19, bold: true));
        var actions = Stack(error, footer);
        Grid.SetRow(scroller, 1);
        Grid.SetRow(actions, 2);
        root.Children.Add(scroller);
        root.Children.Add(actions);
        dialog.Content = root;
        AdminDialogs.Dress(dialog, width, root);
        dialog.Closing += (_, args) => args.Cancel = pending && ViewModel.Active && visit == _visit;
        _dialog = dialog;
        try
        {
            await dialog.ShowLocalizedAsync();
            return accepted && visit == _visit && ViewModel.Active;
        }
        finally
        {
            if (_dialog == dialog)
            {
                _dialog = null;
                Draw();
            }
        }
    }
}
