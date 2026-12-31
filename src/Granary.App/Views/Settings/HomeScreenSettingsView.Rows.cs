using Windows.ApplicationModel.DataTransfer;
using Windows.System;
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
    private static Border Chip(string label, bool amber = false)
    {
        var text = Text(label, 12, muted: !amber, bold: true);
        if (amber)
        {
            text.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 245, 182, 65));
        }
        return new Border
        {
            Child = text, Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(15),
            Background = amber ? new SolidColorBrush(Windows.UI.Color.FromArgb(38, 245, 182, 65)) : BrushFor("SiloSurfaceRaisedBrush"),
        };
    }

    private Border Row(HomeSection row, int index)
    {
        string title = row.DisplayTitle;
        var headline = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 5 };
        headline.Children.Add(Text(title, 14, bold: true));
        if (row.Featured)
        {
            headline.Children.Add(Chip("★ " + Rows("line.heroBanner"), true));
        }
        headline.Children.Add(Chip(Rows(row.IsCustom ? "line.yours" : "line.server")));
        string detail = row.ItemLimit > 0 && row.SectionType != "collection_posters"
            ? Rows("sections.kindAndLimit", ("kind", Kind(row.SectionType)), ("item_count", row.ItemLimit),
                ("items", AppText.Number(row.ItemLimit)))
            : Kind(row.SectionType);
        var labels = Stack(headline, Text(detail, 12, muted: true));
        labels.Spacing = 4;
        if (!row.Available)
        {
            labels.Children.Add(Text(AppText.Get("web.home.addRow.collections.unavailable"), 12, muted: true));
        }
        else if (row.HasRename)
        {
            labels.Children.Add(Text(Rows("describe.renamedFrom", ("name", row.OriginalTitle)), 12, muted: true));
        }
        if (row.Hidden)
        {
            labels.Opacity = 0.66;
        }
        var icon = Tile(row.SectionType);
        icon.Visibility = Show(!_narrow);
        Grid content;
        if (_select)
        {
            var check = new CheckBox { IsChecked = _selection.Contains(row.Id), MinWidth = 24, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(check, title);
            check.Click += (_, _) =>
            {
                if (check.IsChecked == true && _selection.Count < SelectionLimit)
                {
                    _selection.Add(row.Id);
                }
                else
                {
                    _selection.Remove(row.Id);
                }
                check.IsChecked = _selection.Contains(row.Id);
                DrawSelection();
            };
            content = Columns((0, check), (0, icon), (1, labels));
        }
        else
        {
            var grip = HandleFor(row, index);
            var toggle = Switch(Rows("describe.switchProfile", ("row", title), ("page", PageLabel), ("page_kind", PageKind)), !row.Hidden);
            toggle.Toggled += async (_, _) =>
            {
                if (!_drawing && ViewModel.CanEdit && toggle.IsLoaded)
                {
                    _focusKey = "toggle:" + row.Id;
                    await ViewModel.ToggleAsync([row], toggle.IsOn);
                }
            };
            var more = SymbolButton("\uE712", Rows("page.rowMenu", ("row", title)), () => Task.CompletedTask);
            more.Flyout = RowMenu(row, index);
            _focus["toggle:" + row.Id] = toggle;
            _focus["menu:" + row.Id] = more;
            content = Columns((0, grip), (0, icon), (1, labels), (0, toggle), (0, more));
        }
        var body = new Border
        {
            Child = content, CornerRadius = new CornerRadius(20), Padding = new Thickness(_narrow ? 3 : 8, 12, 10, 12),
            Background = _lifted == row.Id ? BrushFor("SiloSurfaceRaisedBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            AllowDrop = !_select,
        };
        body.DragOver += (_, args) =>
        {
            if (_drag is not null && args.DataView.Contains("Granary.HomeRow"))
            {
                args.AcceptedOperation = DataPackageOperation.Move;
                args.Handled = true;
            }
        };
        body.Drop += async (_, args) =>
        {
            if (_drag is { } source && args.DataView.Contains("Granary.HomeRow"))
            {
                args.Handled = true;
                _drag = null;
                await MoveAsync(source, index);
            }
        };
        return body;
    }

    private Button HandleFor(HomeSection row, int index)
    {
        var handle = SymbolButton("\uE700", Rows("sections.drag", ("section", row.DisplayTitle)), () =>
        {
            _lifted = _lifted == row.Id ? null : row.Id;
            _focusKey = "move:" + row.Id;
            Draw();
            return Task.CompletedTask;
        });
        handle.CanDrag = true;
        handle.DragStarting += (_, args) =>
        {
            if (!ViewModel.CanEdit)
            {
                args.Cancel = true;
                return;
            }
            _drag = row;
            args.Data.RequestedOperation = DataPackageOperation.Move;
            args.Data.SetData("Granary.HomeRow", "row");
        };
        handle.DropCompleted += (_, _) => _drag = null;
        handle.PreviewKeyDown += async (_, args) =>
        {
            if (_lifted != row.Id)
            {
                return;
            }
            if (args.Key == VirtualKey.Escape)
            {
                args.Handled = true;
                _lifted = null;
                _focusKey = "move:" + row.Id;
                Draw();
            }
            else if (args.Key is VirtualKey.Up or VirtualKey.Down)
            {
                args.Handled = true;
                await MoveAsync(row, index + (args.Key == VirtualKey.Up ? -1 : 1));
            }
        };
        _focus["move:" + row.Id] = handle;
        return handle;
    }

    private async Task MoveAsync(HomeSection row, int index)
    {
        if (ViewModel.CanEdit && index >= 0 && index < ViewModel.Rows.Count && ViewModel.Rows[index] != row)
        {
            _focusKey = "move:" + row.Id;
            await ViewModel.MoveAsync(row, index);
        }
    }

    private MenuFlyout RowMenu(HomeSection row, int index)
    {
        var menu = new MenuFlyout();
        if (row.Editable)
        {
            Menu(menu, Settings("editRow"), () => EditAsync(row, null));
        }
        if (!row.IsLive)
        {
            Menu(menu, Form("livePreview"), () => PreviewAsync(row));
        }
        if (row.CanBeHero)
        {
            Menu(menu, Settings(row.Featured ? "stopHero" : "useHero"), () => ReturningAsync(row, () => ViewModel.HeroAsync(row)));
        }
        if (row.HasRename)
        {
            Menu(menu, Settings("useOriginalName"), () => ReturningAsync(row, () => ViewModel.RestoreTitleAsync(row)));
        }
        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
        }
        Menu(menu, Rows("page.moveToTop"), () => MoveAsync(row, 0), index > 0);
        Menu(menu, AppText.Get("web.settings.interface.moveUp", "label", row.DisplayTitle), () => MoveAsync(row, index - 1), index > 0);
        Menu(menu, AppText.Get("web.settings.interface.moveDown", "label", row.DisplayTitle), () => MoveAsync(row, index + 1), index < ViewModel.Rows.Count - 1);
        Menu(menu, Rows("page.moveToBottom"), () => MoveAsync(row, ViewModel.Rows.Count - 1), index < ViewModel.Rows.Count - 1);
        if (row.Editable)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            string name = PageKind == "home" ? PageLabel : Rows("describe.pageNameLibrary", ("label", PageLabel));
            Menu(menu, row.IsCustom ? Settings("deleteRow") : Settings("removeFromPage", ("page", name)),
                () => RemoveAsync([row]), destructive: true);
        }
        return menu;
    }

    private async Task ReturningAsync(HomeSection row, Func<Task> command)
    {
        _focusKey = "menu:" + row.Id;
        await command();
    }
}
