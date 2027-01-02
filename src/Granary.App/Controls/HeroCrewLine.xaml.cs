using System.Windows.Input;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>The line of credits and genres under a title's description, from <see cref="DetailCredits.HeroLine(Core.Api.Catalog.CatalogItemDetail)"/>.</summary>
public sealed partial class HeroCrewLine : UserControl
{
    public static readonly DependencyProperty PartsProperty = DependencyProperty.Register(nameof(Parts), typeof(IReadOnlyList<DetailCrewPart>),
        typeof(HeroCrewLine), new PropertyMetadata(null, (sender, _) => ((HeroCrewLine)sender).Show()));

    public static readonly DependencyProperty OpenCommandProperty =
        DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(HeroCrewLine), new PropertyMetadata(null));

    // The web's 6 to 8 px beside a dot: an en space is about as wide at this size, and the line may break at it.
    private const string DotSpace = "\u2002";

    public HeroCrewLine() => InitializeComponent();

    public IReadOnlyList<DetailCrewPart>? Parts
    {
        get => (IReadOnlyList<DetailCrewPart>?)GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    /// <summary>Opens the <see cref="DetailCrewName"/> it is given.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    private void Show()
    {
        Line.Inlines.Clear();
        foreach (var part in Parts ?? [])
        {
            Line.Inlines.Add(part switch
            {
                { Kind: DetailCrewPartKind.Name, CanOpen: true, Person: { } person } => Link(person),
                { Kind: DetailCrewPartKind.Name } => Named(new Run { Text = part.Text }),
                { Kind: DetailCrewPartKind.Label } => new Run { Text = part.Text + " ", Foreground = Ink(0x99, 0xA4, 0xA4, 0xAE) },
                { Kind: DetailCrewPartKind.Separator } => new Run { Text = DotSpace + part.Text + DotSpace, Foreground = Ink(0x66, 0xA4, 0xA4, 0xAE) },
                { Kind: DetailCrewPartKind.Genre } => new Run { Text = part.Text, Foreground = Ink(0x99, 0xE8, 0xE8, 0xEC) },
                _ => new Run { Text = part.Text },
            });
        }
    }

    private Hyperlink Link(DetailCrewName person)
    {
        var link = Named(new Hyperlink { UnderlineStyle = UnderlineStyle.None });
        link.Inlines.Add(new Run { Text = person.Name });
        link.Click += (_, _) =>
        {
            if (OpenCommand?.CanExecute(person) == true)
            {
                OpenCommand.Execute(person);
            }
        };
        return link;
    }

    private static T Named<T>(T inline)
        where T : TextElement
    {
        inline.FontFamily = (FontFamily)Application.Current.Resources["SiloFontMedium"];
        inline.FontWeight = FontWeights.Medium;
        inline.Foreground = Ink(0xB3, 0xE8, 0xE8, 0xEC);
        return inline;
    }

    private static SolidColorBrush Ink(byte a, byte r, byte g, byte b) => new(ColorHelper.FromArgb(a, r, g, b));
}
