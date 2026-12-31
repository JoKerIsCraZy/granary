using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// One star of <see cref="StarRating"/>: a button, and to screen readers a radio button that is selected when the rating
/// ends in it, as the web's stars are radios with <c>aria-checked</c>. Its rated part, all of it or its leading half, is
/// drawn over the muted outline.
/// </summary>
internal sealed partial class RatingStar : Button
{
    // Segoe Fluent Icons: FavoriteStar, FavoriteStarFill.
    private const string OutlineGlyph = "\uE734";
    private const string FilledGlyph = "\uE735";

    private readonly Grid _icon = new();
    private readonly FontIcon _rated;
    private readonly RectangleGeometry _ratedPart = new();
    private double _fill;

    public RatingStar(int number, Brush emptyBrush, Brush ratedBrush)
    {
        Number = number;
        _rated = new FontIcon { Glyph = FilledGlyph, Foreground = ratedBrush, Clip = _ratedPart };
        _icon.Children.Add(new FontIcon { Glyph = OutlineGlyph, Foreground = emptyBrush });
        _icon.Children.Add(_rated);
        Content = _icon;
    }

    public int Number { get; }

    /// <summary>The rating ends in this star.</summary>
    public bool IsSelected { get; private set; }

    /// <summary>Shows the star rated for <paramref name="fill"/> of its width (0, 0.5 or 1).</summary>
    /// <param name="isRemoving">Only the outline of the rated part stays: a click now would take the rating away.</param>
    internal void Show(double fill, bool isRemoving)
    {
        _fill = fill;
        _rated.Glyph = isRemoving ? OutlineGlyph : FilledGlyph;
        ClipRated();
    }

    internal void SetSize(double size)
    {
        _icon.Width = size;
        _icon.Height = size;
        foreach (var part in _icon.Children)
        {
            ((FontIcon)part).FontSize = size;
        }
        ClipRated();
    }

    internal void SetSelected(bool isSelected)
    {
        if (IsSelected == isSelected)
        {
            return;
        }
        IsSelected = isSelected;
        if (FrameworkElementAutomationPeer.FromElement(this) is RatingStarAutomationPeer peer)
        {
            peer.RaiseSelectedChanged(!isSelected, isSelected);
        }
    }

    /// <summary>What a screen reader calls the star: "4 stars", or the rating itself, "3.5 stars", on the star it ends in.</summary>
    internal void SetName(string name)
    {
        string previous = AutomationProperties.GetName(this);
        if (previous == name)
        {
            return;
        }
        AutomationProperties.SetName(this, name);
        if (FrameworkElementAutomationPeer.FromElement(this) is RatingStarAutomationPeer peer)
        {
            peer.RaiseNameChanged(previous, name);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RatingStarAutomationPeer(this);

    // The pointer is the rating's own (StarRating): a button would capture it here, and a drag could not leave the star.
    // Left without the base's call, a Click only ever comes from the keyboard, a remote or a screen reader.
    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
    }

    private void ClipRated() => _ratedPart.Rect = new Rect(0, 0, _fill * _rated.FontSize, _rated.FontSize);
}

/// <summary><see cref="RatingStar"/> as a radio button; selecting it rates, and selecting the rating's star changes nothing.</summary>
internal sealed partial class RatingStarAutomationPeer(RatingStar owner) : ButtonAutomationPeer(owner), ISelectionItemProvider
{
    private RatingStar Star => (RatingStar)Owner;

    public bool IsSelected => Star.IsSelected;

    public IRawElementProviderSimple? SelectionContainer => null;

    // OK on the rating's star takes its half or clears it: selecting it again must not.
    public void Select()
    {
        if (!Star.IsSelected)
        {
            Invoke();
        }
    }

    public void AddToSelection() => Select();

    // A radio is unselected by selecting another.
    public void RemoveFromSelection()
    {
    }

    public void RaiseSelectedChanged(bool previous, bool current)
    {
        if (ListenerExists(AutomationEvents.PropertyChanged))
        {
            RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, previous, current);
        }
    }

    public void RaiseNameChanged(string previous, string current)
    {
        if (ListenerExists(AutomationEvents.PropertyChanged))
        {
            RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, previous, current);
        }
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.RadioButton;

    protected override string GetClassNameCore() => nameof(RatingStar);

    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.SelectionItem ? this : base.GetPatternCore(patternInterface);
}
