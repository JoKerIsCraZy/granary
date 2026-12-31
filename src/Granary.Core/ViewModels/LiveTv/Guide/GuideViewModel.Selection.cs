using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.LiveTv.Watch;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>
/// A program a search found that the rows do not name by themselves: one later in the schedule, or inside a run of short programs.
/// </summary>
/// <param name="Time">When it starts, "Tomorrow 1:00 AM".</param>
public sealed record GuideMatch(TvChannelLook Channel, string Title, string Time, DateTimeOffset Start);

// The picked program and its details. Until the viewer picks one, it is what is on now on the channel watched last.
public sealed partial class GuideViewModel
{
    /// <summary>How long a program that was asked for by its time may take to be read.</summary>
    internal static readonly TimeSpan MostWait = TimeSpan.FromSeconds(10);

    // How many matches are listed above the grid; the rest are found by their rows.
    private const int MostMatches = 12;

    private readonly WatchTimer _awaiting;
    private GuideDetailsViewModel? _details;
    private Picked? _picked;
    private Chosen? _selected;
    // What the guide chose by itself, as last seen: for when the time that holds now is not read, days away.
    private Chosen? _lastDefault;
    private Awaited? _awaited;

    /// <summary>The details of the picked program; null while there is none, or its time is still being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPanel), nameof(ShowsBar), nameof(Sheet))]
    public partial GuideDetailsViewModel? Panel { get; private set; }

    /// <summary>The same over the page, while they are open there.</summary>
    public GuideDetailsViewModel? Sheet => IsSheetOpen ? Panel : null;

    /// <summary>The details stand beside the grid.</summary>
    public bool ShowsPanel => IsRoomy && IsDetailsOpen && Panel is not null;

