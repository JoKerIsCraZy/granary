using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv.Guide;

/// <summary>
/// One cell of the guide: a program, a run of short ones, or time with nothing to say of (the web's <c>GuideCellView</c> in
/// <c>components/tv/GuideRow.tsx</c>). The grid makes few of them and shows another cell in one that has left the screen, so parts
/// that few cells have are made when a cell first needs them.
/// </summary>
public sealed partial class GuideCellView : UserControl
{
    private const double Radius = 8;
    private const double Edge = 1;
    private const double StartEdge = 3;
    private const double Ring = 2;
    private const double ElapsedHeight = 2;
    private const double InfoSize = 22;
    private const double FadedText = 0.25;

    private static readonly Brush Clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    private readonly Grid _shell = new();
    private readonly Grid _ground;
    private readonly GuideCellBody _body = new();
    private Border? _start;
    private Rectangle? _dashes;
    private Canvas? _hatch;
    private HatchPattern? _hatchLines;
    private Border? _elapsed;
    private Border? _ring;
    private Border? _info;
    private HudIcon? _infoIcon;
    private GuideCellFace? _face;
    private GuideCellText? _text;
    private GuideCellLines? _lines;
    private GuideCellLook? _look;
    private double _shift;
    private double _past;
    private bool _isOver;

    public GuideCellView()
    {
        _ground = new Grid { CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(Edge), Children = { _body } };
        _shell.Children.Add(_ground);
        Content = _shell;
        IsTabStop = false;
        UseSystemFocusVisuals = true;
        FocusVisualMargin = new Thickness(-2);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        GotFocus += (_, _) => Paint();
        LostFocus += (_, _) => Paint();
    }

    /// <summary>Where the info mark is: how a cell of this width asks for its details with the mouse.</summary>
    private enum InfoPlace
    {
        None,

        /// <summary>At the lower end, beside the times.</summary>
        Corner,

        /// <summary>At the end of the one line.</summary>
        End,

        /// <summary>Over the little text of a small cell: a press there is still the cell's.</summary>
        Middle,
    }

    /// <summary>The mouse came to the cell's info mark, or left it.</summary>
    internal event EventHandler<PointerRoutedEventArgs?>? InfoPointed;

    internal GuideSelection? Selection { get; private set; }

    /// <summary>The row of the list it is in.</summary>
    internal int Index { get; set; }

    /// <summary>The cell read aloud.</summary>
    internal string Label => _text?.Label ?? "";

    internal bool IsSelected => _face?.IsSelected == true;

    /// <summary>What the cell does for a screen reader: picks it, or watches its channel.</summary>
    internal Action<GuideCellView, bool>? Activated { get; set; }

    private InfoPlace Info => _text is not { IsDescribed: true } || _face is not { } face ? InfoPlace.None
        : face.Width - _shift < GuideCellText.WidthForTime ? InfoPlace.Middle : face.IsCompact ? InfoPlace.End : InfoPlace.Corner;

    /// <summary>Shows a cell.</summary>
    internal void Show(GuideCellFace face)
    {
        if (face == _face)
        {
            return;
        }
        var old = _face;
        _face = face;
        if (old is null || old.Cell != face.Cell || old.IsOn != face.IsOn || old.Texts != face.Texts)
        {
            bool isOther = Selection is null || Selection.ChannelId != face.ChannelId || Selection.CellKey != face.Cell.Key;
            Selection = new GuideSelection(face.ChannelId, face.Cell.Key);
            _text = GuideCellText.Of(face.Cell, face.IsOn, face.Texts.Zone);
            _lines = null;
            if (isOther)
            {
                _isOver = false;
                ShowInfo();
            }
        }
        (Width, Height) = (face.Width, face.Height);
        Canvas.SetZIndex(this, face.IsSelected ? 1 : 0);
        Paint();
        Write();
    }

    /// <summary>Another cell is to be shown in it, or none.</summary>
    internal void Leave()
    {
        _isOver = false;
        ShowInfo();
    }

    /// <summary>How much of the cell the grid's edges cut off: its text begins after that, and its info mark stays before it.</summary>
    internal void Cut(double shift, double past)
    {
        if (shift != _shift)
        {
            _shift = shift;
            _body.Margin = new Thickness(shift, 0, 0, 0);
            Write();
        }
        if (past != _past)
        {
            _past = past;
            PlaceInfo();
        }
    }

