using System.ComponentModel;
using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>Silo's three-column device explorer. The account list and detail panel scroll independently.</summary>
public sealed partial class AdminDevicesView : UserControl
{
    private readonly DispatcherQueueTimer _delay;
    private bool _active;
    private bool _pending;
    private bool _building;
    private ContentDialog? _dialog;
    private DeviceFilter _filter = new();

    public AdminDevicesView()
    {
        ViewModel = App.Services.GetRequiredService<AdminDevicesViewModel>();
        InitializeComponent();
        _delay = DispatcherQueue.CreateTimer();
        _delay.IsRepeating = false;
        _delay.Interval = TimeSpan.FromMilliseconds(225);
        WeakTick.Subscribe(_delay, this, static view => view.SearchNow());
        BuildFilters();
    }

    public AdminDevicesViewModel ViewModel { get; }
    public event Action<string>? UserRequested;
    public event Action<FrameworkElement>? JumpRequested;

    public string Subtitle => string.Concat(AppText.Runs("web.admin.devices.subtitle", ("shortcut", "Ctrl+K")).Select(r => r.Text));
    public string GroupByLabel => AppText.Upper(Text("groupBy.label"));
    public string DensityLabel => AppText.Upper(Text("stats.density"));
    public InfoBarSeverity Severity(bool error) => error ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    internal static string Text(string key) => AppText.Get($"web.admin.devices.{key}");
    private static Brush Paint(string key) => (Brush)Application.Current.Resources[key];
    private static TextBlock Label(string value, int size = 13, bool muted = false, bool strong = false) => new()
    {
        Text = value,
        Foreground = Paint(muted ? "SiloMutedBrush" : "SiloForegroundBrush"),
        FontSize = size,
        FontFamily = (FontFamily)Application.Current.Resources[strong ? "SiloFontSemiBold" : "SiloFontRegular"],
        FontWeight = strong ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Button ActionButton(object content, string? name = null, string style = "AdminGhostButtonStyle")
    {
        var button = new Button { Content = content, Style = (Style)Resources[style], FontSize = 12, Padding = new Thickness(9, 6, 9, 6) };
        if (name is not null)
        {
            AutomationProperties.SetName(button, name);
        }
        return button;
    }

    private static Grid Pair(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(left);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    private static void Highlight(Button button, bool selected)
    {
        button.Background = Paint(selected ? "SiloPrimaryTint15Brush" : "SiloBackgroundBrush");
        button.Foreground = Paint(selected ? "SiloForegroundBrush" : "SiloMutedBrush");
        button.BorderBrush = Paint(selected ? "SiloPrimaryTint40Brush" : "SiloBorderBrush");
        button.BorderThickness = new Thickness(1);
        AutomationProperties.SetItemStatus(button, selected ? "✓" : "");
    }

    public async Task ActivateAsync()
    {
        _active = true;
        ViewModel.PropertyChanged += OnChanged;
        await ViewModel.ActivateAsync();
    }

    public void Deactivate()
    {
        _active = false;
        _delay.Stop();
        _dialog?.Hide();
        ViewModel.PropertyChanged -= OnChanged;
        ViewModel.Deactivate();
        Bindings.StopTracking();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ViewModel.Active) && !ViewModel.Active)
        {
            _dialog?.Hide();
            _delay.Stop();
            Groups.Children.Clear();
            DetailBody.Children.Clear();
            Stats.Children.Clear();
            Histogram.Children.Clear();
        }
        // Local expand/collapse publishes Groups without a busy transition. Async loads redraw once at Ready.
        if (args.PropertyName == nameof(ViewModel.Groups) && _active && ViewModel.Ready)
        {
            DrawDirectory();
        }
        if (args.PropertyName == nameof(ViewModel.Ready) && ViewModel.Ready)
        {
            if (_pending && !_delay.IsRunning)
            {
                DispatcherQueue.TryEnqueue(SearchNow);
            }
            Draw();
        }
    }

    private void Draw()
    {
        if (!_active || !ViewModel.Active)
        {
            return;
        }
        _building = true;
        try
        {
            DrawFilters();
            DrawDirectory();
            DrawDetail();
        }
        finally
        {
            _building = false;
        }
    }

    private void OnWidth(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width == e.PreviousSize.Width || e.NewSize.Width < 1)
        {
            return;
        }
        bool narrow = e.NewSize.Width < 690;
        bool stack = e.NewSize.Width < 965;
        Grid.SetColumn(SearchInput, narrow ? 0 : 1);
        Grid.SetRow(SearchInput, narrow ? 1 : 0);
        SearchInput.Width = narrow ? double.NaN : 340;
        FacetColumn.Width = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(e.NewSize.Width >= 1200 ? 220 : 200);
        ListColumn.Width = narrow ? new GridLength(0) : stack ? new GridLength(1, GridUnitType.Star)
            : new GridLength(e.NewSize.Width >= 1200 ? 380 : 320);
        DetailColumn.Width = stack ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Columns.ColumnSpacing = narrow ? 0 : 16;
        Grid.SetColumn(ListCard, narrow ? 0 : 1);
        Grid.SetRow(ListCard, narrow ? 1 : 0);
        Grid.SetColumn(DetailsCard, stack ? 0 : 2);
        Grid.SetColumnSpan(DetailsCard, stack ? 3 : 1);
        Grid.SetRow(DetailsCard, narrow ? 2 : stack ? 1 : 0);
        double height = XamlRoot?.Size.Height ?? 980;
        DirectoryScroll.MaxHeight = Math.Max(225, height - (stack ? 405 : 320));
        DetailScroll.MaxHeight = Math.Max(275, height - 278);
    }

    private void OnFind(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_active)
        {
            return;
        }
        args.Handled = true;
        SearchInput.Focus(FocusState.Keyboard);
        SearchInput.SelectAll();
    }

    private void OnJump(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_active || _dialog is not null)
        {
            return;
        }
        args.Handled = true;
        JumpRequested?.Invoke(SearchInput);
    }

    private void OnSearch(object sender, TextChangedEventArgs args)
    {
        if (_active && !_building)
        {
            Queue(_filter with { Query = SearchInput.Text }, delay: true);
        }
    }

    private void Queue(DeviceFilter filter, bool delay = false)
    {
        if (!_active || !ViewModel.Active || _building)
        {
            return;
        }
        _filter = filter;
        _pending = true;
        _delay.Stop();
        if (delay)
        {
            _delay.Start();
        }
        else
        {
            SearchNow();
        }
    }

    private async void SearchNow()
    {
        if (!_active || !ViewModel.Ready || !_pending)
        {
            return;
        }
        _pending = false;
        await ViewModel.FilterAsync(_filter);
    }

    private void OnClear(object sender, RoutedEventArgs args)
    {
        SearchInput.Text = "";
        Queue(new DeviceFilter(GroupBy: _filter.GroupBy));
    }

    private async void OnRetry(object sender, RoutedEventArgs args)
    {
        if (!ViewModel.Ready)
        {
            return;
        }
        if (_filter != ViewModel.Filter)
        {
            await ViewModel.FilterAsync(_filter);
        }
        else
        {
            await ViewModel.RefreshAsync();
        }
    }

    private async void OnMore(object sender, RoutedEventArgs args) => await ViewModel.MoreAsync();
}
