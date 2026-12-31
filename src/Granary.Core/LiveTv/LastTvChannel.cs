using Granary.Core.Api;
using Granary.Core.Auth;
using Granary.Core.Settings;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Settings;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv;

/// <summary>
/// The channel the profile watched last on this PC, its <c>tv.last_channel</c>: where Live TV goes on. The server keeps the id
/// unchecked, so it may name a channel the profile no longer has.
/// </summary>
public sealed class LastTvChannel(IProfileSettings settings, ILogger<LastTvChannel> logger)
{
    public const string Key = "tv.last_channel";

    private (string? Server, string? Account, string? Profile)? _savedFor;
    private string? _saved;
    // The server has not got what is remembered here.
    private bool _hasFailed;
    private Task _saving = Task.CompletedTask;

    /// <summary>Another channel is watched now. Raised where <see cref="SaveAsync"/> is called.</summary>
    public event EventHandler? Changed;

    /// <summary>The channel's id; null when none was watched yet, or it cannot be read.</summary>
    public async Task<string?> ReadAsync(CancellationToken cancellationToken = default)
    {
        var owner = settings.Owner;
        if (owner.Profile is null)
        {
            return null;
        }
        // What this app just saved is newer than an answer on its way.
        if (_savedFor == owner && _saved is not null)
        {
            return _saved;
        }
        try
        {
            var values = await settings.ReadAsync([Key], cancellationToken);
            return values.GetValueOrDefault(Key) is { } value && SettingValues.Text(value) is { Length: > 0 } id ? id : null;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Could not read the last channel");
            return null;
        }
    }

    /// <summary>Keeps <paramref name="channelId"/>. A save that fails is only logged: the next one tries again, also of the same channel.</summary>
    public async Task SaveAsync(string channelId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
        var owner = settings.Owner;
        if (owner.Profile is null || (_savedFor == owner && _saved == channelId && !_hasFailed))
        {
            return;
        }
        (_savedFor, _saved, _hasFailed) = (owner, channelId, false);
        Changed?.Invoke(this, EventArgs.Empty);
        await (_saving = SaveAfterAsync(_saving, owner, channelId, cancellationToken));
    }

    // One after the other, so that a slow save of the channel before does not land on this one.
    private async Task SaveAfterAsync(Task before, (string? Server, string? Account, string? Profile) owner, string channelId, CancellationToken cancellationToken)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (settings.Owner != owner || _saved != channelId)
        {
            // Another profile's by now, or a later channel is waiting to be saved.
            return;
        }
        try
        {
            await settings.SaveOnDeviceAsync(Key, SettingValues.Json(channelId), cancellationToken);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException or InvalidOperationException)
        {
            _hasFailed |= _savedFor == owner && _saved == channelId;
            logger.LogWarning(ex, "Could not save the last channel");
        }
    }
}
