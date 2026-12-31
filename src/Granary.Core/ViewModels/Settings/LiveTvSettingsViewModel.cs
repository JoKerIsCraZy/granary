using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Settings;
using Granary.Core.Auth;
using Granary.Core.LiveTv;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Settings;

/// <summary>
/// Settings → Playback → Live (the web's pages/settings/LiveBufferSetting.tsx and OnScreenLogosSetting.tsx): how channels play
/// for a profile that has Live TV. The server adds the buffer when a live channel is opened; the logos are the player's to draw,
/// so one that plays follows at once. Both are the profile's, and a value this device keeps for itself is cleared with a choice.
/// </summary>
public sealed partial class LiveTvSettingsViewModel : ObservableObject
{
    public const string BufferKey = "tv.live_buffer_seconds";

    private const string ServerDefault = "server";
    private const string DefaultSource = "default";

    // The amounts of the settings contract; 0 is Automatic.
    private static readonly int[] OfferedSeconds = [0, 5, 10];

    private readonly IProfileSettings _settings;
    private readonly LiveTvFeature _feature;
    private readonly LiveTvScreenLogos _logos;
    private readonly ILogger<LiveTvSettingsViewModel> _logger;
    private readonly SettingSaves _saves;
    private readonly HashSet<string> _onDevice = [];

    // How often each setting was chosen here: only its last choice puts the control back.
    private readonly Dictionary<string, int> _choices = [];

    // What the server holds, as far as this page knows: a refused save goes back to it.
    private SettingChoice? _savedBuffer;
    private bool _savedLogos = true;
    private bool _applying;

    public LiveTvSettingsViewModel(IProfileSettings settings, LiveTvFeature feature, LiveTvScreenLogos logos, ILogger<LiveTvSettingsViewModel> logger)
    {
        _settings = settings;
        _feature = feature;
        _logos = logos;
        _logger = logger;
        _saves = new SettingSaves(logger);
    }

    /// <summary>The profile has Live TV, on a server that knows one of the two settings.</summary>
    public bool IsShown => ShowsBuffer || ShowsLogos;

    /// <summary>The profile has live channels, and the server says what its own buffer is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial bool ShowsBuffer { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial bool ShowsLogos { get; private set; }

    /// <summary>"Server default (Automatic)", "Automatic", "5 seconds extra" and so on.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SettingChoice> BufferChoices { get; private set; } = [];

    [ObservableProperty]
    public partial SettingChoice? SelectedBuffer { get; set; }

    [ObservableProperty]
    public partial bool ShowsScreenLogos { get; set; } = true;

    /// <summary>What went wrong last, as the web's toast says it; empty when nothing did.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var owner = _settings.Owner;
        try
        {
            await _feature.RefreshAsync(cancellationToken: cancellationToken);
            if (!_feature.IsAvailable)
            {
                return;
            }
            var values = await _settings.ReadAsync([BufferKey, LiveTvScreenLogos.Key], cancellationToken);
            if (_settings.Owner == owner)
            {
                Apply(values);
            }
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken) || ex is ProfileChangedException or InvalidOperationException)
        {
            _logger.LogInformation("The Live TV settings could not be read: {Failure}", ApiFailureText.Describe(ex));
        }
    }

    private void Apply(IReadOnlyDictionary<string, EffectiveSetting> values)
    {
        _applying = true;
        try
        {
            _onDevice.Clear();
            _onDevice.UnionWith(values.Values.Where(value => value.Source == SettingScopes.ProfileDevice).Select(value => value.Key));
            if (values.GetValueOrDefault(BufferKey) is { } buffer && _feature.Capabilities is { HasLiveChannels: true, LiveBufferDefaultSeconds: { } server })
            {
                ShowBuffer(server, buffer.Source == DefaultSource ? null : (int?)SettingValues.Number(buffer));
            }
            if (values.GetValueOrDefault(LiveTvScreenLogos.Key) is { } logos)
            {
                ShowsScreenLogos = _savedLogos = SettingValues.Bool(logos) ?? true;
                ShowsLogos = true;
            }
        }
        finally
        {
            _applying = false;
        }
    }

    private void ShowBuffer(int server, int? own)
    {
        // Another client can store an amount that is none of these: it joins them, so it reads as itself.
        BufferChoices =
        [
            new(ServerDefault, AppText.Get("settings.liveBuffer.serverDefault", ("value", BufferText(server)))),
            .. OfferedSeconds.Append(own ?? 0).Distinct().Order().Select(seconds => new SettingChoice(SettingValues.Invariant(seconds), BufferText(seconds))),
        ];
        string selected = own is { } stored ? SettingValues.Invariant(stored) : ServerDefault;
        SelectedBuffer = _savedBuffer = BufferChoices.First(choice => choice.Value == selected);
        ShowsBuffer = true;
    }

    private static string BufferText(int seconds) =>
        seconds > 0 ? AppText.Get("settings.liveBuffer.extra", ("seconds", seconds)) : AppText.Get("settings.liveBuffer.automatic");

    partial void OnSelectedBufferChanged(SettingChoice? value)
    {
        // A select given new choices has none for a moment.
        if (value is null || _applying)
        {
            return;
        }
        _ = SaveAsync(
            () => value.Value == ServerDefault
                ? _settings.ResetAsync(BufferKey, CancellationToken.None)
                : _settings.SaveAsync(BufferKey, SettingValues.Json(int.Parse(value.Value, CultureInfo.InvariantCulture)), _onDevice.Contains(BufferKey), CancellationToken.None),
            BufferKey,
            () => _savedBuffer = value,
            () => SelectedBuffer = _savedBuffer);
    }

    partial void OnShowsScreenLogosChanged(bool value)
    {
        if (_applying)
        {
            return;
        }
        _ = SaveAsync(
            () => _logos.ChooseAsync(value, _onDevice.Contains(LiveTvScreenLogos.Key), CancellationToken.None),
            LiveTvScreenLogos.Key,
            () => _savedLogos = value,
            () => ShowsScreenLogos = _savedLogos);
    }

    // Saved after the saves before it; a refusal puts the control back, unless the viewer has chosen again since, even the same.
    private Task SaveAsync(Func<Task> write, string key, Action saved, Action putBack)
    {
        ErrorMessage = "";
        var owner = _settings.Owner;
        int choice = _choices[key] = _choices.GetValueOrDefault(key) + 1;
        return _saves.RunAsync(
            // Another profile acting by the time its turn comes: the choice was not that one's.
            () => _settings.Owner == owner ? write() : Task.CompletedTask,
            isSaved =>
            {
                if (_settings.Owner != owner)
                {
                    return;
                }
                if (isSaved)
                {
                    _onDevice.Remove(key);
                    saved();
                    return;
                }
                ErrorMessage = AppText.Get("web.settings.playback.saveFailed");
                if (_choices[key] != choice)
                {
                    return;
                }
                _applying = true;
                putBack();
                _applying = false;
            });
    }
}
