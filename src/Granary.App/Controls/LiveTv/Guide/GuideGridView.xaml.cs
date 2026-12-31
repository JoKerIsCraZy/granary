using System.ComponentModel;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv.Guide;

/// <summary>
/// The grid of the guide. <see cref="GuideGridViewModel"/> knows where everything stands and what the keys do; this draws the part on
/// screen, moves it with the wheel, the mouse and a finger, and gives the focus to where the keyboard is.
/// </summary>
public sealed partial class GuideGridView : UserControl
{
    public static readonly DependencyProperty GuideProperty =
        DependencyProperty.Register(nameof(Guide), typeof(GuideViewModel), typeof(GuideGridView),
            new PropertyMetadata(null, (sender, e) => ((GuideGridView)sender).OnGuideChanged((GuideViewModel?)e.OldValue)));

    public static readonly DependencyProperty IsShortProperty =
        DependencyProperty.Register(nameof(IsShort), typeof(bool), typeof(GuideGridView), new PropertyMetadata(false, (sender, _) => ((GuideGridView)sender).Resize()));

    // Compact rows, and the ones of a low window, have less air around their cells.
    private const double LowRow = 60;

    private bool _isListening;
    private bool _isDrawAsked;

    public GuideGridView()
    {
        InitializeComponent();
        Tail.Background = GuideCellLook.Hatch;
        AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(OnPressed), handledEventsToo: true);
        AddHandler(PointerMovedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(OnMoved), handledEventsToo: true);
        AddHandler(PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(OnReleased), handledEventsToo: true);
        AddHandler(PointerCanceledEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(OnPullLost), handledEventsToo: true);
        PointerCaptureLost += OnPullLost;
        DoubleTapped += OnDoubleTapped;
        PreviewKeyDown += OnPreviewKeyDown;
        GotFocus += OnGotFocus;
        LosingFocus += OnLosingFocus;
        BringIntoViewRequested += OnBringIntoViewRequested;
        Loaded += (_, _) => Listen();
        Unloaded += OnUnloaded;
    }

    /// <summary>The line under a row, and its lighter share of the border's color.</summary>
    internal static Brush RowLine { get; } = TvLook.Solid(TvLook.WithAlpha(TvLook.Border, 0.7));

    /// <summary>The guide the grid is of.</summary>
    public GuideViewModel? Guide
    {
        get => (GuideViewModel?)GetValue(GuideProperty);
        set => SetValue(GuideProperty, value);
    }

    /// <summary>The window is low: the rows give up some of their air.</summary>
    public bool IsShort
    {
        get => (bool)GetValue(IsShortProperty);
        set => SetValue(IsShortProperty, value);
    }

    private GuideGridViewModel? Rows => Guide?.Grid;

    /// <summary>The room above and under a cell in a row of this height.</summary>
    internal static double InsetOf(double rowHeight) => rowHeight <= LowRow ? 4 : 8;

    protected override AutomationPeer OnCreateAutomationPeer() => new GuideGridAutomationPeer(this);

    private void OnGuideChanged(GuideViewModel? old)
    {
        StopListening(old);
        Handle.Of(Guide);
        Clear();
        if (IsLoaded)
        {
            Listen();
        }
    }

    private void Listen()
    {
        if (_isListening || Guide is not { } guide)
        {
            return;
        }
        _isListening = true;
        guide.Grid.Changed += OnGridChanged;
        guide.Grid.FocusAsked += OnFocusAsked;
        guide.PropertyChanged += OnGuidePropertyChanged;
        guide.Hover.PropertyChanged += OnHoverChanged;
        ColumnTitle.Text = AppText.Upper(AppText.Get("web.tv.guide.channelColumn"));
        AutomationProperties.SetName(ColumnTitle, AppText.Get("web.tv.guide.channelColumn"));
        RulerStartText.Text = AppText.Get("web.tv.guide.scheduleStart");
        RulerEndText.Text = AppText.Get("web.tv.guide.scheduleEnd");
        Resize();
        AskDraw();
    }

    // WinUI can raise Unloaded while the grid is still in the tree (DetailExtraCard): such an Unloaded changes nothing.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            StopListening(Guide);
        }
    }

    private void StopListening(GuideViewModel? guide)
    {
        StopMotion();
        HideCard();
        if (_isListening && guide is not null)
        {
            _isListening = false;
            guide.Grid.Changed -= OnGridChanged;
            guide.Grid.FocusAsked -= OnFocusAsked;
            guide.PropertyChanged -= OnGuidePropertyChanged;
            guide.Hover.PropertyChanged -= OnHoverChanged;
        }
    }

    private void OnGridChanged(object? sender, EventArgs e)
    {
        // A frame of a scroll draws what it moved by itself; anything else is drawn once, whatever changed together.
        if (!_isMoving)
        {
            AskDraw();
        }
    }

    private void OnGuidePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GuideViewModel.ColorBy) or nameof(GuideViewModel.OnlyKind))
        {
            AskDraw();
        }
    }

    private void AskDraw()
    {
        if (!_isDrawAsked)
        {
            _isDrawAsked = DispatcherQueue.TryEnqueue(() =>
            {
                if (_isDrawAsked)
                {
                    Draw();
                }
            });
        }
    }

    private void OnFrameSizeChanged(object sender, SizeChangedEventArgs e) => Resize();

    private void Resize()
    {
        // Inside the frame's line.
        var (width, height) = (Frame.ActualWidth - 2, Frame.ActualHeight - 2 - GuideGridViewModel.RulerHeight);
        if (IsLoaded && width > 0 && height > 0)
        {
            Rows?.Resize(width, height, IsShort);
        }
    }

    // What is scrolled out of its part of the grid is not drawn over the others.
    private void OnClippedSizeChanged(object sender, SizeChangedEventArgs e) =>
        ((UIElement)sender).Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
}

/// <summary>The grid for screen readers: named by the day it shows.</summary>
internal sealed partial class GuideGridAutomationPeer(GuideGridView owner) : FrameworkElementAutomationPeer(owner)
{
    protected override string GetNameCore() => ((GuideGridView)Owner).DayLabel();

    protected override string GetClassNameCore() => nameof(GuideGridView);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.DataGrid;
}
