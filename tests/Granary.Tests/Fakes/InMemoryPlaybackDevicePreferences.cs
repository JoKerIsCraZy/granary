using Granary.Core.Playback;

namespace Granary.Tests.Fakes;

/// <summary>A non-persistent <see cref="IPlaybackDevicePreferences"/> that keeps each value it was asked to save.</summary>
internal sealed class InMemoryPlaybackDevicePreferences : IPlaybackDevicePreferences
{
    public bool DecodesInSoftware { get; set; }

    public List<bool> Saved { get; } = [];

    public PlayerUpDown UpDown { get; set; }

    public List<PlayerUpDown> SavedUpDown { get; } = [];

    public Task SetUpDownAsync(PlayerUpDown upDown)
    {
        UpDown = upDown;
        SavedUpDown.Add(upDown);
        return Task.CompletedTask;
    }

    public ReadAheadBuffer ReadAhead { get; set; }

    public List<ReadAheadBuffer> SavedReadAhead { get; } = [];

    public Task SetReadAheadAsync(ReadAheadBuffer readAhead)
    {
        ReadAhead = readAhead;
        SavedReadAhead.Add(readAhead);
        return Task.CompletedTask;
    }

    public SoundOutput Sound { get; set; } = SoundOutput.Default;

    public List<SoundOutput> SavedSound { get; } = [];

    public event EventHandler? SoundChanged;

    public Task SetSoundAsync(SoundOutput sound)
    {
        bool changed = sound != Sound;
        Sound = sound;
        SavedSound.Add(sound);
        if (changed)
        {
            SoundChanged?.Invoke(this, EventArgs.Empty);
        }
        return Task.CompletedTask;
    }

    public bool TimeLeft { get; set; }

    public List<bool> SavedTimeLeft { get; } = [];

    public Task SetTimeLeftAsync(bool shown)
    {
        TimeLeft = shown;
        SavedTimeLeft.Add(shown);
        return Task.CompletedTask;
    }

    public int PassoutThreshold { get; set; } = AutoPlayStreak.DefaultThreshold;

    public List<int> SavedPassoutThreshold { get; } = [];

    public Task SetPassoutThresholdAsync(int episodes)
    {
        PassoutThreshold = episodes;
        SavedPassoutThreshold.Add(episodes);
        return Task.CompletedTask;
    }

    public bool CountsDownAtCredits { get; set; }

    public List<bool> SavedCountsDownAtCredits { get; } = [];

    public Task SetCountsDownAtCreditsAsync(bool enabled)
    {
        CountsDownAtCredits = enabled;
        SavedCountsDownAtCredits.Add(enabled);
        return Task.CompletedTask;
    }

    public int NextUpCountdownSeconds { get; set; } = NextUpFlow.DefaultCountdownSeconds;

    public List<int> SavedNextUpCountdownSeconds { get; } = [];

    public Task SetNextUpCountdownSecondsAsync(int seconds)
    {
        NextUpCountdownSeconds = seconds;
        SavedNextUpCountdownSeconds.Add(seconds);
        return Task.CompletedTask;
    }

    public int ResumeRewindSeconds { get; set; } = ResumeRewind.DefaultSeconds;

    public List<int> SavedResumeRewindSeconds { get; } = [];

    public Task SetResumeRewindSecondsAsync(int seconds)
    {
        ResumeRewindSeconds = seconds;
        SavedResumeRewindSeconds.Add(seconds);
        return Task.CompletedTask;
    }

    public bool DiscordStatus { get; set; }

    public List<bool> SavedDiscordStatus { get; } = [];

    public event EventHandler? DiscordStatusChanged;

    public Task SetDiscordStatusAsync(bool enabled)
    {
        bool changed = enabled != DiscordStatus;
        DiscordStatus = enabled;
        SavedDiscordStatus.Add(enabled);
        if (changed)
        {
            DiscordStatusChanged?.Invoke(this, EventArgs.Empty);
        }
        return Task.CompletedTask;
    }

    public bool PhoneRemote { get; set; }

    public List<bool> SavedPhoneRemote { get; } = [];

    public event EventHandler? PhoneRemoteChanged;

    public Task SetPhoneRemoteAsync(bool enabled)
    {
        bool changed = enabled != PhoneRemote;
        PhoneRemote = enabled;
        SavedPhoneRemote.Add(enabled);
        if (changed)
        {
            PhoneRemoteChanged?.Invoke(this, EventArgs.Empty);
        }
        return Task.CompletedTask;
    }

    public PlayerVolume? Volume { get; set; }

    public List<PlayerVolume> SavedVolume { get; } = [];

    public Task SetVolumeAsync(PlayerVolume volume)
    {
        Volume = volume;
        SavedVolume.Add(volume);
        return Task.CompletedTask;
    }

    public bool PlayerFullScreen { get; set; }

    public List<bool> SavedPlayerFullScreen { get; } = [];

    /// <summary>What a save of the player's full screen hands back: done at once, unless a test holds it.</summary>
    public Task PlayerFullScreenSave { get; set; } = Task.CompletedTask;

    public Task SetPlayerFullScreenAsync(bool fullScreen)
    {
        PlayerFullScreen = fullScreen;
        SavedPlayerFullScreen.Add(fullScreen);
        return PlayerFullScreenSave;
    }

    public bool SleepTimerSwitchOff { get; set; }

    /// <summary>How often the Sleep timer switch was dropped from the file.</summary>
    public int SleepTimerSwitchForgotten { get; private set; }

    public Task ForgetSleepTimerSwitchAsync()
    {
        SleepTimerSwitchOff = false;
        SleepTimerSwitchForgotten++;
        return Task.CompletedTask;
    }

    public Task LatestSave => Task.CompletedTask;

    public Task SetDecodesInSoftwareAsync(bool decodesInSoftware)
    {
        DecodesInSoftware = decodesInSoftware;
        Saved.Add(decodesInSoftware);
        return Task.CompletedTask;
    }
}