    /// <summary>A bar under the grid names the picked program instead.</summary>
    public bool ShowsBar => !IsRoomy && Panel is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMatches))]
    public partial IReadOnlyList<GuideMatch> Matches { get; private set; } = [];

    public bool HasMatches => Matches.Count > 0;

    /// <summary>A click asks for a program: its details open. Moving on with the keyboard leaves them as they are.</summary>
    void IGuideGridHost.Pick(GuideRow row, GuideCell cell, bool byPointer)
    {
        // A choice made in the grid replaces a program that is still on its way.
        DropAwaited();
        _picked = PickOf(new Chosen(row, cell));
        Choose();
        if (byPointer && IsRoomy && !IsDetailsOpen)
        {
            SetDetails(true);
        }
    }

    [RelayCommand]
    private void ShowMatch(GuideMatch match) => ShowProgram(match.Channel.Id, match.Start, isOnAir: match.Start <= Now);

    // The grid goes to the program's time (to now for one on air) unless that is on screen, brings its row in view and picks its
    // cell once that is read.
    private void ShowProgram(string channelId, DateTimeOffset start, bool isOnAir)
    {
        var at = isOnAir ? Now : start;
        if (!Grid.View.Holds(at))
        {
            GoTo(isOnAir ? null : start);
        }
        Await(new Awaited(channelId, at, Filter: null));
        Grid.Reveal(channelId);
        Choose();
    }

    /// <summary>A cell as the guide has it now; null when it is not read any more.</summary>
    internal (GuideRow Row, GuideCell Cell)? Find(GuideSelection selection) =>
        RowOf(selection.ChannelId) is { } row && row.Find(selection.CellKey) is { } cell ? (row, cell) : null;

    private void Await(Awaited awaited)
    {
        _awaited = awaited;
        // One that does not come is given up: its channel may be gone, or its time outside the schedule. The details then show the
        // guide's own choice.
        _awaiting.Set(MostWait, () =>
        {
            DropAwaited();
            Choose();
        });
    }

    private void DropAwaited()
    {
        _awaited = null;
        _awaiting.Clear();
    }

    private GuideRow? RowOf(string? channelId) => channelId is not null && _sheet?.PlaceOf(channelId) is { } place ? _sheet.RowAt(place) : null;

    private Picked PickOf(Chosen chosen) => new(chosen.Row.Channel.Id, chosen.Cell.Key, chosen.Cell.Start, chosen.Cell.Holds(Now), chosen);

    private void Choose()
    {
        if (_awaited is { } awaited && RowOf(awaited.ChannelId) is { } row && row.Held.Holds(awaited.At))
        {
            DropAwaited();
            if (row.CellAt(awaited.At) is { } cell)
            {
                _picked = PickOf(new Chosen(row, cell));
            }
        }
        var live = LiveDefault();
        _lastDefault = live ?? _lastDefault;
        _selected = _sheet is { Total: > 0 } ? Selected(live) ?? live ?? _lastDefault : null;
        if (_picked is { } picked && _selected is { } now && now.Cell.Key == picked.CellKey && now.Row.Channel.Id == picked.ChannelId)
        {
            // Kept as it is now drawn, so it is right when its time is no longer held.
            _picked = picked with { Seen = now };
        }
        Grid.Select(_selected is { } selected ? new GuideSelection(selected.Row.Channel.Id, selected.Cell.Key) : null);
        ShowPanel();
    }

    // What is on now on the channel watched last, else on the first one.
    private Chosen? LiveDefault() =>
        (RowOf(_openingChannel) ?? _sheet?.RowsRead().FirstOrDefault()) is { } row && row.Held.Holds(Now) && row.CellAt(Now) is { } cell ? new Chosen(row, cell) : null;

    // The viewer's pick as the guide has it now. While its row or its time is not read it stays as it was last seen, and nothing else
    // is picked in its stead.
    private Chosen? Selected(Chosen? live)
    {
        if (_picked is not { } picked)
        {
            return null;
        }
        var row = RowOf(picked.ChannelId);
        if (row?.Find(picked.CellKey) is { } cell)
        {
            return new Chosen(row, cell);
        }
        var at = picked.WasOnAir ? Now : picked.At;
        if (row is null)
        {
            // A list read whole says that a filter left the channel out: a channel that is in it stands in, at the same time. The pick
            // itself is kept for when the filter goes.
            return _sheet!.IsComplete ? ChosenAt(_sheet.RowsRead().First(), at) ?? live : picked.Seen;
        }
        if (!row.Held.Overlaps(new GuideSpan(picked.Seen.Cell.Start, picked.Seen.Cell.End)))
        {
            return picked.Seen;
        }
        // Its time is read and it is gone: the schedule changed under it. What the channel shows at the same time takes its place.
        var last = row.Held.To - TimeSpan.FromTicks(1);
        return ChosenAt(row, at < row.Held.From ? row.Held.From : at > last ? last : at);
    }

    private static Chosen? ChosenAt(GuideRow row, DateTimeOffset at) => row.CellAt(at) is { } cell ? new Chosen(row, cell) : null;

    private void ShowPanel()
    {
        if (_selected is not { } selected || _awaited is not null || !_isActive)
        {
            _details?.Stop();
            Panel = _isActive ? null : Panel;
            return;
        }
        _details ??= NewDetails(selected.Row, selected.Cell);
        _details.Show(selected.Row, selected.Cell);
        Panel = _details;
    }

    private void ShowMatches()
    {
        var matches = _filter.Search is null || _sheet is not { Total: > 0 } sheet ? []
            : sheet.RowsRead().Where(IsHiddenMatch).Take(MostMatches).Select(MatchOf).ToList();
        if (!matches.SequenceEqual(Matches))
        {
            Matches = matches;
        }
    }

    // The row names the match itself when that very program is on now and has a cell: not in a run, nor while the guide shows another
    // day.
    private bool IsHiddenMatch(GuideRow row) =>
        row.Channel.Matched is { ProgramTitle.Length: > 0, ProgramStartAt: { } start, ProgramEndAt: { } end } && end > Now
        && !(start <= Now && row.CellAt(start)?.Program?.StartAt == start);

    private GuideMatch MatchOf(GuideRow row)
    {
        var match = row.Channel.Matched!;
        return new GuideMatch(TvChannelLook.Of(row.Channel, _host.Server), match.ProgramTitle!, TvText.UpcomingTime(match.ProgramStartAt!.Value, Now, _host.Zone),
            match.ProgramStartAt.Value);
    }

    private sealed record Chosen(GuideRow Row, GuideCell Cell);

    /// <param name="Seen">The row and the cell as they were last read.</param>
    private sealed record Picked(string ChannelId, string CellKey, DateTimeOffset At, bool WasOnAir, Chosen Seen);

    /// <summary>A program to pick once its time is read.</summary>
    /// <param name="Filter">The list it was asked for in; null for whichever shows.</param>
    private sealed record Awaited(string ChannelId, DateTimeOffset At, TvFilter? Filter);
}
