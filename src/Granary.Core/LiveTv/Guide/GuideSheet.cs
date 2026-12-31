using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv.Guide;

/// <summary>Rows over some time that could not be read; asked again only when the viewer says so.</summary>
/// <param name="ToRow">The row after the last one.</param>
public sealed record GuideFailure(int FromRow, int ToRow, GuideSpan Span);

/// <summary>
/// One list of the guide: every row's place is known from the list's length, and only the rows and the time on screen are read, in
/// blocks (<see cref="GuideBlocks"/>), with a little around them once that is in (the web's <c>hooks/useGuideSheet.ts</c>). A view
/// that moves fast is read where it stops. A row whose block is not read has no channel yet.
/// </summary>
/// <remarks>Used on the UI thread.</remarks>
internal sealed class GuideSheet : IDisposable
{
    // How long the view must rest before what it shows is read; a view that has rested longer is read at once.
    internal static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(120);
    internal static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(250);

    // A view on the move for longer rests longer when its steps come slowly (a held key), shorter when they come with every frame.
    private static readonly TimeSpan LongMove = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan SlowStep = TimeSpan.FromMilliseconds(80);
    private static readonly TimeSpan SlowRest = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan FastRest = TimeSpan.FromMilliseconds(60);

    /// <summary>How long nothing must happen before what is around the view is read.</summary>
    internal static readonly TimeSpan Idle = TimeSpan.FromMilliseconds(300);

    // What matches a search changes as programs start; sooner while the server still builds its index of titles.
    internal static readonly TimeSpan SearchRefresh = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan PartialSearchRefresh = TimeSpan.FromSeconds(5);

    // The time that holds now is read again, in case no event said that the schedule changed.
    internal static readonly TimeSpan NowRefresh = TimeSpan.FromMinutes(5);

    // The lineup changed: read again at once, but never in a tight loop while it keeps changing.
    internal static readonly TimeSpan StaleGap = TimeSpan.FromSeconds(2);

    // A block that is shown, and could not be read again, is tried again after this, then ever less often.
    private static readonly TimeSpan FailureGap = TimeSpan.FromSeconds(20);

    // Back on the page, what is on now is read again when it is older than this.
    private static readonly TimeSpan ReturnAge = TimeSpan.FromMinutes(1);

    internal const int MostReads = 4;
    internal const int MostBlocks = 64;
    private const int AheadBlocks = 2;
    private const int FirstRows = 20;

    private readonly IGuideSource _source;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly WatchTimer _resting;
    private readonly WatchTimer _wake;
    private readonly CancellationTokenSource _closed = new();
    private readonly Dictionary<Part, Held> _held = [];
    private readonly Dictionary<Part, Read> _reads = [];
    private readonly Dictionary<Part, Exception> _failed = [];
    // Could not be read ahead: asked for again once it is on screen.
    private readonly HashSet<Part> _unread = [];
    // Their lineup moved while they were read: asked for again after a moment.
    private readonly Dictionary<Part, DateTimeOffset> _notBefore = [];
    private readonly HashSet<Part> _reordered = [];
    private readonly Dictionary<int, Joined> _joined = [];
    // What is drawn for each block around the stretches it was last asked for; made again when a block or the view changes.
    private readonly Dictionary<int, Joined?> _drawn = [];
    private (int Focus, GuideRun Kept) _drawnAround;
    private Held? _latest;
    private Dictionary<string, int>? _places;
    private GuideSpan _view;
    private GuideRun _rows;
    // The view as it last rested: what is read follows it.
    private Reach _reach;
    private DateTimeOffset _lastMove = DateTimeOffset.MinValue;
    private DateTimeOffset _movingSince;
    private TimeSpan _step;
    private DateTimeOffset _idleSince;
    private bool _isDragging;
    private bool _isActive = true;
    private long _uses;
    private string? _lineup;
    private (string ChannelId, int Row)? _top;
    private Read? _finding;
    // The length of the list in the lineup it was last looked up in, while no block of that is in.
    private (string? Lineup, int Total)? _foundTotal;

