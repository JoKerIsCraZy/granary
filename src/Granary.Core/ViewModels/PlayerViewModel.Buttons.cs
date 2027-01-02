using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Playback;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// The right of the bar as Settings → Playback → Player buttons has it for the acting profile on this PC: which buttons may
// show, and in which order. Granary's own; Silo's clients have no such editor. A button that needs something, such as
// chapters, still shows only with it. The player reads the bar as it is made and follows it until it is disposed, so the
// minimized player does too. A hidden button is off: its keys do nothing (PlayerBar.AllowsKey, the page's), its commands
// do nothing, and what it had on goes.
public sealed partial class PlayerViewModel
{
    private readonly IPlayerButtonsLayout? _buttons;

    // The latest bar the player was told of, set on the thread that told it: ahead of Bar while a change from another
    // thread waits for the UI thread, so a sleep tick queued before that change already finds the timer hidden.
    private volatile PlayerBar _barToCome = PlayerBar.Default;

    // The profile's bar, whatever plays; Bar is what is left of it while a TV channel does.
    private PlayerBar _profileBar = PlayerBar.Default;

    /// <summary>
    /// The bar's buttons in the profile's order, and which it hides; without a layout, as in tests that leave it out, all of
    /// them. A TV channel's has fewer (<see cref="PlayerBar.ForChannel"/>).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSleepTimer))]
    public partial PlayerBar Bar { get; private set; } = PlayerBar.Default;

    private void FollowButtons()
    {
        if (_buttons is { } buttons)
        {
            Bar = _profileBar = _barToCome = buttons.Current;
            buttons.Changed += OnButtonsChanged;
        }
    }

    private void StopFollowingButtons()
    {
        if (_buttons is { } buttons)
        {
            buttons.Changed -= OnButtonsChanged;
        }
    }

    // Raised on the thread that changed the bar. On the UI thread it applies at once, so work queued there before it, such
    // as the title's end, finds a hidden Sleep timer off; from another thread it waits for its turn there. Each change
    // applies its own bar, so hidden and shown again before the UI thread gets to them still ends the timer.
    private void OnButtonsChanged(object? sender, PlayerBar bar)
    {
        _barToCome = bar;
        if (_dispatcher.HasThreadAccess)
        {
            ApplyButtons(bar);
        }
        else
        {
            _dispatcher.Post(() => ApplyButtons(bar));
        }
    }

    private void ApplyButtons(PlayerBar bar)
    {
        // Posted before the player was left for good: nothing is left to change.
        if (!_disposed)
        {
            _profileBar = bar;
            ShowButtons();
        }
    }

    private void ShowButtons()
    {
        var bar = Channel is { } channel ? _profileBar.ForChannel(channel.IsLive, HasQualityOptions || ShowsAudioDelay) : _profileBar;
        if (bar.Equals(Bar))
        {
            return;
        }
        bool hidesSleepTimer = Bar.SleepTimer && !bar.SleepTimer;
        bool changesCompanion = Bar.Companion != bar.Companion;
        Bar = bar;
        if (changesCompanion)
        {
            FollowInCompanion();
        }
        if (hidesSleepTimer)
        {
            EndSleepTimerWithItsButton();
        }
        // Hidden means off: what a button had on goes with it. Subtitles that show, the speed and the sound stay, as the
        // title's own choices. The engine may have gone meanwhile, as this can come posted: the bar holds anyway.
        try
        {
            if (!bar.PlaybackInfo && IsPlaybackInfoShown)
            {
                TogglePlaybackInfo();
            }
            if (!bar.Fill && IsFillingScreen)
            {
                ResetFill();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Turning off what a button hidden in Settings had on failed");
        }
    }
}
