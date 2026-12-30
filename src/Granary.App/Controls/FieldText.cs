using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>
/// Centres the text of a one-line field between its edges, as a browser does on Silo's web. WinUI's templates put it at the
/// top, with a padding made for the system font: Granary's font has shorter lines, so its text sat too high, and higher still
/// in a field stretched to the select beside it. A field of several lines (<see cref="TextBox.AcceptsReturn"/>) starts at the top.
/// </summary>
public static class FieldText
{
    public static readonly DependencyProperty IsCenteredProperty =
        DependencyProperty.RegisterAttached("IsCentered", typeof(bool), typeof(FieldText), new PropertyMetadata(false, OnIsCenteredChanged));

    public static bool GetIsCentered(DependencyObject element) => (bool)element.GetValue(IsCenteredProperty);

    public static void SetIsCentered(DependencyObject element, bool value) => element.SetValue(IsCenteredProperty, value);

    private static void OnIsCenteredChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not Control field)
        {
            return;
        }
        field.SizeChanged -= OnSizeChanged;
        if ((bool)e.NewValue)
        {
            // Its template is there with its first size, also for a field that opens hidden, and nothing has been drawn yet.
            field.SizeChanged += OnSizeChanged;
        }
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var field = (Control)sender;
        if (field is TextBox { AcceptsReturn: true } || Center(field))
        {
            field.SizeChanged -= OnSizeChanged;
        }
    }

    // The text and its placeholder, by the names every field template of WinUI gives them; a search or number box has a text box
    // inside. False while there is no template yet.
    private static bool Center(DependencyObject parent)
    {
        bool found = false;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement { Name: "ContentElement" or "PlaceholderTextContentPresenter" } text)
            {
                text.VerticalAlignment = VerticalAlignment.Center;
                found = true;
            }
            else
            {
                found |= Center(child);
            }
        }
        return found;
    }
}