    /// <param name="openRow">The row the guide opens at, the one watched last say; null for the first.</param>
    public GuideSheet(IGuideSource source, TvFilter filter, GuideFrame frame, GuideSpan view, int? openRow, TimeProvider time, IUiDispatcher dispatcher, ILogger logger)
    {
        _source = source;
        Filter = filter;
        Frame = frame;
        _time = time;
        _logger = logger;
        _resting = new WatchTimer(time, dispatcher);
        _wake = new WatchTimer(time, dispatcher);
        _view = view;
        _rows = openRow is { } row ? new GuideRun(Math.Max(0, row - (FirstRows / 2)), row + (FirstRows / 2)) : new GuideRun(0, FirstRows);
        _reach = ReachOf(default);
        _lineup = source.LineupRevision;
    }

    /// <summary>What is drawn, or how it stands, changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The lineup changed, and the channel at the top of the screen with it: its new row, for the guide to follow it.</summary>
    public event EventHandler<int>? Moved;

    public TvFilter Filter { get; }

    public GuideFrame Frame { get; }

    /// <summary>How many rows the list has; null until the server said.</summary>
    public int? Total => Latest()?.Block.Total ?? FoundTotal;

    /// <summary>The first read failed, and there is nothing to show at all.</summary>
    public Exception? Failure => Total is null or 0 && _reads.Count == 0
        ? Shown().Select(part => _failed.GetValueOrDefault(part)).FirstOrDefault(failure => failure is not null)
        : null;

    /// <summary>Something on screen is being read.</summary>
    public bool IsReading => _reads.Any(read => !read.Value.IsAhead);

    /// <summary>The server is still building its index of titles: more may be found in a moment.</summary>
    public bool IsPartial => Latest()?.Block.IsPartial == true;

    /// <summary>The first row on screen: where another visit of the list opens.</summary>
    public int FirstRow => _rows.From;

    // Its length in the lineup the page knows of: what is drawn may still be of the one before.
    private int? CurrentTotal => Latest() is { } latest && (_lineup is null || latest.Block.LineupRevision == _lineup) ? latest.Block.Total : FoundTotal;

    private int? FoundTotal => _foundTotal is { } found && found.Lineup == _lineup ? found.Total : null;

    private bool Follows => Filter.Kind is not null || !string.IsNullOrWhiteSpace(Filter.Search);

    /// <summary>The reads under way, for tests.</summary>
    internal Task Reading => Task.WhenAll(_reads.Values.Append(_finding).OfType<Read>().Select(read => read.Work));

    public void Start() => Pump();

    /// <summary>The time the lanes show, and the first and last row on screen.</summary>
    public void See(GuideSpan view, int from, int to)
    {
        if (view != _view || _rows != new GuideRun(from, to))
        {
            _view = view;
            _rows = new GuideRun(from, to);
            Settle();
        }
    }

    /// <summary>The viewer holds the scroll bar, or pans: what is on screen is read once they stop or let go.</summary>
    public void SetDragging(bool isDragging)
    {
        if (_isDragging != isDragging)
        {
            _isDragging = isDragging;
            if (!isDragging && _resting.IsWaiting)
            {
                Arrive();
            }
        }
    }

    /// <summary>The page went out of sight, or came back: only a guide in sight reads.</summary>
    public void SetActive(bool isActive)
    {
        if (_isActive == isActive)
        {
            return;
        }
        _isActive = isActive;
        if (isActive)
        {
            var now = _time.GetUtcNow();
            foreach (var held in Shown().Select(part => _held.GetValueOrDefault(part)).OfType<Held>())
            {
                held.IsStale |= held.Block.Span.Holds(_source.Now) && now - held.AskedAt >= ReturnAge;
            }
            Pump();
            return;
        }
        _wake.Clear();
        foreach (var (part, read) in _reads.Where(read => read.Value.IsAhead).ToList())
        {
            Stop(part, read);
        }
    }

