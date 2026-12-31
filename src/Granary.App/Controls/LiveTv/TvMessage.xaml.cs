using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>A panel in the place of Live TV's channels, with one button at most. A failure has no title, only its text.</summary>
public sealed partial class TvMessage : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(TvMessage), new PropertyMetadata(""));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(TvMessage), new PropertyMetadata(""));

    public static readonly DependencyProperty ActionProperty =
        DependencyProperty.Register(nameof(Action), typeof(string), typeof(TvMessage), new PropertyMetadata(""));

    public static readonly DependencyProperty CommandProperty =
        DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(TvMessage), new PropertyMetadata(null));

    public TvMessage() => InitializeComponent();

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The button's words; empty for no button.</summary>
    public string Action
    {
        get => (string)GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public Visibility HasText(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    // Under a title the text explains; alone it is what there is to say.
    public Brush BodyBrush(string title) => (Brush)Application.Current.Resources[title.Length > 0 ? "SiloMutedBrush" : "SiloForegroundBrush"];
}
