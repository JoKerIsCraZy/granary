using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels;

/// <summary>A title <see cref="LibraryGridViewModel.Remove"/> took out of a grid: where it was, and in which listing.</summary>
public sealed class GridRemoval
{
    internal GridRemoval(MediaCard card, int index, object run)
    {
        Card = card;
        Index = index;
        Run = run;
    }

    public MediaCard Card { get; }

    internal int Index { get; }

    internal object Run { get; }
}
