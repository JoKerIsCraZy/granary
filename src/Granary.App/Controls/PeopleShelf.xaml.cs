using System.Windows.Input;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A row of people; a card with a person gives <see cref="OpenCommand"/> its <see cref="DetailPerson"/>.</summary>
public sealed partial class PeopleShelf : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(PeopleShelf), new PropertyMetadata(""));

    public static readonly DependencyProperty CreditsProperty =
        DependencyProperty.Register(nameof(Credits), typeof(IReadOnlyList<DetailCredit>), typeof(PeopleShelf), new PropertyMetadata(null));

    public static readonly DependencyProperty OpenCommandProperty =
        DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(PeopleShelf), new PropertyMetadata(null));

    public static readonly DependencyProperty BleedProperty =
        DependencyProperty.Register(nameof(Bleed), typeof(double), typeof(PeopleShelf), new PropertyMetadata(RowBleed.PageGutter));

    public PeopleShelf() => InitializeComponent();

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The people, with a separator before each group after the first.</summary>
    public IReadOnlyList<DetailCredit>? Credits
    {
        get => (IReadOnlyList<DetailCredit>?)GetValue(CreditsProperty);
        set => SetValue(CreditsProperty, value);
    }

    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    /// <summary>How far the row reaches past its own right edge: the gutter of the page or panel it is on.</summary>
    public double Bleed
    {
        get => (double)GetValue(BleedProperty);
        set => SetValue(BleedProperty, value);
    }

    private void OnPersonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DetailPerson person } && OpenCommand is { } command && command.CanExecute(person))
        {
            command.Execute(person);
        }
    }
}
