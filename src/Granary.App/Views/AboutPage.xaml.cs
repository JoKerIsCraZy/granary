using System.ComponentModel;
using System.Diagnostics;
using Granary.Core;
using Granary.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>About Granary, reached below the profile in the main sidebar.</summary>
public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        ViewModel = ActivatorUtilities.CreateInstance<AboutViewModel>(App.Services);
        InitializeComponent();
    }

    public AboutViewModel ViewModel { get; }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        // The shared updater outlives both the page bindings and the view model's subscription.
        Bindings.StopTracking();
        ViewModel.Detach();
    }

    private void OnViewLicenseClick(object sender, RoutedEventArgs e) => OpenText(ViewModel.LicensePath);

    private void OnViewExceptionClick(object sender, RoutedEventArgs e) => OpenText(ViewModel.ExceptionPath);

    private void OnViewNoticesClick(object sender, RoutedEventArgs e) => OpenText(ViewModel.NoticesPath);

    private void OnOpenDataClick(object sender, RoutedEventArgs e) => OpenFolder(ViewModel.DataDirectory);

    // The logs folder is made with the first log line; before that, its parent.
    private void OnOpenLogsClick(object sender, RoutedEventArgs e) =>
        OpenFolder(Directory.Exists(ViewModel.LogsDirectory) ? ViewModel.LogsDirectory : ViewModel.DataDirectory);

    // Notepad: the licence has no extension, and Windows knows no app for .md by default. A missing file is not offered to
    // be made, nor a missing folder swapped for Documents.
    private static void OpenText(string path)
    {
        if (File.Exists(path))
        {
            Start(WindowsPrograms.Notepad, path);
        }
        else
        {
            Logger().LogWarning("{File} is missing next to Granary", Path.GetFileName(path));
        }
    }

    private static void OpenFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Start(WindowsPrograms.Explorer, path);
        }
        else
        {
            Logger().LogWarning("Granary's folder {Folder} does not exist yet", path);
        }
    }

    private static ILogger Logger() => App.Services.GetRequiredService<ILoggerFactory>().CreateLogger<AboutPage>();

    private static void Start(string program, string path)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false };
            start.ArgumentList.Add(path);
            using var process = Process.Start(start);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Logger().LogWarning(ex, "Could not open {Program}", program);
        }
    }
}
