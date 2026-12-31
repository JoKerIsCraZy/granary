using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.LiveTv.Guide;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>A time the guide offers to jump to: an hour later today, or tomorrow.</summary>
public sealed partial class GuideJump : ObservableObject
{
    /// <summary>"9:00 PM", or "Tomorrow".</summary>
    [ObservableProperty]
    public partial string Text { get; internal set; } = "";

    [ObservableProperty]
    public partial bool IsTomorrow { get; internal set; }

    /// <summary>The guide is where this one led.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; internal set; }

    /// <summary>Where the guide goes.</summary>
    public DateTimeOffset Start { get; internal set; }
}

/// <summary>Where in time the guide is, as its chips say it.</summary>
internal enum GuideWay
{
    /// <summary>It stays with the clock.</summary>
    Now,

    /// <summary>At a time the viewer jumped to.</summary>
    Jump,

    /// <summary>Wherever they scrolled.</summary>
    Free,
}

// The guide's time: Now and the jumps, the arrows, the day it is on, and staying with the clock.
public sealed partial class GuideViewModel
{
    // A scroll this small does not stop the guide following now, and one that ends this close to where Now would put it takes it up
    // again.
    private static readonly TimeSpan FollowTolerance = TimeSpan.FromMinutes(15);

    // The grid arrives at a jump's instant to within a pixel or two.
    private static readonly TimeSpan Arrived = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan LaterJump = TimeSpan.FromHours(2);

    // Two days ahead: the day the clocks go back is 25 hours long.
    private static readonly TimeSpan JumpsWithin = TimeSpan.FromDays(2);

    private GuideWay _way;
    // The left edge when following began, or the time jumped to; null until the grid says.
    private DateTimeOffset? _wayFrom;
    // Now was on screen when the grid last said what it shows.
    private bool _isNowInView = true;

    /// <summary>The guide stays with the clock: the "Now" chip is the one in use.</summary>
    [ObservableProperty]
    public partial bool FollowsNow { get; private set; } = true;

    /// <summary>The next hour, two hours after it and tomorrow, in the order of their times.</summary>
    public ObservableCollection<GuideJump> Jumps { get; } = [];

    /// <summary>"9:00 PM" while the guide is where a jump of today led: the clock menu of a narrow window names it.</summary>
    [ObservableProperty]
    public partial string JumpedText { get; private set; } = "";

    /// <summary>"Thursday, December 31": the day the guide is on, or that it is being read.</summary>
    [ObservableProperty]
    public partial string DayText { get; private set; } = "";

    /// <summary>"Thu, Dec 31", for a narrow or a low window.</summary>
    [ObservableProperty]
    public partial string ShortDayText { get; private set; } = "";

