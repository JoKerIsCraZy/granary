namespace Granary.Core.Navigation;

/// <summary>The room a minimized player leaves for the page and the window's update notice.</summary>
public readonly record struct PlayerDockLayout(bool IsDocked)
{
    public const double Height = 100;
    public const double Inset = 8;
    public const double UpdateInset = 24;

    /// <summary>The page leaves one inset above and one below the bar.</summary>
    public double Reserved => IsDocked ? Height + (2 * Inset) : 0;

    /// <summary>The notice keeps its usual distance from the bottom of the usable page.</summary>
    public double UpdateBottom => Reserved + UpdateInset;
}
