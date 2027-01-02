using System.ComponentModel;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>The dialog "Request seasons" of a library series, opened from its ⋯ menu.</summary>
public sealed partial class RequestMissingSeasonsPanel : UserControl
{
    public RequestMissingSeasonsPanel(RequestMissingSeasonsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public RequestMissingSeasonsViewModel ViewModel { get; }

    // Instance helper because x:Bind function bindings call it on the control.
    public Visibility Hide(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Shows the dialog until the request went out, Cancel, or the page is left. A failed request keeps it open.</summary>
    internal static async Task ShowAsync(XamlRoot root, RequestMissingSeasonsViewModel request)
    {
        if (!request.Open())
        {
            return;
        }
        RequestMissingSeasonsPanel? panel = null;
        ContentDialog? dialog = null;
        void Follow(object? sender, PropertyChangedEventArgs e)
        {
            if (dialog is null)
            {
                return;
            }
            if (e.PropertyName == nameof(RequestMissingSeasonsViewModel.SubmitLabel))
            {
                dialog.PrimaryButtonText = request.SubmitLabel;
            }
            else if (e.PropertyName == nameof(RequestMissingSeasonsViewModel.IsDone) && request.IsDone)
            {
                dialog.Hide();
            }
        }
        void Enable(object? sender, EventArgs e)
        {
            if (dialog is not null)
            {
                dialog.IsPrimaryButtonEnabled = request.SubmitCommand.CanExecute(null);
            }
        }
        request.PropertyChanged += Follow;
        request.SubmitCommand.CanExecuteChanged += Enable;
        try
        {
            panel = new RequestMissingSeasonsPanel(request);
            dialog = new ContentDialog
            {
                XamlRoot = root,
                Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
                Title = AppText.Get("web.requests.seasons.title"),
                Content = panel,
                PrimaryButtonText = request.SubmitLabel,
                IsPrimaryButtonEnabled = request.SubmitCommand.CanExecute(null),
                CloseButtonText = AppText.Get("common.cancel"),
                DefaultButton = ContentDialogButton.Primary,
            };
            // It closes once the server took the request, not with the press.
            dialog.PrimaryButtonClick += (_, args) =>
            {
                args.Cancel = true;
                request.SubmitCommand.Execute(null);
            };
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            // Another dialog may already be open.
            App.Services.GetRequiredService<ILogger<RequestMissingSeasonsPanel>>().LogWarning("The season request dialog could not be shown: {Error}", ex.GetType().Name);
        }
        finally
        {
            request.PropertyChanged -= Follow;
            request.SubmitCommand.CanExecuteChanged -= Enable;
            // The view model outlives the dialog, with the page.
            panel?.Bindings.StopTracking();
            request.Close();
        }
    }
}
