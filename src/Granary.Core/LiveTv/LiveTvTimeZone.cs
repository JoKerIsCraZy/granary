using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Settings;
using Granary.Core.Auth;
using Granary.Core.Settings;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Settings;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv;

/// <summary>
/// The zone Live TV shows its times in, the profile's <c>tv.timezone</c> (the web's <c>useTVTimeZone</c>). Its default, UTC,
/// is nobody's choice: until the profile picks a zone, this PC's reads better, and the setting's source tells the two apart.
/// </summary>
public sealed partial class LiveTvTimeZone : ObservableObject
{
    public const string Key = "tv.timezone";

    private const string DefaultSource = "default";

    private readonly IProfileSettings _settings;
    private readonly ILogger<LiveTvTimeZone> _logger;
    private (string? Server, string? Account, string? Profile)? _readFor;
    private int _reads;

    public LiveTvTimeZone(IProfileSettings settings, ILogger<LiveTvTimeZone> logger)
    {
        _settings = settings;
        _logger = logger;
        Zone = TvZone.OfDevice();
    }

    /// <summary>The zone times are shown in.</summary>
    [ObservableProperty]
    public partial TvZone Zone { get; private set; }

    /// <summary>The IANA id the profile picked; null while it follows this PC.</summary>
    [ObservableProperty]
    public partial string? Chosen { get; private set; }

    /// <summary>Reads the profile's zone. One that cannot be read leaves what is shown, or this PC's for another profile.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var owner = _settings.Owner;
        if (_readFor != owner)
        {
            _readFor = owner;
            Show(null);
        }
        if (owner.Profile is null)
        {
            return;
        }
        int read = ++_reads;
        try
        {
            var values = await _settings.ReadAsync([Key], cancellationToken);
            if (read == _reads && _settings.Owner == owner)
            {
                var value = values.GetValueOrDefault(Key);
                Show(value is { Source: not DefaultSource } ? SettingValues.Text(value) : null);
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not read the time zone of Live TV");
        }
    }

    /// <summary>
    /// Saves the profile's zone, or with null lets it follow each device again. Throws what the save failed with; the times
    /// then stay as they are.
    /// </summary>
    public async Task ChooseAsync(string? zone, CancellationToken cancellationToken = default)
    {
        var owner = _settings.Owner;
        if (zone is null)
        {
            await _settings.ResetAsync(Key, cancellationToken);
        }
        else
        {
            await _settings.SaveAsync(Key, SettingValues.Json(zone), clearDevice: false, cancellationToken);
        }
        if (_settings.Owner == owner)
        {
            // A read that began before the save must not put the old zone back.
            _reads++;
            _readFor = owner;
            Show(zone);
        }
    }

    private void Show(string? chosen)
    {
        var zone = TvZone.Find(chosen);
        Chosen = zone?.Id;
        Zone = zone ?? TvZone.OfDevice();
    }
}
