using System.ComponentModel;
using Granary.Core.ViewModels.Admin;
using Granary.Core.ViewModels.Issues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Granary.App.Controls;

/// <summary>The list, filters and timeline shared by the two issue pages.</summary>
public sealed partial class IssueQueuePanel : UserControl
{
    private readonly Action _scrollToTop;
    private CancellationTokenSource? _search;

    public IssueQueuePanel(IssueQueueViewModel viewModel, Action scrollToTop, DataTemplate? adminDetails = null)
    {
        ViewModel = viewModel;
        _scrollToTop = scrollToTop;
        InitializeComponent();
        if (ViewModel is AdminIssuesViewModel admin)
        {
            Category.ItemsSource = admin.Categories;
            Category.SelectedIndex = 0;
            Category.SelectionChanged += OnCategoryChanged;
            Search.TextChanged += OnSearchChanged;
            DetailHost.ContentTemplate = adminDetails;
            DetailHost.Content = admin;
        }
        ViewModel.PropertyChanged += OnPageChanged;
    }

    public IssueQueueViewModel ViewModel { get; }

    public void Release()
    {
        _search?.Cancel();
        Search.TextChanged -= OnSearchChanged;
        Category.SelectionChanged -= OnCategoryChanged;
        DetailHost.Content = null;
        ViewModel.PropertyChanged -= OnPageChanged;
        Bindings.StopTracking();
    }

    public static BitmapImage? Poster(Uri? url) => Artwork.Load(url, 44);

    public static Brush StatusBrush(string status) => (Brush)Application.Current.Resources[status switch
    {
        "open" => "SiloWarningBrush",
        "resolved" => "SiloSuccessBrush",
        _ => "SiloMutedBrush",
    }];

    public Brush StatusFill(string status) => WebBadge.Fill(Tone(status));

    public Brush StatusBorder(string status) => WebBadge.Border(Tone(status));

    public Brush StatusText(string status) => WebBadge.Text(Tone(status));

    private static BadgeTone Tone(string status) => status switch
    {
        "open" => BadgeTone.Primary,
        "resolved" => BadgeTone.Secondary,
        _ => BadgeTone.Outline,
    };

    public Visibility Unless(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.HasDetail)
            || (e.PropertyName == nameof(ViewModel.HasError) && ViewModel.HasError)
            || (e.PropertyName == nameof(ViewModel.HasNotice) && ViewModel.HasNotice))
        {
            _scrollToTop();
        }
    }

    private void OnFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string value })
        {
            Run(() => ViewModel.FilterAsync(value));
        }
    }

    private void OnIssueClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            _search?.Cancel();
            Run(() => ViewModel is AdminIssuesViewModel admin
                ? admin.ShowFromQueueAsync(id, Search.Text)
                : ViewModel.ShowAsync(id));
        }
    }

    private void OnCategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        _search?.Cancel();
        Run(SearchAsync);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => Run(async () =>
    {
        // The web waits 300 ms after the last edit before asking the server.
        _search?.Cancel();
        using var search = _search = new CancellationTokenSource();
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(300), search.Token);
            if (!search.IsCancellationRequested)
            {
                await SearchAsync();
            }
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(search, _search))
            {
                _search = null;
            }
        }
    });

    private Task SearchAsync() => ViewModel is AdminIssuesViewModel admin
        ? admin.SearchAsync(Search.Text, Category.SelectedIndex)
        : Task.CompletedTask;

    private static async void Run(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<IssueQueuePanel>>().LogError("The issue page could not update: {Failure}", ex.GetType().Name);
        }
    }
}
