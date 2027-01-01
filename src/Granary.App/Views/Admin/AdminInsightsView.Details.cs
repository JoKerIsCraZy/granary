using Granary.App.Controls;
using Granary.Core.Abstractions;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

public sealed partial class AdminInsightsView
{
    private void AddDetailActions(StackPanel content, InsightLink link, InsightDetailScope scope, string title)
    {
        if (scope.Description.Length > 0)
        {
            content.Children.Add(Label(scope.Description));
        }
        var actions = new WrapPanel { HorizontalSpacing = 16, VerticalSpacing = 8 };
        if (scope.ItemId is { Length: > 0 } itemId)
        {
            var item = ActionLink(AppText.Get("web.admin.history.detail.action.openMedia"), icon: "ExternalLink");
            item.Click += (_, _) =>
            {
                _detail?.Hide();
                App.Services.GetRequiredService<INavigationService>().NavigateTo(AppRoute.Item, itemId);
            };
            actions.Children.Add(item);
        }
        else if (link.UserId is { Length: > 0 } user)
        {
            if (scope.Profiles.Length > 1 || link.ProfileId is not null)
            {
                var profile = new ComboBox
                {
                    ItemsSource = new[] { Text("personDetail.allProfiles") }.Concat(scope.Profiles.Select(p => p.Label)).ToArray(),
                    SelectedIndex = Array.FindIndex(scope.Profiles, p => p.Id == link.ProfileId) + 1,
                    Style = (Style)Resources["InsightSelect"],
                };
                AutomationProperties.SetName(profile, Text("personDetail.profileLabel"));
                profile.SelectionChanged += async (_, _) =>
                {
                    if (profile.SelectedIndex is var index && index >= 0 && index <= scope.Profiles.Length && _detail is not null)
                    {
                        string? selected = index == 0 ? null : scope.Profiles[index - 1].Id;
                        string fallback = index == 0 ? _model.Users.FirstOrDefault(u => u.Id == user)?.Username ?? user : scope.Profiles[index - 1].Label;
                        // Even a return to the original profile supersedes an intervening read.
                        await OpenAsync(fallback, new(UserId: user, ProfileId: selected));
                    }
                };
                actions.Children.Add(profile);
            }
            var account = ActionLink(Text("personDetail.action.openAccount"), icon: "UserRound");
            account.Click += (_, _) => RequestUser(user);
            actions.Children.Add(account);
        }
        actions.Children.Add(HistoryLink(scope.History, Text("detail.action.history"), "History"));
        content.Children.Add(actions);
        if (scope.Person is { } person && link.TitleId is not null)
        {
            var scoped = new WrapPanel { HorizontalSpacing = 12 };
            var back = ActionLink(AppText.Get("common.back"));
            back.Click += async (_, _) => await OpenAsync(person, link with { TitleId = null, Person = null });
            scoped.Children.Add(back);
            scoped.Children.Add(Label(AppText.Get("web.admin.insights.titleDetail.scopedToPerson", ("name", person))));
            var everyone = ActionLink(Text("titleDetail.showEveryone"));
            everyone.Click += async (_, _) => await OpenAsync(title, new(TitleId: link.TitleId));
            scoped.Children.Add(everyone);
            content.Children.Add(scoped);
        }
    }
}
