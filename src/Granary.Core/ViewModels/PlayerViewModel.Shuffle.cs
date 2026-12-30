using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// As Android's ShufflePlayback and the web's ShufflePlayingNext: the server owns the order. The player keeps its
// last answer through a failed read, asks again when the prompt opens, and never resolves neighbouring episodes.
public sealed partial class PlayerViewModel
{
    private enum ShuffleChange
    {
        Refresh,
        Skip,
        Advance,
    }

    private readonly LibraryPageApi? _shuffles;
    private readonly ISessionManager? _shuffleSession;
    private ShufflePlayback? _shuffle;
    private CancellationTokenSource? _shuffleCall;
    private bool _shufflePrompt;

    [ObservableProperty]
    public partial bool IsShuffling { get; private set; }

    /// <summary>"Shuffling Lupin · Season 2".</summary>
    [ObservableProperty]
    public partial string ShuffleLabel { get; private set; } = "";

    [ObservableProperty]
    public partial string ShuffleError { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PickAnotherCommand))]
    public partial bool CanPickAnother { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PickAnotherCommand), nameof(PlayNextNowCommand))]
    public partial bool IsChangingShuffle { get; private set; }

    // The read when the prompt opens or the advance when the countdown ends.
    internal Task UpdatingShuffle { get; private set; } = Task.CompletedTask;

    private bool CanPlayNextNow => !IsChangingShuffle;

    private bool MayPickAnother => CanPickAnother && !IsChangingShuffle;

    private bool OwnsShuffle => _shuffle is { } shuffle && _request is { OnlyForServer: { } entry, OnlyForProfile: { } profile }
        && _shuffleSession is { State: SessionState.Ready, ActiveServer: { } active }
        && active.Id == entry && active.BaseUri == shuffle.Server && _shuffleSession.ProfileId == profile;

    private bool AttachShuffle(PlayRequest request)
    {
        if (_shuffles is null || _shuffleSession is not { State: SessionState.Ready, ActiveServer: { } server }
            || request.OnlyForServer != server.Id || request.OnlyForProfile != _shuffleSession.ProfileId)
        {
            return false;
        }
        _shuffle = new ShufflePlayback(request.Shuffle!, request.ContentId!, server.BaseUri);
        _shuffleSession.Changed += OnShuffleSessionChanged;
        IsShuffling = true;
        return true;
    }

    private void OnShuffleSessionChanged(object? sender, EventArgs e)
    {
        if (_shuffle is { } shuffle && !OwnsShuffle)
        {
            _dispatcher.Post(() =>
            {
                if (_shuffle == shuffle)
                {
                    CloseCommand.Execute(null);
                }
            });
        }
    }

    private void ResetShuffle()
    {
        if (_shuffle is not null)
        {
            _shuffleSession!.Changed -= OnShuffleSessionChanged;
            _shuffle = null;
        }
        CancelShuffleCall();
        IsShuffling = CanPickAnother = _shufflePrompt = false;
        ShuffleLabel = ShuffleError = "";
    }

    private bool PlayNextShufflePart(IServerPlayback playback)
    {
        if (_shuffle is null || !OwnsShuffle || ShuffleParts.Next(playback) is not { } part)
        {
            return false;
        }
        _ = PlayAsync(_request!.NextShufflePart(part.FileId));
        return true;
    }

    private void OfferShuffle()
    {
        if (_shuffle is { } shuffle)
        {
            ShuffleLabel = shuffle.Label;
            CanPickAnother = shuffle.CanPickAnother;
            _nextUp.TakeNext(shuffle.Offer(), Now);
            ShowNextUp();
        }
    }

    private void FollowShufflePrompt(NextUpView view)
    {
        if (_shuffle is null || _shufflePrompt == (view != NextUpView.None))
        {
            return;
        }
        _shufflePrompt = view != NextUpView.None;
        if (_shufflePrompt)
        {
            UpdatingShuffle = ChangeShuffleAsync(ShuffleChange.Refresh);
        }
        else
        {
            // Cancel or Keep watching also turns away an advance whose answer is still on the way.
            CancelShuffleCall();
            ShuffleError = "";
        }
    }

    private void CancelShuffleCall()
    {
        var call = _shuffleCall;
        _shuffleCall = null;
        IsChangingShuffle = false;
        call?.Cancel();
    }

    [RelayCommand(CanExecute = nameof(MayPickAnother))]
    private Task PickAnotherAsync() => CanPickAnother ? ChangeShuffleAsync(ShuffleChange.Skip) : Task.CompletedTask;

    // An advance or Pick Another supersedes a read. Only one change may be in flight, even if the countdown ends
    // just as the viewer presses Play. The named pick makes retrying a change safe after a lost response.
    private async Task ChangeShuffleAsync(ShuffleChange change, bool automatic = false)
    {
        if (!_shufflePrompt || IsChangingShuffle || _shuffle is not { } shuffle || !OwnsShuffle
            || _request is not { OnlyForServer: { } entry, OnlyForProfile: { } profile } || _shuffles is null)
        {
            return;
        }
        CancelShuffleCall();
        using var call = new CancellationTokenSource();
        _shuffleCall = call;
        if (change != ShuffleChange.Refresh)
        {
            IsChangingShuffle = true;
            ShuffleError = "";
            ShowNextUp();
        }
        LibraryShuffle? answer = null;
        bool exhausted = false;
        try
        {
            answer = change switch
            {
                ShuffleChange.Refresh => await _shuffles.GetShuffleAsync(shuffle.Server, profile, shuffle.Id, call.Token),
                ShuffleChange.Skip => await _shuffles.SkipShuffleItemAsync(shuffle.Server, profile, shuffle.Id, shuffle.Latest.Next!.ContentId, call.Token),
                _ => await _shuffles.AdvanceShuffleAsync(shuffle.Server, profile, shuffle.Id, shuffle.Playing, call.Token),
            };
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            exhausted = ex is SiloApiException { Status: 409 };
            if (!call.IsCancellationRequested && !exhausted && ex is not ProfileChangedException)
            {
                _logger.LogInformation("Shuffle {Change} failed ({Failure})", change, ApiFailureText.Describe(ex));
            }
        }
        if (_shuffleCall != call)
        {
            return;
        }
        _shuffleCall = null;
        IsChangingShuffle = false;
        if (_shuffle != shuffle || !OwnsShuffle)
        {
            return;
        }
        if (exhausted)
        {
            shuffle.IsExhausted = true;
        }
        else if (answer is { IsPlayable: true } && answer.Id == shuffle.Id)
        {
            shuffle.Update(answer);
            if (change == ShuffleChange.Advance)
            {
                if (answer.Current!.ContentId == shuffle.Playing)
                {
                    // The scope shrank to one item while advancing. Do not start it over.
                    shuffle.IsExhausted = true;
                }
                else if (!automatic || (_nextUp.AutoPlayNext && !_nextUp.IsHeld))
                {
                    CountStart(automatic);
                    await PlayAsync(PlayRequest.Shuffled(answer, entry, profile));
                    return;
                }
                // Auto-play was turned off while advancing. Keep the unplayed current for Play Now.
            }
        }
        else
        {
            // Keep the offer already on screen. Only a successful answer may restart its countdown.
            if (change != ShuffleChange.Refresh)
            {
                ShuffleError = change == ShuffleChange.Skip ? AppText.Get("upNext.pickAnotherFailed") : AppText.Get("upNext.shuffleContinueFailed");
                _nextUp.WaitForViewer(Now);
                ShowNextUp();
            }
            return;
        }
        OfferShuffle();
    }

    [RelayCommand]
    private void StopShuffling()
    {
        if (_shuffle is not { } shuffle)
        {
            return;
        }
        if (OwnsShuffle)
        {
            _ = DeleteShuffleAsync(shuffle, _request!.OnlyForProfile!);
        }
        CloseCommand.Execute(null);
    }

    // Only Stop shuffling asks for deletion. Back leaves the shuffle on the server. Neither waits for a response.
    private async Task DeleteShuffleAsync(ShufflePlayback shuffle, string profile)
    {
        try
        {
            await _shuffles!.DeleteShuffleAsync(shuffle.Server, profile, shuffle.Id, CancellationToken.None);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            // As on Android, the server will clean up an unused shuffle.
            _logger.LogInformation("The shuffle could not be deleted ({Failure})", ex.GetType().Name);
        }
    }
}
