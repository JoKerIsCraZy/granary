using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

public sealed partial class AdminInsightsView : UserControl
{
    public AdminInsightsView()
    {
        ViewModel = App.Services.GetRequiredService<AdminInsightsViewModel>();
        InitializeComponent();
        RangePicker.ItemsSource = ViewModel.Ranges;
        RangePicker.SelectedIndex = ViewModel.RangeIndex;
        RangePicker.SelectionChanged += OnRangeChanged;
    }

    public AdminInsightsViewModel ViewModel { get; }

    public void Release()
    {
        RangePicker.SelectionChanged -= OnRangeChanged;
        Bindings.StopTracking();
    }

    private async void OnRangeChanged(object sender, SelectionChangedEventArgs e) => await ViewModel.ShowRangeAsync(RangePicker.SelectedIndex);
}
