using System.Windows.Input;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Controls;

/// <summary>
/// The web's StarRating: <see cref="Value"/>, 1 to 10, as five stars with half stars, 0 for none. Runs
/// <see cref="RateCommand"/> with the new rating: a click fills the star or, on the star that is set, clears the rating; a
/// sideways drag sets half stars; OK takes the whole star, then its half, then no rating (<see cref="RatingScore"/>). To
/// screen readers it is the group "Rating" of radio buttons "1 star" to "5 stars", with the rating's one selected and named
/// for the rating, such as "3.5 stars".
/// </summary>
/// <remarks>
/// The arrows move between the stars without rating, unlike the web's, where each arrow sets the rating: a remote crosses
/// the action bar with them, and passing the stars must not rate the title.
/// </remarks>
public sealed partial class StarRating : UserControl
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int), typeof(StarRating),
            new PropertyMetadata(0, (sender, _) => ((StarRating)sender).OnValueChanged()));

    public static readonly DependencyProperty RateCommandProperty =
        DependencyProperty.Register(nameof(RateCommand), typeof(ICommand), typeof(StarRating), new PropertyMetadata(null));

    // How far a press moves sideways before it sets half stars rather than filling its star: the web's DRAG_THRESHOLD_PX.
    private const double DragThreshold = 6;

    private readonly List<RatingStar> _stars = [];

    // The star under the pointer and the star the keyboard moved to, 0 for none: each previews what it would set.
    private int _hovered;
    private int _focused;

    // The star just clicked: it shows the rating it made, not a preview, until the pointer leaves it.
    private int _held;

    private Press? _press;

    public StarRating()
    {
        InitializeComponent();
        AutomationProperties.SetName(this, AppText.Get("web.item.rating.label"));
        for (int number = 1; number <= RatingScore.StarCount; number++)
        {
            AddStar(number);
        }
        // Hidden, the stars see no pointer leave: a preview must not outlast them.
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) =>
        {
            if (Visibility == Visibility.Collapsed)
            {
                EndPreview();
            }
        });
        RegisterPropertyChangedCallback(FontSizeProperty, (_, _) => SizeStars());
        SizeStars();
        ShowStars();
    }

    /// <summary>The rating, 1 to 10 (7 is 3.5 stars); 0 when there is none.</summary>
    public int Value
    {
        get => (int)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Runs with the new rating, 1 to 10, or 0 to clear it.</summary>
    public ICommand? RateCommand
    {
        get => (ICommand?)GetValue(RateCommandProperty);
        set => SetValue(RateCommandProperty, value);
    }

    private int Rating => Math.Clamp(Value, 0, RatingSet.Max);

    protected override AutomationPeer OnCreateAutomationPeer() => new StarRatingAutomationPeer(this);

    private void AddStar(int number)
    {
        var star = new RatingStar(number, (Brush)Resources["StarEmptyBrush"], (Brush)Resources["StarFilledBrush"])
        {
            Style = (Style)Resources["StarButtonStyle"],
        };
        // "3 of 5".
        AutomationProperties.SetPositionInSet(star, number);
        AutomationProperties.SetSizeOfSet(star, RatingScore.StarCount);
        star.Click += OnStarPressed;
        star.GotFocus += (_, _) => Focused(star);
        star.LostFocus += (_, _) => Unfocused(number);
        Stars.Children.Add(star);
        _stars.Add(star);
    }

    // OK, Space or a screen reader: the pointer never clicks a star (RatingStar.OnPointerPressed).
    private void OnStarPressed(object sender, RoutedEventArgs e)
    {
        if (sender is RatingStar star)
        {
            Rate(RatingScore.Pressed(star.Number, Rating));
        }
    }

    // The new rating shows, not a preview, until the pointer or the keyboard moves to another star.
    private void Rate(int score)
    {
        if (RateCommand is { } command && command.CanExecute(score))
        {
            command.Execute(score);
        }
        _focused = 0;
        _hovered = 0;
        ShowStars();
    }

    private void OnValueChanged()
    {
        // A new rating ends the preview, but not a drag that goes on.
        _hovered = 0;
        _focused = 0;
        ShowStars();
    }

    private void EndPreview()
    {
        _press = null;
        _held = 0;
        _hovered = 0;
        _focused = 0;
        ShowStars();
    }

    private void OnBarPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Stars);
        if (_press is not null || !point.Properties.IsLeftButtonPressed || !Bar.CapturePointer(e.Pointer))
        {
            return;
        }
        double x = point.Position.X;
        int star = RatingScore.StarOf(ScoreAt(x));
        _stars[star - 1].Focus(FocusState.Pointer);
        _press = new Press(e.Pointer.PointerId, x, star, RatingScore.OfStar(star));
        e.Handled = true;
        ShowStars();
    }

    private void OnBarPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        double x = e.GetCurrentPoint(Stars).Position.X;
        if (_press is not { } press)
        {
            // A finger has nothing to hover with.
            if (e.Pointer.PointerDeviceType != PointerDeviceType.Touch)
            {
                Hover(StarUnder(x));
            }
            return;
        }
        if (press.PointerId != e.Pointer.PointerId)
        {
            return;
        }
        if (press.IsDrag || Math.Abs(x - press.StartX) >= DragThreshold)
        {
            _press = press with { IsDrag = true, Score = ScoreAt(x) };
            ShowStars();
        }
        e.Handled = true;
    }

    private void OnBarPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_press is not { } press || press.PointerId != e.Pointer.PointerId)
        {
            return;
        }
        double x = e.GetCurrentPoint(Stars).Position.X;
        // Cleared first: releasing the capture raises PointerCaptureLost, which drops a press.
        _press = null;
        Bar.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
        _held = StarUnder(x);
        Rate(press.IsDrag ? ScoreAt(x) : RatingScore.Clicked(press.Star, Rating));
    }

    private void OnBarPointerLost(object sender, PointerRoutedEventArgs e)
    {
        if (_press?.PointerId == e.Pointer.PointerId)
        {
            _press = null;
            ShowStars();
        }
    }

    private void OnBarPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (_press is null)
        {
            _held = 0;
            Hover(0);
        }
    }

    private void Hover(int star)
    {
        if (star != _held)
        {
            _held = 0;
        }
        int hovered = star == _held ? 0 : star;
        if (_hovered != hovered)
        {
            _hovered = hovered;
            ShowStars();
        }
    }

    // Only a star the keyboard or a remote moved to previews; one focused by a click or in code shows the rating.
    private void Focused(RatingStar star)
    {
        _focused = star.FocusState == FocusState.Keyboard ? star.Number : 0;
        ShowStars();
    }

    private void Unfocused(int number)
    {
        if (_focused == number)
        {
            _focused = 0;
            ShowStars();
        }
    }

    // Tab into the stars lands on the rating's star, the first when there is none, as the web's roving tab stop does.
    private void OnStarsGettingFocus(UIElement sender, GettingFocusEventArgs args)
    {
        if (args.Direction is not (FocusNavigationDirection.Next or FocusNavigationDirection.Previous)
            || args.NewFocusedElement is not RatingStar || (args.OldFocusedElement is RatingStar old && _stars.Contains(old)))
        {
            return;
        }
        var target = _stars[Math.Max(RatingScore.StarOf(Rating), 1) - 1];
        if (!ReferenceEquals(target, args.NewFocusedElement))
        {
            args.TrySetNewFocusedElement(target);
        }
    }

    // A held OK (Enter, Space, a gamepad's A) rates once: its repeats would run through whole, half and no star.
    private void OnStarsPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is (VirtualKey.Enter or VirtualKey.Space or VirtualKey.GamepadA) && e.KeyStatus.WasKeyDown)
        {
            e.Handled = true;
        }
    }

    // The stars sit side by side without gaps, each its icon and an even margin around it.
    private double StarWidth => Stars.ActualWidth / RatingScore.StarCount;

    private int ScoreAt(double x) => StarWidth > 0 ? RatingScore.Dragged(x / StarWidth) : RatingSet.Min;

    // The star at x, 0 beside them.
    private int StarUnder(double x) => x >= 0 && x < Stars.ActualWidth ? RatingScore.StarOf(ScoreAt(x)) : 0;

    private void SizeStars()
    {
        foreach (var star in _stars)
        {
            star.SetSize(FontSize);
        }
    }

    private void ShowStars()
    {
        int rating = Rating;
        // A press shows what its release sets. A star the keyboard is on previews its whole star, the rating's own star the
        // rating.
        int shown = _press is { } press ? press.Score
            : _hovered > 0 ? RatingScore.OfStar(_hovered)
            : _focused > 0 && _focused != RatingScore.StarOf(rating) ? RatingScore.OfStar(_focused)
            : rating;
        // The pointer on the star that is set: a click clears the rating.
        bool isRemoving = _press is null && _hovered > 0 && RatingScore.Clicked(_hovered, rating) == 0;
        foreach (var star in _stars)
        {
            star.Show(RatingScore.Fill(star.Number, shown), isRemoving);
            bool isRating = star.Number == RatingScore.StarOf(rating);
            star.SetName(AppText.Get("web.item.rating.stars", "count", RatingScore.Stars(isRating ? rating : RatingScore.OfStar(star.Number))));
            star.SetSelected(isRating);
            // The web's title on the star that is set.
            string? tip = RatingScore.OfStar(star.Number) == rating ? AppText.Get("web.item.rating.remove") : null;
            if (!Equals(ToolTipService.GetToolTip(star), tip))
            {
                ToolTipService.SetToolTip(star, tip);
            }
        }
    }

    // A press on its way: the pointer, where it began and on which star, and the rating its release sets.
    private sealed record Press(uint PointerId, double StartX, int Star, int Score, bool IsDrag = false);

    private sealed partial class StarRatingAutomationPeer(StarRating owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(StarRating);
    }
}
