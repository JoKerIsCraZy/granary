using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Requests;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Detail;

/// <summary>
/// "Request Seasons" in a library series' ⋯ menu and its dialog, as the web's <c>SeriesContent.tsx</c> and
/// <c>RequestSeasonsDialog.tsx</c>: offered while the server takes requests from the profile and can fetch single seasons of a
/// series it has. The dialog reads the series' seasons as it opens; sent, it closes and the page says so.
/// </summary>
/// <remarks>Used on the page's thread.</remarks>
public sealed partial class RequestMissingSeasonsViewModel(RequestsFeature feature, RequestsApi requests, SeasonRequests chips,
    ISessionManager session, TimeProvider time, ILogger<RequestMissingSeasonsViewModel> logger) : ObservableObject
{
    private ItemDetailViewModel? _page;
    private CancellationTokenSource? _reading;

    // What the open dialog is about, and which opening it is: a request still on its way from the dialog before is not this one's.
    private (Uri Server, string? ProfileId, string SeriesId, int Opening)? _openedFor;
    private int _openings;
    private RequestMediaDetail? _detail;

    /// <summary>The menu has the entry.</summary>
    [ObservableProperty]
    public partial bool IsOffered { get; private set; }

    /// <summary>The dialog is to close: sent, cancelled, or the page was left.</summary>
    [ObservableProperty]
    public partial bool IsDone { get; private set; } = true;

    /// <summary>The seasons to pick from, once they are read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicker), nameof(SubmitLabel))]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    public partial RequestSeasonsViewModel? Picker { get; private set; }

    public bool HasPicker => Picker is not null;

    /// <summary>"Choose the seasons of Lupin to request.", until the seasons are read and say it themselves.</summary>
    [ObservableProperty]
    public partial string Intro { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>The seasons could not be read.</summary>
    [ObservableProperty]
    public partial bool HasLoadError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    public partial bool IsSending { get; private set; }

    /// <summary>Why the last send failed; empty while it did not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; private set; } = "";

    public bool HasError => Error.Length > 0;

    /// <summary>"Request Seasons 2, 4", "Request series", or "Request" before the seasons are read.</summary>
    public string SubmitLabel => Picker?.SubmitLabel ?? AppText.Get("web.requests.request");

    /// <summary>The read of the dialog opened last, for tests.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>The read of the server's request features the last attach started, for tests.</summary>
    internal Task Refreshing { get; private set; } = Task.CompletedTask;

    /// <summary>Follows <paramref name="page"/>: the entry shows once it is a series the server can fetch seasons of.</summary>
    public void Attach(ItemDetailViewModel page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (ReferenceEquals(_page, page))
        {
            return;
        }
        Detach();
        _page = page;
        page.PropertyChanged += OnPageChanged;
        feature.PropertyChanged += OnFeatureChanged;
        ShowOffered();
        Refreshing = RefreshAsync();
    }

    /// <summary>Lets go of the page; an open dialog closes.</summary>
    public void Detach()
    {
        if (_page is { } page)
        {
            page.PropertyChanged -= OnPageChanged;
            feature.PropertyChanged -= OnFeatureChanged;
            _page = null;
        }
        IsOffered = false;
        Close();
    }

    /// <summary>Opens the dialog, which reads the series' seasons; false when there is nothing to open.</summary>
    public bool Open()
    {
        if (!IsDone || !IsOffered || _page is not { RequestableSeriesId: { } tmdbId } page || session.ActiveServer?.BaseUri is not { } server)
        {
            return false;
        }
        _openedFor = (server, session.ProfileId, page.ContentId, ++_openings);
        _detail = null;
        Picker = null;
        Intro = AppText.Get("web.requests.seasons.choose", ("title", page.DisplayTitle));
        Error = "";
        HasLoadError = false;
        IsDone = false;
        _reading = new CancellationTokenSource();
        Loading = LoadAsync(server, tmdbId, _reading.Token);
        return true;
    }

    /// <summary>The dialog closed. A request on its way still goes through, and the page says what became of it.</summary>
    public void Close()
    {
        _reading?.Cancel();
        _reading?.Dispose();
        _reading = null;
        _openedFor = null;
        IsDone = true;
    }

    partial void OnPickerChanged(RequestSeasonsViewModel? oldValue, RequestSeasonsViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnPickerChanged;
        }
        if (newValue is not null)
        {
            newValue.PropertyChanged += OnPickerChanged;
        }
    }

    private bool CanSubmit() => !IsDone && !IsSending && Picker is { CanSubmit: true };

    /// <summary>Asks for the picked seasons. Never sent twice by itself: a second one after a lost answer would ask again.</summary>
    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        if (!CanSubmit() || _openedFor is not { } opened || _detail is not { } detail || Picker is not { } picker || _page is not { } page)
        {
            return;
        }
        if (!SeriesAirings.Acts(session, opened.Server.AbsoluteUri, opened.ProfileId))
        {
            Close();
            return;
        }
        IsSending = true;
        Error = "";
        try
        {
            await requests.CreateAsync(opened.Server, MediaRequestCreate.For(detail, picker.PickedSeasons));
            if (page.ContentId == opened.SeriesId)
            {
                page.ShowNotice(AppText.Get("web.common.requests.toast.submitted"));
            }
            if (_openedFor == opened)
            {
                Close();
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            logger.LogWarning("Requesting seasons of {SeriesId} failed: {Failure}", opened.SeriesId, ApiFailureText.Describe(ex));
            string failure = AppText.Get("requests.error.create");
            if (_openedFor == opened)
            {
                Error = failure;
            }
            else if (page.ContentId == opened.SeriesId)
            {
                page.ShowError(failure);
            }
        }
        finally
        {
            IsSending = false;
        }
        // The chips of missing episodes ask for the same seasons, whatever became of this request.
        await chips.ReadAgainAsync(opened.Server, opened.ProfileId, opened.SeriesId);
    }

    private async Task LoadAsync(Uri server, long tmdbId, CancellationToken cancellationToken)
    {
        IsLoading = true;
        try
        {
            var detail = await requests.GetDetailAsync(server, "series", tmdbId, cancellationToken);
            if (!cancellationToken.IsCancellationRequested)
            {
                _detail = detail;
                Picker = new RequestSeasonsViewModel(detail, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The dialog closed first.
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            logger.LogWarning("The seasons of a series could not be read: {Failure}", ApiFailureText.Describe(ex));
            // One closed meanwhile says nothing in the next one.
            HasLoadError |= !cancellationToken.IsCancellationRequested;
        }
        finally
        {
            // One opened again meanwhile reads for itself.
            if (!cancellationToken.IsCancellationRequested)
            {
                IsLoading = false;
            }
        }
    }

    private async Task RefreshAsync()
    {
        try
        {
            await feature.RefreshAsync();
        }
        catch (OperationCanceledException)
        {
            // Nobody waits for it: a cancelled read leaves the entry away.
        }
        ShowOffered();
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ItemDetailViewModel.State))
        {
            ShowOffered();
        }
    }

    private void OnFeatureChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RequestsFeature.Status))
        {
            ShowOffered();
        }
    }

    private void OnPickerChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(RequestSeasonsViewModel.SubmitLabel):
                OnPropertyChanged(nameof(SubmitLabel));
                break;
            case nameof(RequestSeasonsViewModel.CanSubmit):
                SubmitCommand.NotifyCanExecuteChanged();
                break;
        }
    }

    private void ShowOffered() => IsOffered = _page?.RequestableSeriesId is not null
        && feature.Status is { RequestsEnabled: true, Allowed: true, MissingSeasonsRequestable: true };
}
