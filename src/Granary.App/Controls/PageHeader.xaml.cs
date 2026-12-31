using System.ComponentModel;
using Granary.Core.Navigation;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>
/// A plain page's title, its line and its buttons, as the web's <c>PageHeader</c>. While the administrator's activity
/// indicator shows over the page's top right corner, buttons that end there keep clear of it, as the web's
/// <c>clear-activity-button</c> does.
/// </summary>
public sealed partial class PageHeader : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(PageHeader), new PropertyMetadata(""));

    public static readonly DependencyProperty SubtitleProperty =
        DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(PageHeader), new PropertyMetadata(""));

    public static readonly DependencyProperty ActionsProperty =
        DependencyProperty.Register(nameof(Actions), typeof(object), typeof(PageHeader), new PropertyMetadata(null));

    private readonly ServerActivityViewModel _activity;
    // The page's scroller, which is as wide as the page.
    private FrameworkElement? _page;

    public PageHeader()
    {
        _activity = App.Services.GetRequiredService<ServerActivityViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += (_, _) => KeepClear();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>One sentence on what the page is for, under the title; a blank one holds the line's place.</summary>
    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    /// <summary>The page's buttons, level with the title at the right.</summary>
    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public Visibility Shows(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        OnUnloaded(sender, e);
        _activity.PropertyChanged += OnActivityChanged;
        _page = Scroller();
        if (_page is not null)
        {
            // A column held to its widest moves in a wider window without changing its own size.
            _page.SizeChanged += OnPageSizeChanged;
        }
        KeepClear();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _activity.PropertyChanged -= OnActivityChanged;
        if (_page is not null)
        {
            _page.SizeChanged -= OnPageSizeChanged;
            _page = null;
        }
    }

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e) => KeepClear();

    private void OnActivityChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ServerActivityViewModel.IsVisible))
        {
            KeepClear();
        }
    }

    private void KeepClear()
    {
        if (_page is null)
        {
            return;
        }
        double end = TransformToVisual(_page).TransformPoint(new Point(ActualWidth, 0)).X;
        Row.EndInset = _activity.IsVisible ? ActivityIndicatorPlace.InsetFor(_page.ActualWidth, end) : 0;
    }

    private ScrollViewer? Scroller()
    {
        DependencyObject? parent = VisualTreeHelper.GetParent(this);
        while (parent is not (null or ScrollViewer))
        {
            parent = VisualTreeHelper.GetParent(parent);
        }
        return parent as ScrollViewer;
    }
}