    /// <summary>What was read may be out of date: what is on screen is read again, the rest when it is next shown.</summary>
    public void Invalidate()
    {
        foreach (var held in _held.Values)
        {
            held.IsStale = true;
        }
        foreach (var read in _reads.Values)
        {
            read.IsOutdated = true;
        }
        Pump();
    }

    /// <summary>The viewer turned a channel's star: its row shows that before the list is read again.</summary>
    public void TurnFavorite(string channelId, bool favorite)
    {
        bool isHeld = false;
        foreach (var held in _held.Values)
        {
            var rows = held.Block.Rows;
            if (rows.Any(row => row.Channel.Id == channelId && row.Channel.Favorite != favorite))
            {
                held.Block = held.Block with { Rows = [.. rows.Select(row => row.Channel.Id == channelId ? row with { Channel = row.Channel with { Favorite = favorite } } : row)] };
                isHeld = true;
            }
        }
        if (isHeld)
        {
            Tell();
        }
    }

    /// <summary>The lineup may be another one: the viewer stays on the channel at the top of the screen, wherever it stands now.</summary>
    public void CheckLineup()
    {
        if (_source.LineupRevision is not { } lineup || lineup == _lineup)
        {
            return;
        }
        bool isFirst = _lineup is null;
        _lineup = lineup;
        Forget();
        _finding?.Cancel();
        _finding = null;
        if (!isFirst && _isActive && _top is { Row: > 0 } top)
        {
            _finding = new Read(isAhead: false, _closed.Token);
            _finding.Work = FindTopAsync(top.ChannelId, top.Row, _finding);
        }
        Pump();
    }

    /// <summary>Asks again for whatever failed.</summary>
    public void Retry()
    {
        _failed.Clear();
        Pump();
        Tell();
    }

    /// <summary>The row at a place of the list, over the time held around the view; null while it is not read.</summary>
    public GuideRow? RowAt(int index) => BlockAt(index) is { } block ? block.Rows[index - block.Offset] : null;

    /// <summary>The place of a channel among the rows read.</summary>
    public int? PlaceOf(string channelId) => Places().TryGetValue(channelId, out int found) ? found : null;

    /// <summary>Every row read, in the list's order.</summary>
    public IEnumerable<GuideRow> RowsRead() => Places().Values.Order().Select(RowAt).OfType<GuideRow>();

    /// <summary>The whole list is read: a channel that is not in it is not in the list.</summary>
    public bool IsComplete => Total is { } total && Places().Count == total;

    private Dictionary<string, int> Places()
    {
        if (_places is null)
        {
            _places = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (int number in _held.Keys.Select(part => part.Block).Distinct().Order())
            {
                if (JoinedOf(number) is { } block)
                {
                    for (int at = 0; at < block.Rows.Count; at++)
                    {
                        _places.TryAdd(block.Rows[at].Channel.Id, block.Offset + at);
                    }
                }
            }
        }
        return _places;
    }

    /// <summary>The first row read at <paramref name="from"/> or after it, up to <paramref name="to"/>.</summary>
    public int? FirstRead(int from, int to)
    {
        for (int row = Math.Max(0, from); row <= to; row++)
        {
            if (RowAt(row) is not null)
            {
                return row;
            }
        }
        return null;
    }

    /// <summary>What on screen could not be read.</summary>
    public IReadOnlyList<GuideFailure> Failures() =>
        [.. Shown().Where(_failed.ContainsKey).Select(part => new GuideFailure(part.Block * GuideBlocks.Rows, (part.Block + 1) * GuideBlocks.Rows, Frame.SpanOf(part.Stretch)))];

    public void Dispose()
    {
        _isActive = false;
        _resting.Dispose();
        _wake.Dispose();
        _closed.Cancel();
        _reads.Clear();
        _finding = null;
    }

