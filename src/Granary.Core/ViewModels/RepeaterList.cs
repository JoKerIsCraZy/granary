using System.Collections.ObjectModel;

namespace Granary.Core.ViewModels;

/// <summary>Changes to a list that a page shows with an <c>ItemsRepeater</c>.</summary>
internal static class RepeaterList
{
    /// <summary>
    /// Brings the item at <paramref name="from"/> to <paramref name="to"/> as a removal and an insertion. The repeater does
    /// not follow <see cref="ObservableCollection{T}.Move"/> with its indices, and loses a moved item that has the focus
    /// (AGENTS.md, "Reordering a repeater's list").
    /// </summary>
    public static void Reinsert<T>(this ObservableCollection<T> list, int from, int to)
    {
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }
}
