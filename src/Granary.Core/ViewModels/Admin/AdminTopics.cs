using CommunityToolkit.Mvvm.ComponentModel;

namespace Granary.Core.ViewModels.Admin;

/// <summary>A heading in the admin sidebar that opens to list its pages (<see cref="AdminPages"/>). It opens no page itself.</summary>
public sealed partial class AdminTopic : ObservableObject
{
    internal AdminTopic(params string[] pages) => Pages = pages;

    public IReadOnlyList<string> Pages { get; }

    [ObservableProperty]
    public partial bool IsOpen { get; internal set; }

    /// <summary>The heading is pressed.</summary>
    public void Toggle() => IsOpen = !IsOpen;
}

/// <summary>
/// The admin sidebar's topics, as the web's (<c>lib/adminNavigation.ts</c>), where at least two of a topic's pages are in
/// Granary; a page alone stays an entry of its own. Which are open follows <c>hooks/useAdminNavTopics.ts</c>: the open page's
/// topic, and any other opened by hand until another part of the area opens. Each visit to the area starts with its own.
/// </summary>
public sealed class AdminTopics
{
    private string? _place;

    public AdminTopics() => All = [Logs, Users];

    public AdminTopic Logs { get; } = new(AdminPages.Logs, AdminPages.Diagnostics);

    public AdminTopic Users { get; } = new(AdminPages.Users, AdminPages.Devices);

    public IReadOnlyList<AdminTopic> All { get; }

    /// <summary>
    /// A page opens: its topic opens with it, also one folded by hand, so a link never opens a page the sidebar does not show.
    /// The others fold, unless the page before was in the same topic.
    /// </summary>
    public void Arrive(string page)
    {
        var own = All.FirstOrDefault(topic => topic.Pages.Contains(page));
        string place = own?.Pages[0] ?? page;
        if (place != _place)
        {
            _place = place;
            foreach (var topic in All.Where(topic => topic != own))
            {
                topic.IsOpen = false;
            }
        }
        own?.IsOpen = true;
    }
}
