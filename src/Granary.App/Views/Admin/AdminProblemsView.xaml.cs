using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace Granary.App.Views.Admin;

public sealed partial class AdminProblemsView : UserControl
{
    private AdminProblemSessionDialog? _dialog;

    public AdminProblemsView()
    {
        ViewModel = App.Services.GetRequiredService<AdminInsightsViewModel>();
        InitializeComponent();
    }

    public AdminInsightsViewModel ViewModel { get; }

    public void Release()
    {
        _dialog?.Hide();
        Bindings.StopTracking();
    }

    public static Brush NumberBrush(bool warning) =>
        (Brush)Application.Current.Resources[warning ? "SiloWarningBrush" : "SiloForegroundBrush"];

    public static Brush SelectionBrush(bool selected) => new SolidColorBrush(Color.FromArgb(selected ? (byte)32 : (byte)0, 255, 255, 255));

    public static TextDecorations Link(bool link) => link ? TextDecorations.Underline : TextDecorations.None;

    public static Brush SeriesBrush(int index) => new SolidColorBrush(SeriesColor(index, 255));

    public static Brush TintBrush(int index) => new SolidColorBrush(SeriesColor(index, 38));

    private void OnDistributionChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (sender is ContentControl host)
        {
            host.Content = args.NewValue is ProblemChart { HasData: true } chart ? AdminInsightsView.ProblemHistogram(chart) : null;
        }
    }

    // ProblemDistribution overrides the standard chart palette with destructive-label, warning and indigo-300.
    private static Color SeriesColor(int index, byte alpha) => index switch
    {
        0 => Color.FromArgb(alpha, 243, 115, 115),
        1 => Color.FromArgb(alpha, 234, 181, 50),
        _ => Color.FromArgb(alpha, 165, 180, 252),
    };

    // The header and data rows use the same star widths. On a narrow window only the table scrolls sideways.
    private void OnTableSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is ScrollViewer { Content: StackPanel table } && e.NewSize.Width > 0)
        {
            table.Width = Math.Max(table.MinWidth, e.NewSize.Width);
        }
    }

    private async void OnMethodChanged(object sender, SelectionChangedEventArgs e) => await ViewModel.SelectMethodAsync(((ComboBox)sender).SelectedIndex);

    private async void OnReasonChanged(object sender, SelectionChangedEventArgs e) => await ViewModel.SelectReasonAsync(((ComboBox)sender).SelectedIndex);

    private async void OnGroupChanged(object sender, SelectionChangedEventArgs e) => await ViewModel.SelectGroupAsync(((ComboBox)sender).SelectedIndex);

    private async void OnGroup(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProblemGroupRow group })
        {
            await ViewModel.ApplyGroupAsync(group);
        }
    }

    private async void OnChip(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProblemChip chip })
        {
            await ViewModel.RemoveChipAsync(chip);
        }
    }

    private async void OnPageSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { Tag: ProblemPage page } picker && picker.SelectedIndex != page.SizeIndex)
        {
            await ViewModel.ResizeAsync(page.List, picker.SelectedIndex);
        }
    }

    private async void OnFirst(object sender, RoutedEventArgs e) => await MoveAsync(sender, 0);

    private async void OnPrevious(object sender, RoutedEventArgs e) => await MoveAsync(sender, -1);

    private async void OnNext(object sender, RoutedEventArgs e) => await MoveAsync(sender, 1);

    private Task MoveAsync(object sender, int direction) => sender is Button { Tag: ProblemPage page }
        ? ViewModel.ChangePageAsync(page.List, direction) : Task.CompletedTask;

    private async void OnSummary(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string kind })
        {
            bool refusals = kind is "policy" or "fault" or "not_supported";
            await ViewModel.FilterKindAsync(refusals ? ProblemList.Refusals : ProblemList.Problems, kind);
            if (ViewModel.HasReport && !ViewModel.HasError)
            {
                (refusals ? RefusalsPanel : ProblemsPanel).StartBringIntoView();
            }
        }
    }

    private async void OnLegend(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProblemSeries series })
        {
            var chart = series.List == ProblemList.Problems ? ViewModel.ProblemChart : ViewModel.RefusalChart;
            await ViewModel.FilterKindAsync(series.List, chart.KindAt(chart.SelectedIndex) == series.Kind ? null : series.Kind);
        }
    }

    private async void OnKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { Tag: ProblemChart chart } picker && picker.SelectedIndex >= 0 && picker.SelectedIndex != chart.SelectedIndex)
        {
            await ViewModel.FilterKindAsync(chart.List, chart.KindAt(picker.SelectedIndex));
        }
    }

    private async void OnSession(object sender, RoutedEventArgs e)
    {
        if (_dialog is not null || sender is not Button { Tag: AdminInsightRow row } || !row.CanOpen || ViewModel.IsLoading)
        {
            return;
        }
        var dialog = new AdminProblemSessionDialog(ViewModel) { XamlRoot = XamlRoot };
        _dialog = dialog;
        try
        {
            await dialog.ShowSessionAsync(row);
        }
        finally
        {
            _dialog = null;
        }
    }
}