    /// <summary>Where the lines of time without listings are drawn: only around what is on screen of it.</summary>
    /// <param name="left">Where they begin, from the cell's own start.</param>
    internal void PlaceHatch(double left, double width)
    {
        if (_look is { IsHatched: true } && _face is { } face)
        {
            // What stands over at any side is cut by the ground. The width and the height are the same for most cells: then nothing is
            // drawn anew.
            (_hatchLines!.Width, _hatchLines.Height) = (width, face.Height);
            Canvas.SetLeft(_hatchLines, left - Edge);
        }
    }

    /// <summary>How much of the program on now has played, as a line along its foot.</summary>
    internal void SetElapsed(double share)
    {
        bool shows = share > 0 && _text is { IsDescribed: true };
        if (shows && _elapsed is null)
        {
            _elapsed = new Border { Height = ElapsedHeight, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
            _ground.Children.Add(_elapsed);
            _elapsed.Background = TvLook.Solid(_look!.Elapsed);
        }
        if (_elapsed is not null)
        {
            _elapsed.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
            _elapsed.Width = Math.Max(0, (_face!.Width - 2) * Math.Min(1, share));
        }
    }

    /// <summary>Whether a press there is the info mark's, which picks nothing.</summary>
    internal bool IsOnInfo(DependencyObject? source)
    {
        for (var at = source; at is not null && !ReferenceEquals(at, this); at = VisualTreeHelper.GetParent(at))
        {
            if (ReferenceEquals(at, _info))
            {
                return Info != InfoPlace.Middle;
            }
        }
        return false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GuideCellAutomationPeer(this);

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        SetOver(e.Pointer.PointerDeviceType == PointerDeviceType.Mouse);
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        SetOver(false);
    }

    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        SetOver(false);
    }

    private void SetOver(bool isOver)
    {
        if (_isOver != isOver)
        {
            _isOver = isOver;
            Paint();
            ShowInfo();
            Write();
        }
    }

    private void Write()
    {
        if (_face is not { } face || _text is not { } text)
        {
            return;
        }
        var lines = text.At(face.Width - _shift, face.IsCompact);
        bool hasInfo = _isOver && Info is InfoPlace.Corner or InfoPlace.End;
        bool isNew = lines != _lines;
        if (isNew && (_lines is null || _lines.IsCut != lines.IsCut))
        {
            // On what the cell shows, not on the cell: its name is read already.
            ToolTipService.SetToolTip(_ground, lines.IsCut ? text.Label : null);
        }
        _lines = lines;
        _body.Show(text, lines, face.IsCompact, hasInfo);
        PaintText();
        PlaceInfo();
    }

    private void Paint()
    {
        if (_face is not { } face)
        {
            return;
        }
        var look = GuideCellLook.Of(face, _isOver || FocusState == FocusState.Keyboard);
        _look = look;
        _ground.Background = TvLook.Solid(_isOver ? look.Hover : look.Ground);
        _ground.BorderBrush = look.IsDashed ? Clear : TvLook.Solid(look.Edge);
        // Over the ground, not in it: a rounded grid cuts what it holds at the inner side of its edge.
        Part(ref _dashes, look.IsDashed, _shell, 1, () => new Rectangle
        {
            RadiusX = Radius, RadiusY = Radius, StrokeThickness = 1, StrokeDashArray = [4, 3], IsHitTestVisible = false,
        });
        _dashes?.Stroke = TvLook.Solid(look.Edge);
        // In a canvas: a grid would cut off what is wider than the cell before it is moved into place.
        Part(ref _hatch, look.IsHatched, _ground, 0, () => new Canvas { Children = { (_hatchLines = GuideCellLook.NewHatch()) }, IsHitTestVisible = false });
        Part(ref _start, look.Start is not null, _shell, 1, () => new Border { BorderThickness = new Thickness(StartEdge, 0, 0, 0), CornerRadius = new CornerRadius(Radius), IsHitTestVisible = false });
        if (look.Start is { } start)
        {
            _start!.BorderBrush = TvLook.Solid(start);
        }
        _elapsed?.Background = TvLook.Solid(look.Elapsed);
        if (face.IsSelected && _ring is null)
        {
            _ring = new Border
            {
                BorderThickness = new Thickness(Ring), CornerRadius = new CornerRadius(Radius + Ring), Margin = new Thickness(-Ring), IsHitTestVisible = false,
                BorderBrush = (Brush)Application.Current.Resources["SiloPrimaryBrush"],
            };
            _shell.Children.Add(_ring);
        }
        _ring?.Visibility = face.IsSelected ? Visibility.Visible : Visibility.Collapsed;
        PaintText();
    }