    /// <summary>The arrows stop where the schedule does.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EarlierCommand))]
    public partial bool CanGoEarlier { get; private set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaterCommand))]
    public partial bool CanGoLater { get; private set; } = true;

    void IGuideGridHost.OnViewed(GuideSpan view)
    {
        _isNowInView = view.Holds(Now);
        NoteWay(view.From);
        CanGoEarlier = GuideTimes.StepStart(view.From) > _frame.Min;
        CanGoLater = GuideTimes.StepStart(view.To) < _frame.Max;
        ShowJumped();
        ShowDay();
    }

    /// <summary>Back to what is on now, and on with the clock.</summary>
    [RelayCommand]
    private void GoToNow() => JumpTo(null);

    [RelayCommand]
    private void Jump(GuideJump jump) => JumpTo(jump.Start);

    /// <summary>Three hours back.</summary>
    [RelayCommand(CanExecute = nameof(CanGoEarlier))]
    private void Earlier() => JumpTo(Grid.View.From - GuideTimes.Shift);

    [RelayCommand(CanExecute = nameof(CanGoLater))]
    private void Later() => JumpTo(Grid.View.From + GuideTimes.Shift);

    // Going to a time by its button also picks what is on then, unlike scrolling past a program to compare it with others.
    private void JumpTo(DateTimeOffset? to)
    {
        var at = GoTo(to);
        if ((RowOf(_selected?.Row.Channel.Id) ?? _sheet?.RowsRead().FirstOrDefault()) is { } row)
        {
            Await(new Awaited(row.Channel.Id, at, _filter));
            Grid.Reveal(row.Channel.Id);
        }
        Choose();
    }

    // Sends the grid to a time, or to now, and says which time to pick there.
    private DateTimeOffset GoTo(DateTimeOffset? to)
    {
        var last = _frame.Max - Grid.View.Length;
        DateTimeOffset? from = to is { } wanted ? wanted < _frame.Min ? _frame.Min : wanted > last ? last : wanted : null;
        (_way, _wayFrom) = (from is null ? GuideWay.Now : GuideWay.Jump, from);
        Grid.GoTo(from);
        // Already there, the grid says nothing.
        _wayFrom ??= Grid.View.From;
        _isNowInView = Grid.View.Holds(Now);
        ShowJumped();
        ShowDay();
        return from ?? Now;
    }

    private void NoteWay(DateTimeOffset from)
    {
        if (_way == GuideWay.Now)
        {
            // The first word from the grid after it was sent to now.
            _wayFrom ??= from;
            if ((from - _wayFrom.Value).Duration() <= FollowTolerance)
            {
                return;
            }
        }
        else if (_way == GuideWay.Jump && (from - _wayFrom!.Value).Duration() <= Arrived)
        {
            return;
        }
        // Scrolled by hand. Back where Now would put the grid it follows the clock again; anywhere else it is left where it is.
        bool isBack = (from - (Now - GuideGridViewModel.NowLead)).Duration() <= FollowTolerance;
        (_way, _wayFrom) = (isBack ? GuideWay.Now : GuideWay.Free, isBack ? from : null);
    }

    // Left open while it follows now, the guide stays with the clock: when now runs off the right edge (hours later, or after the PC
    // slept) it goes back to it. A viewer who scrolled away is not moved, also while now is still on screen.
    private void FollowNow()
    {
        if (_way == GuideWay.Now && _isNowInView && Grid.IsMeasured && Now >= Grid.View.To)
        {
            GoTo(null);
        }
    }

    private void ShowJumps()
    {
        var hour = _host.Zone.NextHour(Now);
        var jumps = new List<(DateTimeOffset Start, string Text, bool IsTomorrow)>
        {
            (StartOf(hour), _host.Zone.Time(hour), false),
            (StartOf(hour + LaterJump), _host.Zone.Time(hour + LaterJump), false),
        };
        if (_host.Zone.NextDay(Now, Now + JumpsWithin) is { } day)
        {
            // Late in the evening a later hour is tomorrow's first: it is offered once, as Tomorrow.
            var tomorrow = StartOf(day);
            jumps.RemoveAll(jump => jump.Start == tomorrow);
            jumps.Add((tomorrow, AppText.Get("web.tv.guide.tomorrow"), true));
        }
        jumps.Sort((a, b) => a.Start.CompareTo(b.Start));
        // The chips stay: the one with the focus keeps it as the hours go by.
        while (Jumps.Count > jumps.Count)
        {
            Jumps.RemoveAt(Jumps.Count - 1);
        }
        for (int at = 0; at < jumps.Count; at++)
        {
            if (at == Jumps.Count)
            {
                Jumps.Add(new GuideJump());
            }
            (Jumps[at].Start, Jumps[at].Text, Jumps[at].IsTomorrow) = jumps[at];
        }
        ShowJumped();
    }

    private void ShowJumped()
    {
        FollowsNow = _way == GuideWay.Now;
        foreach (var jump in Jumps)
        {
            jump.IsActive = _way == GuideWay.Jump && _wayFrom == jump.Start;
        }
        JumpedText = _way == GuideWay.Jump && !Jumps.Any(jump => jump is { IsActive: true, IsTomorrow: true }) ? _host.Zone.Time(_wayFrom!.Value) : "";
    }

    private DateTimeOffset StartOf(DateTimeOffset at) => GuideTimes.Clamp(GuideTimes.StepStart(at), Now);

    // Today while now is on screen (the grid opens a little before it, which just after midnight is still yesterday), after a jump
    // the day jumped to, else the day most of what is on screen is on.
    private void ShowDay()
    {
        if (State != LibraryLoadState.Ready)
        {
            DayText = ShortDayText = State == LibraryLoadState.Loading ? AppText.Get("web.tv.guide.loading") : "";
            return;
        }
        var view = Grid.View;
        var (from, to) = (GuideTimes.StepStart(view.From), GuideTimes.StepStart(view.To));
        bool hasNow = to <= from ? FollowsNow : Now >= from && Now < to + GuideTimes.Step;
        var at = hasNow || to <= from && _way != GuideWay.Jump ? Now : _way == GuideWay.Jump ? _wayFrom!.Value : from + ((to - from) / 2);
        DayText = _host.Zone.Day(at);
        ShortDayText = _host.Zone.Day(at, isShort: true);
    }
}
