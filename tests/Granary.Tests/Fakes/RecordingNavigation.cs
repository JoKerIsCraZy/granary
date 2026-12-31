using Granary.Core.Abstractions;

namespace Granary.Tests.Fakes;

/// <summary>Records navigation requests; <see cref="ResetTo"/> also clears the recorded history.</summary>
internal sealed class RecordingNavigation : INavigationService
{
    private readonly Stack<(AppRoute Route, object? Parameter)> _history = new();

    public List<(AppRoute Route, object? Parameter)> Navigations { get; } = [];

    /// <summary>Routes that were reached through <see cref="ResetTo"/>.</summary>
    public List<AppRoute> Resets { get; } = [];

    public AppRoute? Current { get; private set; }

    public long PlayerStarts { get; private set; }

    public bool CanGoBack => _history.Count > 0;

    public int BackCount { get; private set; }

    /// <summary>How often the player was taken away.</summary>
    public int PlayerLeaves { get; private set; }

    public void LeavePlayer() => PlayerLeaves++;

    public void NavigateTo(AppRoute route, object? parameter = null)
    {
        if (route == AppRoute.Player)
        {
            PlayerStarts++;
        }
        if (Current is { } current)
        {
            _history.Push((current, null));
        }
        Navigations.Add((route, parameter));
        Current = route;
    }

    /// <summary>The sections shown, as the sidebar shows them.</summary>
    public List<AppRoute> Sections { get; } = [];

    public void ShowSection(AppRoute route, object? parameter = null)
    {
        _history.Clear();
        Sections.Add(route);
        Navigations.Add((route, parameter));
        Current = route;
    }

    public void ResetTo(AppRoute route, object? parameter = null)
    {
        _history.Clear();
        Resets.Add(route);
        Navigations.Add((route, parameter));
        Current = route;
    }

    /// <summary>What the page shown was changed to in place, in order.</summary>
    public List<object?> Replacements { get; } = [];

    public void ReplaceParameter(object? parameter) => Replacements.Add(parameter);

    public void GoBack()
    {
        BackCount++;
        if (_history.TryPop(out var previous))
        {
            Current = previous.Route;
        }
    }
}
