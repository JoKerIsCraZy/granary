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

    private static Brush Amber => Color(245, 158, 11);
    private static Brush Green => Color(62, 201, 118);
    private static Brush Blue => Color(94, 157, 252);
    private static string CloseText => AppText.Get("web.ui.close");
    private static string CancelText => AppText.Get("common.cancel");

    private static Border Badge(string value, Brush? color = null, string icon = "")
    {
        var text = Label(value, 11, muted: true, bold: true);
        if (color is not null)
        {
            text.Foreground = color;
        }
        return new Border
        {
            BorderBrush = color ?? Paint("SiloSettingsHairlineBrush"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center, Child = AdminIcon.Line(icon, text, 12, text.Foreground, 4),
        };
    }

    // The web's tinted square behind an icon that leads a tile or a card.
    private static Border IconBox(string icon, Brush brush, Brush background, double side = 28, double size = 16) => new()
    {
        Width = side, Height = side, CornerRadius = new CornerRadius(8), Background = background,
        VerticalAlignment = VerticalAlignment.Top, Child = Centred(AdminIcon.Draw(icon, size, brush)),
    };

    private static HudIcon Centred(HudIcon icon)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        return icon;
    }

    private static Border TypeBox(ManagedLibrary? library) => IconBox(AdminIcons.LibraryType(library?.Type ?? ""),
        Paint("SiloMutedBrush"), Color(35, 35, 40), 32);

    private static WrapPanel Strip(int spacing = 6) => new() { HorizontalSpacing = spacing, VerticalSpacing = spacing };

    private static Grid Columns(params (double Weight, FrameworkElement Cell)[] cells)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        foreach (var (weight, cell) in cells)
        {
            Grid.SetColumn(cell, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = weight == 0 ? GridLength.Auto : weight < 0 ? new GridLength(-weight) : new GridLength(weight, GridUnitType.Star),
            });
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static Grid Pair(FrameworkElement description, FrameworkElement controls) => Columns((1, description), (0, controls));

    private static StackPanel Stack(params UIElement[] elements)
    {
        var stack = new StackPanel { Spacing = 10 };
        foreach (var element in elements)
        {
            stack.Children.Add(element);
        }
        return stack;
    }

    private static Border Line(FrameworkElement child, bool top = true) => new()
    {
        Padding = new Thickness(16, 12, 16, 12),
        BorderBrush = Paint("SiloSettingsHairlineBrush"),
        BorderThickness = new Thickness(0, top ? 1 : 0, 0, 0),
        Child = child,
    };

    private static T Named<T>(T element, string name) where T : FrameworkElement
    {
        AutomationProperties.SetName(element, name);
        ToolTipService.SetToolTip(element, name);
        return element;
    }

    private static ProgressBar Bar(double? percent, string label)
    {
        var bar = new ProgressBar
        {
            Height = 5, Minimum = 0, Maximum = 100, IsIndeterminate = !percent.HasValue,
            Value = Math.Clamp(percent ?? 0, 0, 100), Foreground = Blue,
        };
        AutomationProperties.SetName(bar, label);
        return bar;
    }

    private static TextBox Field(string label, string? text = null, string? placeholder = null) => new()
    {
        Header = label, PlaceholderText = placeholder ?? "", Text = text ?? "", HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    private static ComboBox Choices(IEnumerable<(string Key, string Text)> options, string? current, string label)
    {
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(box, label);
        foreach (var (key, text) in options)
        {
            var item = new ComboBoxItem { Content = text, Tag = key };
            box.Items.Add(item);
            if (key == current)
            {
                box.SelectedItem = item;
            }
        }
        return box;
    }

    // The web dialog keeps the command row visible while only the form scrolls.
    private async Task<bool> DialogAsync(string title, FrameworkElement content, string? accept = null,
        bool destructive = false, double width = AdminDialogs.Default, Func<Task<bool>>? submit = null,
        Func<bool>? valid = null, TextBox? validationField = null, bool fixedBody = false)
    {
        if (!_active || !ViewModel.Ready || _dialog is not null || XamlRoot is null)
        {
            return false;
        }
        bool confirmed = false;
        var dialog = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme };
        var close = Action(accept is null ? CloseText : CancelText, Dismiss, style: "AdminGhostButtonStyle");
        var x = Named(Action("", Dismiss, style: "AdminDialogCloseButtonStyle"), CloseText);
        x.Padding = new Thickness(0);
        x.Content = new FontIcon { Glyph = "\uE711", FontSize = 14 };
        var header = Pair(Label(title, 18, bold: true), x);
        var error = Label("", 12);
        error.Foreground = Amber;
        error.Visibility = Visibility.Collapsed;
        var buttons = Strip(8);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Children.Add(close);
        if (accept is not null)
        {
            var ok = Action(accept, Confirm, valid?.Invoke() ?? true,
                destructive ? "AdminDestructiveButtonStyle" : "AdminSmallPrimaryButtonStyle");
            if (validationField is not null && valid is not null)
            {
                validationField.TextChanged += (_, _) => ok.IsEnabled = valid();
            }
            buttons.Children.Add(ok);
        }
        var scroll = new ScrollViewer
        {
            Content = content, Padding = new Thickness(0, 0, AdminDialogs.Gutter, 0),
            HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var grid = new Grid { RowSpacing = 16, MinWidth = 0 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var footer = Stack(error, buttons);
        // The body has the scrollbar's gutter at its right, so the X and the buttons end where the fields do.
        header.Margin = footer.Margin = new Thickness(0, 0, AdminDialogs.Gutter, 0);
        Grid.SetRow(scroll, 1);
        Grid.SetRow(footer, 2);
        grid.Children.Add(header);
        grid.Children.Add(scroll);
        grid.Children.Add(footer);
        dialog.Content = grid;
        AdminDialogs.Dress(dialog, width, grid, scroll, fixedBody ? 506 : 0, 142);
        _dialog = dialog;
        try
        {
            await dialog.ShowLocalizedAsync();
            return confirmed && _active && ViewModel.Ready;
        }
        finally
        {
            _dialog = null;
            Draw();
            if (_searchPending && !_delay.IsRunning && _active && _tab == "health")
            {
                _delay.Start();
            }
        }

        Task Dismiss()
        {
            dialog.Hide();
            return Task.CompletedTask;
        }
        async Task Confirm()
        {
            if (valid is not null && !valid())
            {
                return;
            }
            if (submit is not null && !await submit())
            {
                error.Text = ViewModel.Message;
                error.Visibility = Visible(error.Text.Length > 0);
                return;
            }
            if (!ReferenceEquals(_dialog, dialog))
            {
                return;
            }
            confirmed = true;
            dialog.Hide();
        }
    }
}
