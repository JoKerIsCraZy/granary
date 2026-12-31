using System.ComponentModel;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv.Guide;

// The card with a program's details that comes while the mouse rests on its cell's info mark, as the web's GuideHoverCard.tsx. When it
// comes and goes is GuideHoverViewModel's; it stands over the cell at the mouse, or under it where there is no room above, and
// never takes the focus.
public sealed partial class GuideGridView
{
    private const double CardWidth = 480;
    private const double CardGap = 6;
    private const double CardAir = 12;

    private Popup? _card;
    private Border? _cardFrame;
    private ProgramPanel? _cardDetails;
    private UIElement? _cardPage;
    // Where the mouse is across the window, and was when the card came: a cell can be wider than the screen.
    private double _pointedX;
    private double _cardX;

    private void OnInfoPointed(object? sender, PointerRoutedEventArgs? e)
    {
        if (Guide?.Hover is not { } hover || sender is not GuideCellView cell)
        {
            return;
        }
        if (e is null)
        {
            hover.Over(null);
            return;
        }
        if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse)
        {
            return;
        }
        _pointedX = e.GetCurrentPoint(null).Position.X;
        hover.Over(cell.Selection);
    }

    private void OnHoverChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GuideHoverViewModel.Card))
        {
            ShowCard();
        }
    }

    private void ShowCard()
    {
        if (Guide?.Hover.Card is not { } details || XamlRoot is not { } root || !IsLoaded)
        {
            HideCard();
            return;
        }
        if (_card is null || !ReferenceEquals(_card.XamlRoot, root))
        {
            HideCard();
            _card = NewCard(root);
        }
        _cardX = _pointedX;
        _cardFrame!.Width = Math.Min(CardWidth, root.Size.Width - (2 * CardAir));
        _cardFrame.FlowDirection = Parent is FrameworkElement around ? around.FlowDirection : FlowDirection;
        _cardDetails!.Details = details;
        AutomationProperties.SetName(_cardFrame, details.Text.Heading);
        // Seen once it has been measured, and stands where its height says.
        _cardFrame.Opacity = 0;
        _card.IsOpen = true;
        // The keys put it away wherever the focus is, not only in the grid.
        if (_cardPage is null && root.Content is { } page)
        {
            _cardPage = page;
            page.PreviewKeyDown += OnPageKeyDown;
        }
        PlaceCard();
    }

    private Popup NewCard(XamlRoot root)
    {
        _cardDetails = new ProgramPanel { IsCard = true };
        _cardFrame = new Border
        {
            Child = new ScrollViewer { Content = _cardDetails, HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Background = TvLook.Solid(TvLook.Card), BorderBrush = TvLook.Solid(TvLook.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
            MaxHeight = root.Size.Height - (2 * CardAir), Shadow = new ThemeShadow(), Translation = new(0, 0, 32), RequestedTheme = ElementTheme.Dark,
        };
        _cardFrame.SizeChanged += (_, _) => PlaceCard();
        _cardFrame.PointerEntered += (_, _) => Guide?.Hover.Hold();
        _cardFrame.PointerExited += (_, _) => Guide?.Hover.Leave();
        return new Popup { XamlRoot = root, Child = _cardFrame, ShouldConstrainToRootBounds = true, IsLightDismissEnabled = false };
    }

    private void HideCard()
    {
        if (_cardPage is { } page)
        {
            page.PreviewKeyDown -= OnPageKeyDown;
            _cardPage = null;
        }
        if (_card is { } card)
        {
            card.IsOpen = false;
            _cardDetails!.Details = null;
        }
    }

    private void OnPageKeyDown(object sender, KeyRoutedEventArgs e) => Guide?.Hover.Pressed();

    // Over the cell, else under it: whichever has the room, or else the more of it.
    private void PlaceCard()
    {
        if (_card is not { IsOpen: true, XamlRoot: { } root } card || _cardFrame is not { ActualHeight: > 0 } frame
            || Guide?.Hover.Of is not { } of || _cells.Values.FirstOrDefault(view => view.Selection == of) is not { } cell)
        {
            return;
        }
        var place = cell.TransformToVisual(null).TransformBounds(new Rect(0, 0, cell.ActualWidth, cell.ActualHeight));
        double above = place.Top - CardGap - CardAir;
        double below = root.Size.Height - place.Bottom - CardGap - CardAir;
        bool isAbove = frame.ActualHeight <= above || above >= below;
        double top = isAbove ? place.Top - CardGap - frame.ActualHeight : place.Bottom + CardGap;
        card.HorizontalOffset = Math.Clamp(_cardX - (frame.ActualWidth / 2), CardAir, Math.Max(CardAir, root.Size.Width - frame.ActualWidth - CardAir));
        card.VerticalOffset = Math.Clamp(top, CardAir, Math.Max(CardAir, root.Size.Height - frame.ActualHeight - CardAir));
        frame.Opacity = 1;
    }
}
