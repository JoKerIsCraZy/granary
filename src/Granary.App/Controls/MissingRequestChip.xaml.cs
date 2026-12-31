using System.ComponentModel;
using Granary.App.Views;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

public sealed partial class MissingRequestChip : UserControl
{
    public static readonly DependencyProperty RequestProperty = DependencyProperty.Register(nameof(Request), typeof(SeasonRequest), typeof(MissingRequestChip),
        new PropertyMetadata(null, OnRequestChanged));

    public MissingRequestChip()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
        Loaded += (_, _) => Follow(Request);
        Unloaded += (_, _) =>
        {
            if (!IsLoaded)
            {
                Follow(null);
            }
        };
    }

    /// <summary>The chip came, went, or takes a press or none: the card's arrow keys change with it.</summary>
    public event EventHandler? PressChanged;

    public SeasonRequest? Request
    {
        get => (SeasonRequest?)GetValue(RequestProperty);
        set => SetValue(RequestProperty, value);
    }

    /// <summary>The chip's button while it takes a press, for the arrow keys.</summary>
    internal Button? Pressable => Visibility == Visibility.Visible && Request is { } request && TakesPress(request.Kind) ? Act : null;

    // Instance methods because x:Bind's functions are called on the control. They are skipped without a request, so the whole
    // chip hides then (OnRequestChanged).
    public Visibility ShowsChip(SeasonRequestKind kind) => Shows(kind != SeasonRequestKind.None);

    public bool TakesPress(SeasonRequestKind kind) => kind is SeasonRequestKind.Requestable or SeasonRequestKind.Followable;

    public Brush ChipBrush(SeasonRequestKind kind) =>
        (Brush)Application.Current.Resources[kind == SeasonRequestKind.Requested ? "SiloMutedBrush" : "SiloForegroundBrush"];

    public double ChipOpacity(bool isPending) => isPending ? 0.6 : 1;

    public string ChipGlyph(SeasonRequestKind kind, bool isFollowing) => kind switch
    {
        SeasonRequestKind.Requestable => "\uE710",
        SeasonRequestKind.Followable => TitlePage.BellGlyph(isFollowing),
        _ => "\uE823",
    };

    public Visibility ShowsGlyph(bool isPending) => Shows(!isPending);

    public Visibility Shows(bool shows) => shows ? Visibility.Visible : Visibility.Collapsed;

    private SeasonRequest? _followed;

    private static void OnRequestChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var chip = (MissingRequestChip)sender;
        chip.Visibility = chip.Shows(e.NewValue is not null);
        chip.Follow(chip.IsLoaded ? chip.Request : null);
    }

    // Only while the card is in the tree: the season's request outlives it.
    private void Follow(SeasonRequest? request)
    {
        if (!ReferenceEquals(_followed, request))
        {
            _followed?.PropertyChanged -= OnRequestPropertyChanged;
            _followed = request;
            _followed?.PropertyChanged += OnRequestPropertyChanged;
        }
        ShowHint();
    }

    private void OnRequestPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SeasonRequest.Kind) or nameof(SeasonRequest.Hint))
        {
            ShowHint();
        }
    }

    // An empty tooltip would show as an empty box.
    private void ShowHint()
    {
        ToolTipService.SetToolTip(Act, Request?.Hint is { Length: > 0 } hint ? hint : null);
        PressChanged?.Invoke(this, EventArgs.Empty);
    }
}