    private Joined? BlockAt(int row) => JoinedOf(GuideBlocks.BlockOf(row)) is { } block && row >= block.Offset && row < block.Offset + block.Rows.Count ? block : null;

    // The newest answer of the lineup that is drawn: the one the page knows of once any block of it is in, else the last one read.
    private Held? Latest() => _latest ??= _held.Values.Where(held => held.Block.LineupRevision == _lineup).MaxBy(held => held.Answer)
        ?? _held.Values.MaxBy(held => held.Answer);

    private void Forget()
    {
        _latest = null;
        _places = null;
        _drawn.Clear();
    }

    // A block's rows over the stretches read around the view. With none near it (a jump) the nearest still names the channels.
    private Joined? JoinedOf(int block)
    {
        var around = (Focus: Frame.StretchAt(_view.From), Kept: Frame.Kept(_view));
        if (around != _drawnAround)
        {
            _drawnAround = around;
            _drawn.Clear();
        }
        if (!_drawn.TryGetValue(block, out var drawn))
        {
            _drawn[block] = drawn = Latest() is { } latest ? Join(block, latest, around.Focus, around.Kept) : null;
        }
        return drawn;
    }

    private Joined? Join(int block, Held latest, int focus, GuideRun kept)
    {
        var read = _held.Keys.Where(part => part.Block == block && Drawn(part, latest) is not null).Select(part => part.Stretch).ToList();
        if (read.Count == 0)
        {
            _joined.Remove(block);
            return null;
        }
        int middle = read.MinBy(stretch => (Math.Abs(stretch - focus), stretch));
        var (from, to) = (middle, middle);
        if (kept.Holds(middle))
        {
            while (kept.Holds(from - 1) && Drawn(new Part(block, from - 1), latest) is not null)
            {
                from--;
            }
            while (kept.Holds(to + 1) && Drawn(new Part(block, to + 1), latest) is not null)
            {
                to++;
            }
        }
        var parts = Enumerable.Range(from, to - from + 1).Select(stretch => _held[new Part(block, stretch)].Block).ToList();
        var head = _held[new Part(block, middle)].Block;
        var before = _joined.GetValueOrDefault(block);
        // Two orders of a search can stand beside each other: the rows are those of the time looked at.
        if (before is not null && ReferenceEquals(before.Head, head) && before.Parts.SequenceEqual(parts, ReferenceEqualityComparer.Instance))
        {
            return before;
        }
        return _joined[block] = new Joined(parts, head, GuideBlocks.Join(parts, head, before?.Rows));
    }

    // A block of another order of a search stays while it is on screen, until it is read again.
    private GuideBlock? Drawn(Part part, Held latest) =>
        _held.TryGetValue(part, out var held) && held.Block.LineupRevision == latest.Block.LineupRevision
            && (held.Block.SearchRevision == latest.Block.SearchRevision || IsShown(part)) ? held.Block : null;

    private bool IsShown(Part part) => _reach.Blocks.Holds(part.Block) && _reach.Stretches.Holds(part.Stretch);

    private Reach ReachOf(Reach before)
    {
        var blocks = new GuideRun(GuideBlocks.BlockOf(_rows.From), GuideBlocks.BlockOf(Math.Max(_rows.From, _rows.To)));
        return new Reach(blocks, Frame.Shown(_view), Frame.Near(_view), Way(blocks.From - before.Blocks.From, before.Down), Way(_view.From.CompareTo(before.From), before.Later), _view.From);
    }

    private static int Way(int moved, int before) => moved == 0 ? before : Math.Sign(moved);

