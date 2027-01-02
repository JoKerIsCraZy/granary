using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// The episodes before the recap's window, a page at a time, from what the server holds (the web's
/// <c>EarlierEpisodes.tsx</c>): what it noted in each, else the episode's description. Paging costs the server's AI nothing.
/// </summary>
public sealed partial class EarlierEpisodesViewModel : ObservableObject
{
    private readonly CompanionScope _scope;
    private readonly CancellationTokenSource _left;
    private readonly List<EarlierEpisode> _episodes = [];
    private string? _cursor;
    private bool _isRead;
    private bool _hasFailed;

    internal EarlierEpisodesViewModel(CompanionScope scope)
    {
        _scope = scope;
        _left = CancellationTokenSource.CreateLinkedTokenSource(scope.Lifetime);
        Update();
    }

    [ObservableProperty]
    public partial string Scope { get; private set; } = "";

    /// <summary>In place of the rows, or under them when a later page failed.</summary>
    [ObservableProperty]
    public partial CompanionNotice? Notice { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<RecapBulletRow> Rows { get; private set; } = [];

    /// <summary>More pages follow; the button also asks again for one that failed.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    /// <summary>Reads the next page, the first one at first.</summary>
    [RelayCommand]
    internal async Task LoadMoreAsync()
    {
        var token = _left.Token;
        try
        {
            var page = await _scope.EarlierAsync(_cursor, token);
            token.ThrowIfCancellationRequested();
            _episodes.AddRange(page.Items ?? []);
            _cursor = page.Page is { HasMore: true } next ? next.NextCursor : null;
            _isRead = true;
            _hasFailed = false;
        }
        catch (Exception ex) when (CompanionRetry.IsExpected(ex))
        {
            if (token.IsCancellationRequested)
            {
                return;
            }
            _hasFailed = true;
        }
        Update();
    }

    internal void Leave() => _left.Cancel();

    private void Update()
    {
        var numbers = _episodes.Select(e => e.Episode?.Number).OfType<int>().ToList();
        Scope = numbers.Count == 0 ? ""
            : numbers.Min() == numbers.Max()
                ? AppText.Get("web.player.companion.previously.earlierScopeEpisode", "episode", RecapBulletRow.Code(numbers[0]))
                : AppText.Get("web.player.companion.previously.earlierScopeRange",
                    "first", RecapBulletRow.Code(numbers.Min()), "last", RecapBulletRow.Code(numbers.Max()));
        Notice = _hasFailed ? CompanionNotice.Of("web.player.companion.previously.earlierFailed")
            : !_isRead ? CompanionNotice.Busy("web.player.companion.previously.earlierLoading")
            : _episodes.Count == 0 ? CompanionNotice.Of("web.player.companion.previously.earlierEmpty")
            : null;
        HasMore = _hasFailed || _cursor is not null;
        // Rows of the pages before stay the ones on screen, opened as they were.
        IReadOnlyList<RecapBulletRow> rows = [.. _episodes.SelectMany(RowsOf)];
        Rows = [.. Rows, .. rows.Skip(Rows.Count)];
    }

    private static IEnumerable<RecapBulletRow> RowsOf(EarlierEpisode episode)
    {
        if (episode.Events is { } events)
        {
            return events.Select(e => new RecapBulletRow(e.Text ?? "", episode.Episode, e.Line, showsSeason: false));
        }
        return episode.Synopsis is { Length: > 0 } synopsis
            ? [new RecapBulletRow(synopsis, episode.Episode, line: null, showsSeason: false)]
            : [];
    }
}
