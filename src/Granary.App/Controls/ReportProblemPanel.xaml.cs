using System.ComponentModel;
using Granary.Core.ViewModels.Issues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>The report dialog shared by the title page and the player.</summary>
public sealed partial class ReportProblemPanel : UserControl
{
    public ReportProblemPanel(ReportProblemViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelChanged;
    }

    public ReportProblemViewModel ViewModel { get; }

    /// <summary>Shows one fresh report. Cancel, Done or leaving the page closes the dialog.</summary>
    internal static async Task ShowAsync(XamlRoot root, ReportProblemViewModel report)
    {
        ReportProblemPanel? panel = null;
        ContentDialog? dialog = null;
        bool opened = false;
        void CloseWhenDone(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(ReportProblemViewModel.IsDone) && report.IsDone)
            {
                dialog?.Hide();
            }
        }
        try
        {
            opened = report.Open();
            if (!opened || report.IsDone)
            {
                return;
            }
            panel = new ReportProblemPanel(report);
            dialog = new ContentDialog
            {
                XamlRoot = root,
                Content = panel,
                DefaultButton = ContentDialogButton.None,
            };
            AutomationProperties.SetName(dialog, report.Title);
            report.PropertyChanged += CloseWhenDone;
            await dialog.ShowLocalizedAsync();
        }
        catch (Exception ex)
        {
            // Another dialog may already be open.
            App.Services.GetRequiredService<ILogger<ReportProblemPanel>>().LogWarning("The report dialog could not be shown: {Error}", ex.GetType().Name);
        }
        finally
        {
            report.PropertyChanged -= CloseWhenDone;
            if (panel is not null)
            {
                report.PropertyChanged -= panel.OnViewModelChanged;
            }
            if (opened)
            {
                // Esc or the remote's Back can close the dialog too.
                report.FinishCommand.Execute(null);
            }
        }
    }

    // Static because x:Bind function bindings in the template call them on the type. The web's chips: the chosen one its
    // default button (the accent, dark text), the others its outline button on a raised surface, so they read as buttons.
    public static Brush ChipBackground(bool selected) => Resource(selected ? "SiloPrimaryBrush" : "SiloSurfaceRaisedBrush");

    public static Brush ChipBorder(bool selected) => Resource(selected ? "SiloPrimaryBrush" : "SiloBorderBrush");

    public static Brush ChipForeground(bool selected) => Resource(selected ? "SiloOnPrimaryBrush" : "SiloForegroundBrush");

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];

    private void OnCategoryClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ReportCategoryChoice choice })
        {
            ViewModel.ChooseCategoryCommand.Execute(choice);
        }
    }

    // Sent: focus moves to Done, so a keyboard or a remote is not left on a button that went away.
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportProblemViewModel.IsSent) && ViewModel.IsSent)
        {
            DispatcherQueue.TryEnqueue(() => DoneButton.Focus(FocusState.Programmatic));
        }
    }
}