    private void PaintText()
    {
        if (_look is { } look)
        {
            var muted = (Brush)Application.Current.Resources["SiloMutedBrush"];
            _body.Paint(look.IsMuted ? muted : (Brush)Application.Current.Resources["SiloForegroundBrush"], muted, TvLook.Solid(look.Mark), TvLook.Solid(look.MarkInk));
        }
    }

    // A part that few cells have.
    private static void Part<T>(ref T? part, bool shows, Grid into, int at, Func<T> make) where T : FrameworkElement
    {
        if (shows && part is null)
        {
            into.Children.Insert(at, part = make());
        }
        part?.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowInfo()
    {
        bool shows = _isOver && Info != InfoPlace.None;
        if (shows && _info is null)
        {
            _infoIcon = new HudIcon { Shape = "Info", Size = 14, Foreground = (Brush)Application.Current.Resources["SiloMutedBrush"] };
            _info = new Border
            {
                Width = InfoSize, Height = InfoSize, CornerRadius = new CornerRadius(InfoSize / 2), BorderThickness = new Thickness(1), Child = _infoIcon,
                Background = TvLook.Solid(TvLook.Border), BorderBrush = TvLook.Solid(TvLook.Border),
            };
            AutomationProperties.SetAccessibilityView(_info, AccessibilityView.Raw);
            _info.PointerEntered += (_, e) => PointAtInfo(e);
            _info.PointerMoved += (_, e) => PointAtInfo(e);
            _info.PointerExited += (_, _) =>
            {
                _infoIcon.Foreground = (Brush)Application.Current.Resources["SiloMutedBrush"];
                InfoPointed?.Invoke(this, null);
            };
            _shell.Children.Add(_info);
        }
        if (_info is not null)
        {
            _info.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
            PlaceInfo();
        }
    }

    private void PointAtInfo(PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse)
        {
            _infoIcon!.Foreground = (Brush)Application.Current.Resources["SiloForegroundBrush"];
            InfoPointed?.Invoke(this, e);
        }
    }

    // It keeps to the part of the cell that is on screen.
    private void PlaceInfo()
    {
        if (_info is null)
        {
            return;
        }
        var place = Info;
        _info.HorizontalAlignment = place == InfoPlace.Middle ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        _info.VerticalAlignment = place == InfoPlace.Corner ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        _body.Opacity = _isOver && place == InfoPlace.Middle ? FadedText : 1;
        _info.Margin = place == InfoPlace.Middle ? new Thickness(_shift, 0, _past, 0) : new Thickness(0, 0, _past + 4, place == InfoPlace.Corner ? 4 : 0);
    }
}

/// <summary>
/// A cell of the guide for screen readers and for a game controller: what it says, whether it is the picked one, and what OK does
/// there, which is to watch its channel.
/// </summary>
internal sealed partial class GuideCellAutomationPeer(GuideCellView owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider, ISelectionItemProvider
{
    private GuideCellView Cell => (GuideCellView)Owner;

    public bool IsSelected => Cell.IsSelected;

    public IRawElementProviderSimple? SelectionContainer => null;

    public void Invoke() => Cell.Activated?.Invoke(Cell, true);

    public void Select() => Cell.Activated?.Invoke(Cell, false);

    public void AddToSelection() => Select();

    // One cell is always the picked one.
    public void RemoveFromSelection()
    {
    }

    protected override string GetNameCore() => Cell.Label;

    protected override string GetClassNameCore() => nameof(GuideCellView);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

    protected override IList<AutomationPeer> GetChildrenCore() => [];

    protected override object? GetPatternCore(PatternInterface patternInterface) =>
        patternInterface is PatternInterface.Invoke or PatternInterface.SelectionItem ? this : base.GetPatternCore(patternInterface);
}
