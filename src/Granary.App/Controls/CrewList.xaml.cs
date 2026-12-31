using System.Windows.Input;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>The crew by job; a name with a person gives <see cref="OpenCommand"/> its <see cref="DetailCrewName"/>.</summary>
public sealed partial class CrewList : UserControl
{
    public static readonly DependencyProperty JobsProperty = DependencyProperty.Register(nameof(Jobs), typeof(IReadOnlyList<DetailCrewJob>),
        typeof(CrewList), new PropertyMetadata(null, (sender, _) => ((CrewList)sender).Show()));

    public static readonly DependencyProperty OpenCommandProperty =
        DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(CrewList), new PropertyMetadata(null));

    public CrewList() => InitializeComponent();

    public IReadOnlyList<DetailCrewJob>? Jobs
    {
        get => (IReadOnlyList<DetailCrewJob>?)GetValue(JobsProperty);
        set => SetValue(JobsProperty, value);
    }

    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    private void Show()
    {
        Lines.Children.Clear();
        Lines.RowDefinitions.Clear();
        foreach (var job in Jobs ?? [])
        {
            int row = Lines.RowDefinitions.Count;
            Lines.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = job.Label, FontSize = 13, Foreground = Brush("SiloMutedBrush"), VerticalAlignment = VerticalAlignment.Top };
            Grid.SetRow(label, row);
            Lines.Children.Add(label);
            // The web cuts a long line at its end; here it wraps, so every name can be opened.
            var names = new WrapPanel { HorizontalSpacing = 0, VerticalSpacing = 4 };
            for (int i = 0; i < job.People.Count; i++)
            {
                names.Children.Add(Person(job.People[i], i + 1 < job.People.Count ? job.People[i + 1].Separator : ""));
            }
            Grid.SetRow(names, row);
            Grid.SetColumn(names, 1);
            Lines.Children.Add(names);
        }
    }

    // A name and what follows it, which stays on its line when the next name goes to a new one.
    private StackPanel Person(DetailCrewName person, string separator)
    {
        var name = new StackPanel { Orientation = Orientation.Horizontal };
        if (person.CanOpen)
        {
            var link = new HyperlinkButton { Content = person.Name, Style = (Style)Resources["CrewNameStyle"], Tag = person };
            link.Click += OnNameClick;
            name.Children.Add(link);
        }
        else
        {
            name.Children.Add(Text(person.Name));
        }
        if (separator.Length > 0)
        {
            name.Children.Add(Text(separator));
        }
        return name;
    }

    private static TextBlock Text(string text) =>
        new() { Text = text, FontSize = 14, Foreground = Brush("SiloForegroundBrush"), Opacity = 0.85, VerticalAlignment = VerticalAlignment.Center };

    private void OnNameClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DetailCrewName person } && OpenCommand is { } command && command.CanExecute(person))
        {
            command.Execute(person);
        }
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
