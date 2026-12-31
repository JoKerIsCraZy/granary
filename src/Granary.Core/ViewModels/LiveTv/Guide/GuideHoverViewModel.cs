using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.LiveTv.Watch;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>
/// When the card with the details of the program under the mouse comes and goes (the web's <c>components/tv/GuideHoverCard.tsx</c>).
/// It is for the mouse only: the keyboard and touch have the same details in the panel. Pressing or typing puts it away, and so does
/// moving the guide, until it rests again.
/// </summary>
public sealed partial class GuideHoverViewModel : ObservableObject
{
    /// <summary>How long the mouse rests on a cell's info mark before its card opens: it was gone to on purpose.</summary>
    internal static readonly TimeSpan OpenAfter = TimeSpan.FromMilliseconds(120);

    /// <summary>How long an open card stays when the mouse leaves its cell: time to reach the card, whose buttons can be pressed.</summary>
    internal static readonly TimeSpan LeaveAfter = TimeSpan.FromMilliseconds(250);

    /// <summary>How long after the guide has moved under a resting mouse its card opens again.</summary>
    internal static readonly TimeSpan SettleAfter = TimeSpan.FromMilliseconds(800);

    private readonly GuideViewModel _guide;
    private readonly WatchTimer _timer;
    private GuideSelection? _over;
    // Pressed: no card for it until the mouse has left it.
    private GuideSelection? _pressed;

    internal GuideHoverViewModel(GuideViewModel guide, TimeProvider time, IUiDispatcher dispatcher)
    {
        _guide = guide;
        _timer = new WatchTimer(time, dispatcher);
    }

    /// <summary>The card's details; null while it is away.</summary>
    [ObservableProperty]
    public partial GuideDetailsViewModel? Card { get; private set; }

    /// <summary>The cell the card is of.</summary>
    public GuideSelection? Of { get; private set; }

    /// <summary>The mouse is on the info mark of a cell, or on none.</summary>
    public void Over(GuideSelection? cell)
    {
        var before = _over;
        _over = cell;
        if (cell != _pressed)
        {
            _pressed = null;
        }
        if (cell is null)
        {
            if (Of is null)
            {
                _timer.Clear();
            }
            else if (before is not null)
            {
                Later(LeaveAfter);
            }
        }
        else if (cell == _pressed)
        {
            return;
        }
        else if (cell == Of)
        {
            // Back on the cell whose card is open.
            _timer.Clear();
        }
        else if (cell != before || !_timer.IsWaiting)
        {
            Later(Of is null ? OpenAfter : LeaveAfter);
        }
    }

    /// <summary>The mouse is in the card: it stays.</summary>
    public void Hold() => _timer.Clear();

    /// <summary>The mouse left the card.</summary>
    public void Leave()
    {
        _over = null;
        Later(LeaveAfter);
    }

    /// <summary>The guide moved under the mouse.</summary>
    public void Moved()
    {
        if (Of is not null)
        {
            Show(null);
        }
        if (_over is not null && _over != _pressed)
        {
            Later(SettleAfter);
        }
    }

    /// <summary>The viewer pressed something other than the card.</summary>
    public void Pressed()
    {
        _pressed = _over;
        Close();
    }

    public void Close() => Show(null);

    /// <summary>Counts on, and shows the program as the guide has it now; one that is gone from it takes its card along.</summary>
    internal void Tick()
    {
        if (Card is not { } card || Of is not { } cell)
        {
            return;
        }
        if (_guide.Find(cell) is not { } found)
        {
            Close();
            return;
        }
        card.Show(found.Row, found.Cell);
        card.Tick();
    }

    private void Later(TimeSpan delay) => _timer.Set(delay, () => Show(_over));

    private void Show(GuideSelection? cell)
    {
        _timer.Clear();
        var found = cell is null ? null : _guide.Find(cell);
        Of = found is null ? null : cell;
        var old = Card;
        Card = found is { } shown ? _guide.NewDetails(shown.Row, shown.Cell) : null;
        old?.Dispose();
    }
}
