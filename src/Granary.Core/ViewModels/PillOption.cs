using Granary.Core.Texts;

namespace Granary.Core.ViewModels;

/// <summary>A pill of the web's <c>PillSwitcher</c>: "Movies 14".</summary>
/// <param name="Value">Unique among the options.</param>
/// <param name="Count">How many things the pill holds, shown quietly after its label; null when that isn't known.</param>
/// <param name="IsSeparated">A thin divider stands before it.</param>
public sealed record PillOption(string Value, string Label, int? Count = null, bool IsSeparated = false)
{
    public string CountText => Count is { } count ? AppText.Number(count) : "";

    /// <summary>What a screen reader hears.</summary>
    public string Name => Count is null ? Label : $"{Label} {CountText}";
}
