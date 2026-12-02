using System.ComponentModel;
using Granary.Core.ViewModels.Issues;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>The report dialog's content; <see cref="DetailHero"/> shows it in a dialog for <see cref="ViewModel"/>.</summary>
public sealed partial class ReportProblemPanel : UserControl
{
    public ReportProblemPanel(ReportProblemViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelChanged;
    }

    public ReportProblemViewModel ViewModel { get; }

    /// <summary>The dialog closed: the panel stops following the view model, which lives with the title's page.</summary>
    public void Detach() => ViewModel.PropertyChanged -= OnViewModelChanged;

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
