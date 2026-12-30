using Granary.App.Controls;
using Granary.Core.ViewModels.Issues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>A notification opens one report by its id. The sidebar opens the whole list.</summary>
public sealed partial class IssuesPage : Page
{
    private readonly IssueQueuePanel _queue;

    public IssuesPage()
    {
        ViewModel = App.Services.GetRequiredService<MyIssuesViewModel>();
        InitializeComponent();
        _queue = new IssueQueuePanel(ViewModel, () => Scroller.ChangeView(null, 0, null, disableAnimation: true));
        QueueHost.Content = _queue;
    }

    public MyIssuesViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        try
        {
            await ViewModel.OpenAsync(e.Parameter as string);
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<IssuesPage>>().LogError("Reports could not be opened: {Failure}", ex.GetType().Name);
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _queue.Release();
        ViewModel.Close();
        Bindings.StopTracking();
    }
}
