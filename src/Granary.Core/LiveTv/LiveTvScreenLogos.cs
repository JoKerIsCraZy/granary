using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Auth;
using Granary.Core.Settings;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Settings;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv;

/// <summary>
/// Whether the player draws channels' logos over the picture, the profile's <c>tv.on_screen_logos</c> (the web's
/// <c>useOnScreenLogos</c>). It does not until the server has said so: a logo turned off to spare the screen shows neither for
/// a moment nor because the setting could not be read.
/// </summary>
public sealed partial class LiveTvScreenLogos(IProfileSettings settings, ILogger<LiveTvScreenLogos> logger) : ObservableObject
{
    public const string Key = "tv.on_screen_logos";

    private (string? Server, string? Account, string? Profile)? _readFor;
    private int _reads;

    [ObservableProperty]
    public partial bool AreShown { get; private set; }

    /// <summary>Reads the profile's choice. One that cannot be read leaves what this profile's last read said.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var owner = settings.Owner;
        if (_readFor != owner)
        {
            _readFor = owner;
            AreShown = false;
        }
        if (owner.Profile is null)
        {
            return;
        }
        int read = ++_reads;
        try
        {
            var values = await settings.ReadAsync([Key], cancellationToken);
            if (read == _reads && settings.Owner == owner)
            {
                AreShown = SettingValues.Bool(values.GetValueOrDefault(Key)) == true;
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is InvalidOperationException)
        {
            logger.LogWarning(ex, "Could not read whether channel logos show over the picture");
        }
    }

    /// <summary>
    /// Saves the profile's choice, which a channel that plays follows at once; with <paramref name="clearDevice"/> the value this
    /// device kept for itself goes with it. Throws what the save failed with; nothing changes then.
    /// </summary>
    public async Task ChooseAsync(bool areShown, bool clearDevice, CancellationToken cancellationToken = default)
    {
        var owner = settings.Owner;
        await settings.SaveAsync(Key, SettingValues.Json(areShown), clearDevice, cancellationToken);
        if (settings.Owner == owner)
        {
            // A read that began before the save must not put the old choice back.
            _reads++;
            _readFor = owner;
            AreShown = areShown;
        }
    }
}