    // The view moved: it is read at once after a rest, else where it stops.
    private void Settle()
    {
        var at = _time.GetUtcNow();
        var gap = at - _lastMove;
        bool isQuiet = !_isDragging && gap >= Quiet && !_resting.IsWaiting;
        if (gap >= Quiet)
        {
            _movingSince = at;
            _step = TimeSpan.Zero;
        }
        else
        {
            _step = _step == TimeSpan.Zero ? gap : (_step * 0.6) + (gap * 0.4);
        }
        _lastMove = _idleSince = at;
        if (!_resting.IsWaiting && ReachOf(_reach).IsSameAs(_reach))
        {
            return;
        }
        if (isQuiet)
        {
            Arrive();
            return;
        }
        bool isLong = at - _movingSince > LongMove;
        _resting.Set(_isDragging ? SlowRest : !isLong ? Rest : _step >= SlowStep ? SlowRest : FastRest, Arrive);
    }

    private void Arrive()
    {
        _resting.Clear();
        _reach = ReachOf(_reach);
        Pump();
        Tell();
    }

    private IEnumerable<Part> Shown()
    {
        int last = CurrentTotal is { } total ? Math.Min(_reach.Blocks.To, GuideBlocks.LastBlock(total)) : _reach.Blocks.To;
        for (int block = Math.Min(_reach.Blocks.From, last); block <= last; block++)
        {
            for (int stretch = _reach.Stretches.From; stretch <= _reach.Stretches.To; stretch++)
            {
                yield return new Part(block, stretch);
            }
        }
    }

    // The blocks above and below, more of them the way the view moves; then the next stretch for the rows on screen, and the one
    // before when the view goes back or comes near its start.
    private IEnumerable<Part> Ahead()
    {
        if (CurrentTotal is not (> 0 and { } total))
        {
            return [];
        }
        var (blocks, stretches, near, down, later, _) = _reach;
        int below = down >= 0 ? AheadBlocks : 1;
        int above = down <= 0 ? AheadBlocks : 1;
        var parts = new List<Part>();
        for (int step = 1; step <= AheadBlocks; step++)
        {
            for (int stretch = stretches.From; stretch <= stretches.To; stretch++)
            {
                if (step <= below)
                {
                    parts.Add(new Part(blocks.To + step, stretch));
                }
                if (step <= above)
                {
                    parts.Add(new Part(blocks.From - step, stretch));
                }
            }
        }
        for (int block = blocks.From; block <= blocks.To; block++)
        {
            parts.Add(new Part(block, stretches.To + 1));
            if (later < 0 || near.From < stretches.From)
            {
                parts.Add(new Part(block, stretches.From - 1));
            }
        }
        return parts.Where(part => part.Block >= 0 && part.Block <= GuideBlocks.LastBlock(total) && Frame.Has(part.Stretch) && !_unread.Contains(part));
    }

    // Reads what the view needs and does not have, what is on screen first; stops what it no longer needs; and sets the clock for
    // when something is due.
    private void Pump()
    {
        _wake.Clear();
        // While the viewer's channel is looked for, the rows to read are not known.
        if (!_isActive || _finding is not null)
        {
            return;
        }
        var now = _time.GetUtcNow();
        var shown = Shown().ToList();
        var ahead = Ahead().ToList();
        foreach (var (part, read) in _reads.ToList())
        {
            // One that left the screen gives way to what came onto it.
            read.IsAhead = !shown.Contains(part);
            if (read.IsAhead && !ahead.Contains(part))
            {
                Stop(part, read);
            }
        }
        NoteOrder(shown);
        var next = DateTimeOffset.MaxValue;
        foreach (var part in shown.Where(part => !_reads.ContainsKey(part) && !_failed.ContainsKey(part)))
        {
            var due = DueAt(part);
            if (due > now)
            {
                next = due < next ? due : next;
                continue;
            }
            if (_reads.Count >= MostReads && _reads.FirstOrDefault(read => read.Value.IsAhead) is { Value: { } other } behind)
            {
                Stop(behind.Key, other);
            }
            if (_reads.Count < MostReads)
            {
                Begin(part, isAhead: false);
            }
        }
        if (shown.TrueForAll(part => _held.ContainsKey(part) && !_reads.ContainsKey(part)) && !_resting.IsWaiting
            && ahead.Where(part => !_reads.ContainsKey(part) && DueAt(part) <= now).ToList() is { Count: > 0 } wanted)
        {
            var idleAt = _idleSince + Idle;
            if (idleAt > now)
            {
                next = idleAt < next ? idleAt : next;
            }
            else
            {
                foreach (var part in wanted.Take(MostReads - _reads.Count))
                {
                    Begin(part, isAhead: true);
                }
            }
        }
        if (next < DateTimeOffset.MaxValue)
        {
            _wake.Set(next - now, Pump);
        }
    }

