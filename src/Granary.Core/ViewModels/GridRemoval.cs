using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels;

/// <summary>A title <see cref="LibraryGridViewModel.Remove"/> took out of a grid: where it was, and in which listing.</summary>
public sealed class GridRemoval
{
    private static long _removals;

    internal GridRemoval(MediaCard card, int index, object run)
    {
        Card = card;
        Index = index;
        Run = run;
        Order = Interlocked.Increment(ref _removals);
    }

    public MediaCard Card { get; }

    /// <summary>Where it goes back: its place when taken out, moved with the titles taken out or put back since.</summary>
    internal int Index { get; set; }

    /// <summary>Removals in the order they were made: of two at one place, the earlier one was before the later.</summary>
    internal long Order { get; }

    internal object Run { get; }
}
