using Granary.App.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>The icons of what the admin views build in code, drawn as <see cref="HudIcon"/> and <see cref="IconLine"/> in their markup.</summary>
internal static class AdminIcon
{
    /// <summary>An icon alone; without a colour it takes the one of the text around it.</summary>
    public static HudIcon Draw(string shape, double size = 14, Brush? brush = null)
    {
        var icon = new HudIcon { Shape = shape, Size = size };
        if (brush is not null)
        {
            icon.Foreground = brush;
        }
        return icon;
    }

    /// <summary>An icon before a text, as the web's <c>flex items-center gap-1.5</c>.</summary>
    public static IconLine Line(string shape, UIElement text, double size = 14, Brush? brush = null, double spacing = 6)
    {
        var line = new IconLine { Shape = shape, Size = size, IconBrush = brush, Spacing = spacing };
        line.Children.Add(text);
        return line;
    }

    /// <summary>
    /// A button with an icon before its text, or after it. The text stays the button's name: a screen reader takes none from a
    /// panel.
    /// </summary>
    public static T Put<T>(T button, string shape, string text, double size = 14, double spacing = 6, bool trailing = false)
        where T : ContentControl
    {
        var line = Line(shape, new TextBlock { Text = text }, size, spacing: spacing);
        line.IsTrailing = trailing;
        button.Content = line;
        AutomationProperties.SetName(button, text);
        return button;
    }

    /// <summary>What a page shows when it has nothing to list: a pale icon over the sentence, as the web's empty states.</summary>
    public static StackPanel Empty(string shape, TextBlock text, double size = 32, double opacity = 0.2)
    {
        var icon = Draw(shape, size);
        icon.Opacity = opacity;
        icon.HorizontalAlignment = text.HorizontalAlignment = HorizontalAlignment.Center;
        text.TextAlignment = TextAlignment.Center;
        var stack = new StackPanel { Spacing = 12, Padding = new Thickness(0, 16, 0, 16) };
        stack.Children.Add(icon);
        stack.Children.Add(text);
        return stack;
    }
}