    // A search's blocks are read each on its own, and its order changes with what is on. Those on screen of another order than the
    // newest answer are read again at once, each once: an order that keeps changing waits for their own next read.
    private void NoteOrder(List<Part> shown)
    {
        if (!shown.Exists(IsOutOfOrder))
        {
            _reordered.Clear();
        }
    }

    private bool IsOutOfOrder(Part part) => Latest() is { } latest && _held.TryGetValue(part, out var held)
        && held.Block.LineupRevision == latest.Block.LineupRevision && held.Block.SearchRevision != latest.Block.SearchRevision;

    // When a block is to be read again, by this PC's clock.
    private DateTimeOffset DueAt(Part part)
    {
        if (!_held.TryGetValue(part, out var held))
        {
            return _notBefore.GetValueOrDefault(part, DateTimeOffset.MinValue);
        }
        if (held.Failures > 0)
        {
            return held.AskedAt + (FailureGap * (1 << Math.Min(held.Failures - 1, 4)));
        }
        if (held.IsStale || (_source.LineupRevision is { } lineup && held.Block.LineupRevision != lineup))
        {
            return held.AskedAt + StaleGap;
        }
        if (IsOutOfOrder(part) && !_reordered.Contains(part))
        {
            return DateTimeOffset.MinValue;
        }
        return Follows ? held.AskedAt + (held.Block.IsPartial ? PartialSearchRefresh : SearchRefresh)
            : held.Block.Span.Holds(_source.Now) ? held.AskedAt + NowRefresh
            : DateTimeOffset.MaxValue;
    }

    private void Begin(Part part, bool isAhead)
    {
        if (IsOutOfOrder(part))
        {
            _reordered.Add(part);
        }
        var read = new Read(isAhead, _closed.Token);
        _reads.Add(part, read);
        read.Work = ReadAsync(part, read);
    }

    private void Stop(Part part, Read read)
    {
        _reads.Remove(part);
        read.Cancel();
    }

