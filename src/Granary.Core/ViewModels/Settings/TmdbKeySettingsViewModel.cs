using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Texts;
using Granary.Core.Tmdb;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Settings;

/// <summary>
/// Settings → Title Pages → Titles from TMDB: the user's own TMDB read access token for this installation, which lets a
/// person's page show their titles the library does not have (<see cref="TmdbPersonTitles"/>). The page only learns
/// whether a token is saved, never the token: what is typed is checked with TMDB, saved to the secret store and cleared
/// from the box. A token TMDB refuses is not saved; one TMDB could not be asked about is, and the page says so. The view
/// cancels Save and Remove as it goes (<c>SaveCommand.Cancel()</c>), so a check still on its way stores nothing later.
/// </summary>
public sealed partial class TmdbKeySettingsViewModel : ObservableObject
{
    private readonly TmdbKey _key;
    private readonly TmdbApi _api;
    private readonly ILogger<TmdbKeySettingsViewModel> _logger;

    public TmdbKeySettingsViewModel(TmdbKey key, TmdbApi api, ILogger<TmdbKeySettingsViewModel> logger)
    {
        _key = key;
        _api = api;
        _logger = logger;
    }

    /// <summary>What is typed or pasted into the box; emptied once it is saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Entry { get; set; } = "";

    /// <summary>A token is saved on this PC.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    public partial bool HasKey { get; private set; }

    /// <summary>The token is being checked with TMDB, saved or removed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RemoveCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>What Save or Remove came to, or empty.</summary>
    [ObservableProperty]
    public partial string Notice { get; private set; } = "";

    /// <summary><see cref="Notice"/> says something went wrong.</summary>
    [ObservableProperty]
    public partial bool IsNoticeError { get; private set; }

    /// <summary>"A token is saved on this PC." or "No token saved."</summary>
    public string Status => AppText.Get(HasKey ? "granary.settings.tmdb.saved" : "granary.settings.tmdb.none");

    /// <summary>Reads whether a token is saved.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default) =>
        HasKey = await _key.GetAsync(cancellationToken) is not null;

    /// <summary>Checks what is typed with TMDB and saves it; a token TMDB refuses is not saved.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        string token = Entry.Trim();
        if (TmdbKey.IsApiKey(token))
        {
            Say("granary.settings.tmdb.isApiKey", isError: true);
            return;
        }
        if (!TmdbKey.IsWellFormed(token))
        {
            Say("granary.settings.tmdb.notAToken", isError: true);
            return;
        }
        IsBusy = true;
        Notice = "";
        try
        {
            bool isChecked = await IsAcceptedAsync(token, cancellationToken);
            // The page went while TMDB was asked: nothing is stored behind the user's back.
            cancellationToken.ThrowIfCancellationRequested();
            await _key.SetAsync(token, cancellationToken);
            // What was typed meanwhile stays; only the token just saved leaves the box.
            if (Entry.Trim() == token)
            {
                Entry = "";
            }
            HasKey = true;
            Say(isChecked ? "granary.settings.tmdb.savedAndAccepted" : "granary.settings.tmdb.savedUnchecked", isError: false);
        }
        catch (TmdbException ex) when (ex.Status is 401 or 403)
        {
            Say("granary.settings.tmdb.refused", isError: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            _logger.LogWarning("The TMDB token could not be saved ({Error})", ex.GetType().Name);
            Say("granary.settings.tmdb.saveFailed", isError: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page went.
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Forgets the saved token.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private async Task RemoveAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        Notice = "";
        try
        {
            await _key.RemoveAsync(cancellationToken);
            HasKey = false;
            Say("granary.settings.tmdb.removed", isError: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            _logger.LogWarning("The TMDB token could not be removed ({Error})", ex.GetType().Name);
            Say("granary.settings.tmdb.removeFailed", isError: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page went.
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanSave() => !IsBusy && !string.IsNullOrWhiteSpace(Entry);

    private bool CanRemove() => !IsBusy && HasKey;

    // True when TMDB took the token, false when TMDB could not be asked; a refusal is thrown on.
    private async Task<bool> IsAcceptedAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            await _api.ValidateAsync(token, cancellationToken);
            return true;
        }
        catch (TmdbException ex) when (ex.Status is not (401 or 403))
        {
            _logger.LogInformation("TMDB answered {Status} when asked about a token", ex.Status);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogInformation("TMDB could not be asked about a token (network {Error})", ex.HttpRequestError);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("TMDB did not answer in time when asked about a token");
        }
        return false;
    }

    private void Say(string key, bool isError)
    {
        IsNoticeError = isError;
        Notice = AppText.Get(key);
    }
}
