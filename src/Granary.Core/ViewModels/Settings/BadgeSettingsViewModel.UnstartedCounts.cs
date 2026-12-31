using System.ComponentModel;
using Granary.Core.Overlays;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

// "Episode counts on unstarted shows", under Show badges on posters, as the web's UnstartedEpisodeCountsRow: a setting of its
// own (UnstartedCountSetting), which works with the badges off too.
public sealed partial class BadgeSettingsViewModel
{
    private readonly UnstartedCountSetting? _unstarted;

    /// <summary>The server knows the setting; an older one has no row for it.</summary>
    public bool ShowsUnstartedCounts => _unstarted is { IsKnown: true } or { ReadFailed: true };

    /// <summary>The switch shows only once the profile's choice was read: the default is not to pass for it.</summary>
    public bool HasUnstartedCountsSwitch => _unstarted?.IsKnown == true;

    /// <summary>The switch saves at once.</summary>
    public bool CountsUnstarted
    {
        get => _unstarted?.IsOn == true;
        set => _ = _unstarted?.SetAsync(value);
    }

    /// <summary>What the setting does, or that it could not be read or saved.</summary>
    public string UnstartedCountsDescription => AppText.Get(
        _unstarted?.SaveFailed == true ? "web.settings.cardOverlay.saveFailed"
        : _unstarted?.ReadFailed == true ? "web.settings.cardOverlay.unstartedCountsLoadFailed"
        : "settingsManifest.ui.card_unstarted_episode_counts.description");

    private void OnUnstartedChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(UnstartedCountSetting.IsOn):
                OnPropertyChanged(nameof(CountsUnstarted));
                break;
            case nameof(UnstartedCountSetting.IsKnown):
                OnPropertyChanged(nameof(ShowsUnstartedCounts));
                OnPropertyChanged(nameof(HasUnstartedCountsSwitch));
                break;
            case nameof(UnstartedCountSetting.ReadFailed):
                OnPropertyChanged(nameof(ShowsUnstartedCounts));
                OnPropertyChanged(nameof(UnstartedCountsDescription));
                break;
            case nameof(UnstartedCountSetting.SaveFailed):
                OnPropertyChanged(nameof(UnstartedCountsDescription));
                break;
        }
    }
}
