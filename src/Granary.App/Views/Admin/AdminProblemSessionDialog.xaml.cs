using System.ComponentModel;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

/// <summary>The session behind a row in Recent problems. Its neighbours belong to this page only.</summary>
public sealed partial class AdminProblemSessionDialog : ContentDialog
{
    public AdminProblemSessionDialog(AdminInsightsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        AdminDialogs.Dress(this, AdminDialogs.Default, DetailRoot);
    }

    public AdminInsightsViewModel ViewModel { get; }

    public async Task ShowSessionAsync(AdminInsightRow row)
    {
        var read = ViewModel.OpenSessionAsync(row);
        ViewModel.PropertyChanged += OnViewModelChanged;
        try
        {
            if (ViewModel.HasReport)
            {
                await this.ShowLocalizedAsync();
            }
        }
        finally
        {
            ViewModel.PropertyChanged -= OnViewModelChanged;
            ViewModel.CloseSession();
            Bindings.StopTracking();
        }
        await read;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.HasReport) && !ViewModel.HasReport)
        {
            Hide();
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Hide();
}
