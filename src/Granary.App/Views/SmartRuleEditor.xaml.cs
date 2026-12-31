using Granary.Core.Texts;
using Granary.Core.ViewModels.Collections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views;

/// <summary>Silo's sentence, library picker and rule groups. The owner supplies its own ordering and limit controls.</summary>
public sealed partial class SmartRuleEditor : UserControl
{
    public SmartRulesViewModel Rules { get; }
    public string EmptyText { get; }

    public SmartRuleEditor(SmartRulesViewModel rules, bool forRow)
    {
        Rules = rules;
        EmptyText = AppText.Get(forRow ? "web.home.addRow.rules.noRulesRow" : "web.home.addRow.rules.noRulesCollectionYet");
        InitializeComponent();
    }

    // The libraries the rules take: all of them, or the ones ticked.
    private void OnLibrariesMenuOpening(object? sender, object e)
    {
        LibrariesMenu.Items.Clear();
        var all = new ToggleMenuFlyoutItem { Text = AppText.Get("web.collections.copy.allMyLibraries"), IsChecked = Rules.Libraries.All(l => !l.IsPicked) };
        all.Click += (_, _) =>
        {
            foreach (var library in Rules.Libraries)
            {
                library.IsPicked = false;
            }
        };
        LibrariesMenu.Items.Add(all);
        if (Rules.Libraries.Count > 0)
        {
            LibrariesMenu.Items.Add(new MenuFlyoutSeparator());
        }
        foreach (var library in Rules.Libraries)
        {
            var item = new ToggleMenuFlyoutItem { Text = library.Name, IsChecked = library.IsPicked };
            item.Click += (_, _) => library.IsPicked = item.IsChecked;
            LibrariesMenu.Items.Add(item);
        }
    }

    // A facet or person rule suggests as the viewer types, and when it takes focus.
    private async void OnRuleTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            await SuggestAsync(sender);
        }
    }

    private async void OnRuleSuggestFocus(object sender, RoutedEventArgs e) => await SuggestAsync((AutoSuggestBox)sender);

    private async Task SuggestAsync(AutoSuggestBox box)
    {
        try
        {
            if (box.Tag is SmartRuleViewModel rule)
            {
                await Rules.SuggestAsync(rule);
                box.IsSuggestionListOpen = rule.Suggestions.Count > 0 && box.FocusState != FocusState.Unfocused;
            }
        }
        catch (Exception ex)
        {
            // async void callers: nothing may escape. A failed people search just suggests nothing.
            App.Services.GetRequiredService<ILogger<SmartRuleEditor>>().LogError(ex, "Could not read rule suggestions");
        }
    }
}
