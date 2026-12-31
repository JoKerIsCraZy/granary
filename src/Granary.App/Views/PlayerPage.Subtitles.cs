using System.ComponentModel;
using Granary.Core.Api.Subtitles;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Player;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

namespace Granary.App.Views;

// The subtitle menu's footer. While a panel is open the player's keys and the fading controls wait.
public sealed partial class PlayerPage
{
    public SubtitleAiViewModel SubtitleAi { get; } = App.Services.GetRequiredService<SubtitleAiViewModel>();

    // Made when first opened, then kept: the languages chosen stay while the page plays.
    private AddSubtitlesViewModel? _addSubtitles;

    private bool IsPanelOpen => AddSubtitlesPanel.Visibility == Visibility.Visible || SubtitleAi.IsVisible || ViewModel.IsAppearanceOpen
        || _channelTray is not null;

    private void InitializeSubtitlePanels()
    {
        ViewModel.AttachSubtitleAi(SubtitleAi);
        AiPanel.ViewModel = SubtitleAi;
        SubtitleAi.IsCompact = IsCompact;
        RegisterPropertyChangedCallback(IsCompactProperty, (_, _) => SubtitleAi.IsCompact = IsCompact);
        SubtitleAi.PropertyChanged += OnSubtitleAiChanged;
        AppearancePanel.ViewModel = ViewModel;
        MarkerPanel.ViewModel = ViewModel;
        ViewModel.PropertyChanged += OnSubtitlePanelsPropertyChanged;
        ViewModel.MarkerEditor.PropertyChanged += OnMarkerEditorPropertyChanged;
    }

    private void StopSubtitlePanels()
    {
        SubtitleAi.PropertyChanged -= OnSubtitleAiChanged;
        ViewModel.PropertyChanged -= OnSubtitlePanelsPropertyChanged;
        ViewModel.MarkerEditor.PropertyChanged -= OnMarkerEditorPropertyChanged;
        if (_addSubtitles is { } addSubtitles)
        {
            addSubtitles.CloseRequested -= OnAddSubtitlesCloseRequested;
            addSubtitles.Added -= OnSubtitleAdded;
        }
    }

    private void OnSubtitleAiClick(object sender, RoutedEventArgs e)
    {
        SubtitleMenu.Hide();
        _ = SubtitleAi.OpenAsync();
        ShowControls();
    }

    private void OnSubtitleAiChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SubtitleAiViewModel.IsOpen) && !SubtitleAi.IsVisible)
        {
            KeepFocusInPage(SubtitleButton);
        }
        else if (SubtitleAi.IsVisible && e.PropertyName is nameof(SubtitleAiViewModel.IsVisible) or nameof(SubtitleAiViewModel.IsBusy))
        {
            AiPanel.FocusFirst();
        }
    }

    private void OnAddSubtitlesClick(object sender, RoutedEventArgs e)
    {
        SubtitleMenu.Hide();
        if (ViewModel.SubtitleFileId is null)
        {
            return;
        }
        if (_addSubtitles is null)
        {
            _addSubtitles = App.Services.GetRequiredService<AddSubtitlesViewModel>();
            _addSubtitles.CloseRequested += OnAddSubtitlesCloseRequested;
            _addSubtitles.Added += OnSubtitleAdded;
            AddSubtitlesPanel.ViewModel = _addSubtitles;
        }
        ViewModel.OpenAddSubtitles(_addSubtitles);
        AddSubtitlesPanel.Visibility = Visibility.Visible;
        ShowControls();
        AddSubtitlesPanel.FocusFirst();
    }

    private void OnAppearanceClick(object sender, RoutedEventArgs e)
    {
        SubtitleMenu.Hide();
        ViewModel.OpenAppearanceCommand.Execute(null);
        AppearancePanel.FocusFirst();
    }

    private void OnAddSubtitlesCloseRequested(object? sender, EventArgs e) => CloseAddSubtitles();

    // The new subtitle shows once a plan lists it; the stream reloads where the viewer is. One stored for a file that no
    // longer plays (another version started meanwhile) is in that file's menu when it plays.
    private void OnSubtitleAdded(object? sender, StoredSubtitle subtitle)
    {
        if (subtitle.MediaFileId.Length == 0 || subtitle.MediaFileId == ViewModel.SubtitleFileId)
        {
            // Its automatic sync is followed, and the indicator reports it.
            ViewModel.RememberAddedSubtitle(subtitle);
            ViewModel.ShowAddedSubtitle(subtitle.Id);
        }
    }

    private void CloseAddSubtitles()
    {
        if (AddSubtitlesPanel.Visibility == Visibility.Collapsed)
        {
            return;
        }
        AddSubtitlesPanel.Visibility = Visibility.Collapsed;
        KeepFocusInPage(SubtitleButton);
    }

    // The marker panel opens where the web puts it each time, and a button it had the keyboard on is gone with it.
    private void OnMarkerEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MarkerEditorViewModel.IsEditing) && !ViewModel.MarkerEditor.IsEditing)
        {
            MarkerPanel.ResetPosition();
            KeepFocusInPage();
        }
    }

    private void OnSubtitlePanelsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            // Another title: the dialog was for the file before.
            case nameof(PlayerViewModel.HasSubtitleMenu) when !ViewModel.HasSubtitleMenu:
                CloseAddSubtitles();
                break;
            case nameof(PlayerViewModel.IsAppearanceOpen) when !ViewModel.IsAppearanceOpen:
                KeepFocusInPage(SubtitleButton);
                break;
        }
    }
}