    private async Task ReadAsync(Part part, Read read)
    {
        var askedAt = _time.GetUtcNow();
        try
        {
            var block = await GuideBlocks.ReadAsync((span, offset, cursor, limit, token) => _source.ReadGuideAsync(Filter, span, offset, cursor, limit, token),
                part.Block, Frame.SpanOf(part.Stretch), read.Token);
            if (read.IsCancelled)
            {
                return;
            }
            _notBefore.Remove(part);
            _unread.Remove(part);
            // Read ahead after it failed on screen: it is there now.
            _failed.Remove(part);
            // The viewer's channel is looked for from where it stood before this answer.
            CheckLineup();
            _held[part] = new Held(block, askedAt, ++_uses) { IsStale = read.IsOutdated };
            Forget();
            DropFarthest();
        }
        catch (OperationCanceledException) when (read.IsCancelled)
        {
            return;
        }
        catch (GuideLineupMovedException)
        {
            _notBefore[part] = _time.GetUtcNow() + StaleGap;
            if (_held.TryGetValue(part, out var old))
            {
                (old.AskedAt, old.IsStale) = (askedAt, true);
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            if (read.IsCancelled)
            {
                return;
            }
            _logger.LogWarning(ex, "Could not read a part of the guide");
            if (_held.TryGetValue(part, out var shown))
            {
                // What is shown stays; it is tried again by itself.
                shown.Failures++;
                shown.AskedAt = askedAt;
            }
            else if (read.IsAhead)
            {
                _unread.Add(part);
            }
            else
            {
                _failed[part] = ex;
            }
        }
        finally
        {
            read.End();
        }
        _reads.Remove(part);
        _idleSince = _time.GetUtcNow();
        Pump();
        Tell();
    }

    private async Task FindTopAsync(string channelId, int row, Read read)
    {
        TvListPosition? place = null;
        try
        {
            place = await _source.FindRowAsync(Filter, channelId, read.Token);
        }
        catch (OperationCanceledException) when (read.IsCancelled)
        {
            return;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning(ex, "Could not find the viewer's channel in the changed lineup");
        }
        finally
        {
            read.End();
        }
        if (read.IsCancelled)
        {
            return;
        }
        _finding = null;
        if (place is not null)
        {
            _foundTotal = (_lineup, place.Total);
            if (place.Offset != row)
            {
                int shift = place.Offset - row;
                _rows = new GuideRun(Math.Max(0, _rows.From + shift), Math.Max(0, _rows.To + shift));
                _reach = ReachOf(_reach);
                _top = (channelId, place.Offset);
                Moved?.Invoke(this, _rows.From);
            }
        }
        Pump();
        Tell();
    }

    // Kept are the blocks on screen, and of the others those shown last.
    private void DropFarthest()
    {
        foreach (var part in Shown())
        {
            if (_held.TryGetValue(part, out var held))
            {
                held.Use = ++_uses;
            }
        }
        while (_held.Count > MostBlocks)
        {
            var oldest = _held.MinBy(held => held.Value.Use).Key;
            _held.Remove(oldest);
            if (!_held.Keys.Any(part => part.Block == oldest.Block))
            {
                _joined.Remove(oldest.Block);
            }
        }
    }

    private void Tell()
    {
        Forget();
        // The channel the viewer looks at: the first row read at the top of the screen.
        if (_finding is null && FirstRead(_rows.From, _rows.To) is { } first)
        {
            _top = (RowAt(first)!.Channel.Id, first);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private readonly record struct Part(int Block, int Stretch);

    /// <param name="Down">1 when the view last went down the list, -1 up; <paramref name="Later"/> the same for time.</param>
    private readonly record struct Reach(GuideRun Blocks, GuideRun Stretches, GuideRun Near, int Down, int Later, DateTimeOffset From)
    {
        public bool IsSameAs(Reach other) => this with { From = other.From } == other;
    }

    private sealed record Joined(IReadOnlyList<GuideBlock> Parts, GuideBlock Head, IReadOnlyList<GuideRow> Rows)
    {
        public int Offset => Head.Offset;
    }

    private sealed class Held(GuideBlock block, DateTimeOffset askedAt, long answer)
    {
        public GuideBlock Block { get; set; } = block;

        /// <summary>When it was last asked for, by this PC's clock.</summary>
        public DateTimeOffset AskedAt { get; set; } = askedAt;

        /// <summary>Counts the answers: the highest is the newest.</summary>
        public long Answer { get; } = answer;

        public long Use { get; set; } = answer;

        public bool IsStale { get; set; }

        public int Failures { get; set; }
    }

    private sealed class Read(bool isAhead, CancellationToken closed)
    {
        private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(closed);
        private bool _hasEnded;

        public bool IsAhead { get; set; } = isAhead;

        /// <summary>What was asked for changed since.</summary>
        public bool IsOutdated { get; set; }

        public CancellationToken Token => _stop.Token;

        public bool IsCancelled => _stop.IsCancellationRequested;

        public Task Work { get; set; } = Task.CompletedTask;

        public void Cancel()
        {
            if (!_hasEnded)
            {
                _stop.Cancel();
            }
        }

        /// <summary>It is over: the sheet's own token lets go of it.</summary>
        public void End()
        {
            _hasEnded = true;
            _stop.Dispose();
        }
    }
}
