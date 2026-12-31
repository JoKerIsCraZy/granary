using Granary.App.Controls;
using Granary.Core.Api.Home;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Settings;

public sealed partial class HomeScreenSettingsView
{
    private const int SelectionLimit = 100;
    private HomeSection[] Selected() => ViewModel.Rows.Where(row => _selection.Contains(row.Id)).ToArray();

    private void DrawSelection()
    {
        Bulk.Children.Clear();
        Bulk.Visibility = Show(_select);
        if (!_select)
        {
            return;
        }
        var selected = Selected();
        Bulk.Children.Add(Text(AppText.Get("web.catalog.page.selectedCount", "count", selected.Length), bold: true));
        bool all = selected.Length == Math.Min(ViewModel.Rows.Count, SelectionLimit);
        Bulk.Children.Add(ButtonFor(AppText.Get(all ? "web.catalog.page.clearSelection" : "web.catalog.page.selectLoaded"), () =>
        {
            _selection.Clear();
            if (!all)
            {
                _selection.UnionWith(ViewModel.Rows.Take(SelectionLimit).Select(row => row.Id));
            }
            Draw();
            return Task.CompletedTask;
        }));
        Bulk.Children.Add(ButtonFor(Rows("select.turnOn"), () => ToggleSelectedAsync(true), enabled: selected.Any(r => r.Hidden)));
        Bulk.Children.Add(ButtonFor(Rows("select.turnOff"), () => ToggleSelectedAsync(false), enabled: selected.Any(r => !r.Hidden)));
        var remove = ButtonFor(Rows("select.delete"), () => RemoveAsync(selected), enabled: selected.Length != 0 && selected.All(r => r.Editable));
        remove.Foreground = BrushFor("SiloDestructiveBrush");
        Bulk.Children.Add(remove);
        Bulk.Children.Add(ButtonFor(AppText.Get("common.done"), () =>
        {
            Done();
            return Task.CompletedTask;
        }, "AdminGhostButtonStyle"));
    }

    private void Done()
    {
        _selection.Clear();
        _select = false;
        _lifted = null;
        Draw();
    }

    private async Task ToggleSelectedAsync(bool show)
    {
        int visit = _visit;
        await ViewModel.ToggleAsync(Selected(), show);
        if (visit == _visit && !ViewModel.IsError)
        {
            Done();
        }
    }

    private async Task RemoveAsync(HomeSection[] targets)
    {
        if (targets.Length == 0 || targets.Any(t => !t.Editable))
        {
            return;
        }
        int visit = _visit;
        int count = targets.Length;
        var row = targets[0];
        string title = count == 1
            ? Rows("profilePage.removeTitle", ("row", row.DisplayTitle), ("page_kind", PageKind), ("page", PageLabel))
            : Rows("deleteMany.title", ("count", count));
        string explanation = count == 1
            ? Rows(row.IsCustom ? "profilePage.removeDescriptionOwn" : "profilePage.removeDescription",
                ("page_kind", PageKind), ("page", PageLabel))
            : Rows("deleteMany.description", ("count", count), ("page", PageLabel));
        var body = Stack(Text(explanation, 14));
        if (count > 1)
        {
            foreach (var target in targets)
            {
                body.Children.Add(Text("• " + target.DisplayTitle));
            }
        }
        body.Children.Add(Text(Rows("remove.onlyThisProfile"), muted: true));
        if (await DialogAsync(title, body, count == 1 ? Rows("remove.confirm") : Rows("deleteMany.confirm", ("count", count)), destructive: true) && visit == _visit)
        {
            await ViewModel.RemoveAsync(targets);
            if (visit == _visit && !ViewModel.IsError)
            {
                Done();
            }
        }
    }

    private async Task ResetAsync()
    {
        int visit = _visit;
        var body = Stack(Text(Rows("profilePage.resetDescription", ("page_kind", PageKind), ("page", PageLabel)), 14),
            Text(Rows("reset.hidden")), Text(Rows("reset.changed")));
        var added = ViewModel.Rows.Where(r => r.IsCustom).Select(r => r.DisplayTitle).ToArray();
        if (added.Length > 0)
        {
            body.Children.Add(Text(Rows("reset.added", ("rows", string.Join(", ", added)))));
        }
        body.Children.Add(Text(Rows("reset.otherPages"), muted: true));
        if (await DialogAsync(Rows("profilePage.resetTitle", ("page_kind", PageKind), ("page", PageLabel)), body,
            Rows("reset.confirm"), destructive: true) && visit == _visit)
        {
            await ViewModel.ResetAsync();
            if (visit == _visit && !ViewModel.IsError)
            {
                Done();
            }
        }
    }
}
