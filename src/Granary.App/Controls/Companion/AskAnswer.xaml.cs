using System.Globalization;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.Companion;

/// <summary>The AI's answer: text, never markup, and a small button for each source's number.</summary>
public sealed partial class AskAnswer : UserControl
{
    public static readonly DependencyProperty PiecesProperty = DependencyProperty.Register(nameof(Pieces),
        typeof(IReadOnlyList<AskAnswerPiece>), typeof(AskAnswer), new PropertyMetadata(null, (sender, _) => ((AskAnswer)sender).Write()));

    // A button in a line of text stands on the line's foot; this much lower it is in the middle of the letters.
    private const double PinDrop = 7;

    private readonly List<Button> _pins = [];

    public AskAnswer() => InitializeComponent();

    /// <summary>A number was chosen, with the focus its button had.</summary>
    public event Action<int, FocusState>? PinChosen;

    public IReadOnlyList<AskAnswerPiece>? Pieces
    {
        get => (IReadOnlyList<AskAnswerPiece>?)GetValue(PiecesProperty);
        set => SetValue(PiecesProperty, value);
    }

    private void Write()
    {
        _pins.Clear();
        Words.Blocks.Clear();
        var paragraph = new Paragraph();
        foreach (var piece in Pieces ?? [])
        {
            paragraph.Inlines.Add(piece.Pins.Count == 0 ? new Run { Text = piece.Text } : new InlineUIContainer { Child = PinsOf(piece) });
        }
        Words.Blocks.Add(paragraph);
    }

    // The numbers and the punctuation that closes their sentence are one piece: no line starts with it.
    private StackPanel PinsOf(AskAnswerPiece piece)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, RenderTransform = new TranslateTransform { Y = PinDrop } };
        foreach (int number in piece.Pins)
        {
            var pin = new Button
            {
                Content = number.ToString(CultureInfo.InvariantCulture),
                Tag = number,
                Style = (Style)Resources["PinStyle"],
            };
            AutomationProperties.SetName(pin, AppText.Get("web.player.companion.ask.pinAria", "n", number));
            pin.Click += OnPinClick;
            _pins.Add(pin);
            row.Children.Add(pin);
        }
        if (piece.Text.Length > 0)
        {
            row.Children.Add(new TextBlock
            {
                Text = piece.Text,
                FontSize = Words.FontSize,
                FontFamily = Words.FontFamily,
                Foreground = Words.Foreground,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        return row;
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        var chosen = (Button)sender;
        foreach (var pin in _pins)
        {
            if (Equals(pin.Tag, chosen.Tag))
            {
                pin.Background = (Brush)Application.Current.Resources["SiloHudPaperBrush"];
                pin.Foreground = new SolidColorBrush(Colors.Black);
            }
            else
            {
                pin.ClearValue(BackgroundProperty);
                pin.ClearValue(ForegroundProperty);
            }
        }
        PinChosen?.Invoke((int)chosen.Tag, chosen.FocusState);
    }
}
