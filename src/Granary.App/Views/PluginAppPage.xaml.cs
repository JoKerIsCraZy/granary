using System.ComponentModel;
using Granary.App.Services;
using Granary.Core.Plugins;
using Granary.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.UI;

namespace Granary.App.Views;

/// <summary>
/// A plugin's page from the sidebar's Apps; the parameter is its <see cref="PluginApp.Key"/>. Its browser is made for each
/// launch and closed with the page (PluginAppPage.Browser.cs), so the page is not kept: Back to it launches it anew.
/// </summary>
public sealed partial class PluginAppPage : Page
{
    private readonly ILogger<PluginAppPage> _logger;

    public PluginAppPage()
    {
        ViewModel = App.Services.GetRequiredService<PluginAppViewModel>();
        _logger = App.Services.GetRequiredService<ILogger<PluginAppPage>>();
        InitializeComponent();
        ViewModel.Opened += OnOpened;
        ViewModel.PropertyChanged += OnViewModelChanged;
    }

    public PluginAppViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        try
        {
            await ViewModel.OpenAsync(e.Parameter as string ?? "");
        }
        catch (Exception ex)
        {
            // An async void handler must not throw; a failed launch is already shown by the page.
            _logger.LogError(ex, "A plugin's page could not be opened");
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.Close();
        base.OnNavigatedFrom(e);
    }

    private void OnOpened(object? sender, PluginPage page)
    {
        TearDown();
        // Out of sight until the page shows, so no blank page flashes up.
        var web = new WebView2 { FlowDirection = FlowDirection.LeftToRight, DefaultBackgroundColor = (Color)Application.Current.Resources["SiloBackgroundColor"], Opacity = 0 };
        AutomationProperties.SetName(web, ViewModel.Title);
        _web = web;
        WebHost.Child = web;
        StartBrowser(web, page);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PluginAppViewModel.State))
        {
            return;
        }
        switch (ViewModel.State)
        {
            case PluginAppState.Open when _web is { } web:
                web.Opacity = 1;
                break;
            case PluginAppState.Failed:
                bool hadFocus = _web is { FocusState: not FocusState.Unfocused };
                TearDown();
                if (hadFocus)
                {
                    RetryButton.Focus(FocusState.Programmatic);
                }
                break;
            case PluginAppState.Closed:
                TearDown();
                break;
        }
    }
}
