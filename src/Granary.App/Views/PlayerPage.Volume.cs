using System.ComponentModel;
using Granary.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Granary.App.Views;

// The volume in the bar, and in More in the compact layout, as the web's VolumeControl: muted, the slider shows none and
// the level is kept; the wheel over it changes the volume; and where the bar has no room for the slider beside Mute, it
// rises above it under the pointer or focus.
public sealed partial class PlayerPage
{
    // A notch of a mouse wheel; a touchpad sends it in small parts.
    private const int WheelNotch = 120;

    private const double MuteWidth = 44;
    private const double SliderHeight = 44;

    private bool _isShowingVolume;
    private bool _isPointerOverVolume;
    private int _volumeWheel;

    private void InitializeVolume()
    {
        // The view model is the page's own and goes with it.
        ViewModel.PropertyChanged += OnVolumePropertyChanged;
        MoreVolumeSlider.PreviewKeyDown += OnMoreVolumeKey;
        ShowVolume();
    }

    private void OnVolumePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayerViewModel.Volume) or nameof(PlayerViewModel.IsMuted))
        {
            ShowVolume();
        }
    }

    private void ShowVolume()
    {
        _isShowingVolume = true;
        VolumeSlider.Value = MoreVolumeSlider.Value = ViewModel.IsMuted ? 0 : ViewModel.Volume;
        _isShowingVolume = false;
    }

    private void OnVolumeSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        // The first values come while the page is made.
        if (_isShowingVolume || ViewModel is null)
        {
            return;
        }
        if (ViewModel.IsMuted && Math.Abs(ViewModel.Volume - e.NewValue) < 0.5)
        {
            // Back at the kept level, which is no change of it: the sound comes on again all the same.
            ViewModel.ToggleMuteCommand.Execute(null);
            return;
        }
        ViewModel.Volume = e.NewValue;
    }

    private void OnVolumeWheel(object sender, PointerRoutedEventArgs e)
    {
        e.Handled = true;
        _volumeWheel += e.GetCurrentPoint(null).Properties.MouseWheelDelta;
        int notches = _volumeWheel / WheelNotch;
        if (notches != 0)
        {
            _volumeWheel -= notches * WheelNotch;
            ViewModel.ChangeVolume(notches * VolumeStep);
        }
        ShowControls();
    }

    // Up and Down leave the slider in More for the rows around it: a remote could not get past it otherwise.
    private void OnMoreVolumeKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Up or VirtualKey.Down)
        {
            e.Handled = true;
            FocusManager.TryMoveFocus(e.Key == VirtualKey.Up ? FocusNavigationDirection.Up : FocusNavigationDirection.Down,
                new FindNextElementOptions { SearchRoot = MoreRows });
        }
    }

    private void OnVolumePointerEntered(object sender, PointerRoutedEventArgs e) => ShowVolumeSlider(isPointerOver: true);

    private void OnVolumePointerExited(object sender, PointerRoutedEventArgs e) => ShowVolumeSlider(isPointerOver: false);

    private void OnVolumeFocusChanged(object sender, RoutedEventArgs e) => ShowVolumeSlider(_isPointerOverVolume);

    // Beside Mute, or centred above it on its pill, where it takes no room in the bar.
    private void PlaceVolumeSlider()
    {
        VolumeSlider.Width = Hud.VolumeSliderWidth;
        Grid.SetColumn(VolumeHolder, Hud.ShowsVolumeSlider ? 1 : 0);
        double side = (MuteWidth - Hud.VolumeSliderWidth) / 2;
        VolumeHolder.Margin = Hud.ShowsVolumeSlider ? new(8, 0, 0, 0) : new(side, -SliderHeight, side, SliderHeight);
        VolumePill.Visibility = Not(Hud.ShowsVolumeSlider);
        ShowVolumeSlider(_isPointerOverVolume);
    }

    private void ShowVolumeSlider(bool isPointerOver)
    {
        _isPointerOverVolume = isPointerOver;
        bool shown = Hud.ShowsVolumeSlider || isPointerOver
            || (XamlRoot is { } root && FocusManager.GetFocusedElement(root) is DependencyObject focused && IsWithin(focused, VolumeSlot));
        VolumeHolder.Opacity = shown ? 1 : 0;
        VolumeHolder.IsHitTestVisible = shown;
    }

    public Visibility ShowsSound(bool isMuted, double volume) => Not(IsSilent(isMuted, volume));

    public Visibility ShowsSilence(bool isMuted, double volume) => Not(!IsSilent(isMuted, volume));

    private static bool IsSilent(bool isMuted, double volume) => isMuted || volume <= 0;
}
