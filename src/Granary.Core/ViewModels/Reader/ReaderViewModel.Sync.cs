using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Ebooks;
using Granary.Core.Reader;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Reader;

public sealed partial class ReaderViewModel
{
    private CancellationTokenSource? _delay;
    private Task _saves = Task.CompletedTask;
    private EbookMove? _pendingMove;
    private ReaderSettings? _pendingSettings;
    private Versioned<EbookConfig>? _config;
    private DateTimeOffset? _lastMove;

    private async Task LoadPositionAsync(EbookViewer v, EbookCapability capability, CancellationToken ct)
    {
        if (!capability.OrderedProgress)
        {
            return;
        }
        try
        {
            var position = (await api.PositionAsync(v, ct)).Progress;
            if (position is not null && position.ContentId != v.ContentId)
            {
                throw new JsonException();
            }
            if (Live(ct))
            {
                _saved = position;
                _canSaveProgress = true;
            }
        }
        catch (Exception ex) when (Expected(ex) && !Denied(ex))
        {
            if (Live(ct))
            {
                // A failed read is not an empty position. Keep this visit read-only for progress.
                Warning = AppText.Get("granary.reader.progressFailed");
            }
        }
    }

    private async Task LoadConfigAsync(EbookViewer v, EbookCapability capability, CancellationToken ct)
    {
        if (!capability.GuardedConfig)
        {
            return;
        }
        try
        {
            var value = await api.ConfigAsync(v, ct);
            if (value.Value.ContentId != v.ContentId || value.Value.Config is null)
            {
                throw new JsonException();
            }
            if (Live(ct))
            {
                _config = value;
                Settings = ReaderSettings.Read(value.Value.Config);
            }
        }
        catch (Exception ex) when (Expected(ex) && !Denied(ex))
        {
            if (Live(ct))
            {
                Warning = AppText.Get("granary.reader.configFailed");
            }
        }
    }

    /// <summary>Only an intentional reader movement may save. A restore, layout change or resize is silent.</summary>
    public void Move(double progress, int? page = null)
    {
        if (!Ready || _visit is null || !Live(_visit.Token) || !double.IsFinite(progress) || page is <= 0)
        {
            return;
        }
        Progress = ReadingPlace.Clamp(progress);
        Location = page is int n ? FormattableString.Invariant($"page:{n}") : ReadingPlace.Location(Progress);
        if (_canSaveProgress)
        {
            // Silo compares milliseconds. Break ties only between our own moves, never against another device's clock.
            var instant = DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds());
            if (_lastMove is { } previous && instant <= previous && previous - instant < TimeSpan.FromSeconds(1))
            {
                instant = previous.AddMilliseconds(1);
            }
            _lastMove = instant;
            _pendingMove = new(File!.Id, Location, Progress, instant);
            Schedule();
        }
    }

    public void ChangeSettings(ReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!Ready || _visit is null || !Live(_visit.Token) || settings == Settings)
        {
            return;
        }
        Settings = settings;
        if (_config is not null)
        {
            _pendingSettings = settings;
            Schedule();
        }
    }

    private void Schedule()
    {
        CancelDelay();
        _delay = new CancellationTokenSource();
        _ = LaterAsync(_delay.Token);
    }

    private async Task LaterAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(600), clock, token);
            if (!token.IsCancellationRequested)
            {
                await FlushAsync();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private void CancelDelay()
    {
        var previous = _delay;
        _delay = null;
        previous?.Cancel();
        previous?.Dispose();
    }

    public Task FlushAsync()
    {
        CancelDelay();
        if (_visit is not { } visit || _viewer is not { } viewer || !Live(visit.Token) ||
            (_pendingMove is null && _pendingSettings is null))
        {
            return _saves;
        }

        var move = _pendingMove;
        var settings = _pendingSettings;
        _pendingMove = null;
        _pendingSettings = null;
        return _saves = SaveAsync(_saves, viewer, move, settings, visit.Token);
    }

    private async Task SaveAsync(Task previous, EbookViewer v, EbookMove? move, ReaderSettings? settings, CancellationToken ct)
    {
        await previous;
        if (move is not null && Live(ct))
        {
            try
            {
                var saved = (await api.MoveAsync(v, move, ct)).Progress;
                if (saved is null || saved.ContentId != v.ContentId)
                {
                    throw new JsonException();
                }
                if (Live(ct))
                {
                    // The server may keep a newer position from another client. Do not turn its acknowledgement into a jump.
                    _saved = saved;
                    _readOn = true;
                }
            }
            catch (Exception ex) when (Expected(ex))
            {
                if (Denied(ex))
                {
                    Fail(ex, ct);
                    return;
                }
                if (Live(ct))
                {
                    Warning = AppText.Get("granary.reader.progressFailed");
                }
            }
        }

        if (settings is not null && Live(ct) && _config is { } version)
        {
            try
            {
                var config = settings.Merge(version.Value.Config);
                var saved = await api.SaveAsync(v, config, version.Version, ct);
                if (saved.Value.ContentId != v.ContentId || saved.Value.Config is null)
                {
                    throw new JsonException();
                }
                if (Live(ct))
                {
                    _config = saved;
                }
            }
            catch (Exception ex) when (Expected(ex))
            {
                if (Denied(ex))
                {
                    Fail(ex, ct);
                    return;
                }
                if (Live(ct))
                {
                    // Even queued changes must not overwrite an edit from another client after a 412 or lost reply.
                    _config = null;
                    _pendingSettings = null;
                    Warning = AppText.Get("granary.reader.configFailed");
                }
            }
        }
    }

    private void ResetSync()
    {
        CancelDelay();
        _saves = Task.CompletedTask;
        _lastMove = null;
        _pendingMove = null;
        _pendingSettings = null;
        _saved = null;
        _config = null;
        _canSaveProgress = false;
        _readOn = false;
        _pendingNotes.Clear();
        CanAnnotate = false;
        SavingNote = false;
        Notes = [];
    }
}
