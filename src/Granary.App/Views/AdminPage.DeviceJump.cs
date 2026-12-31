using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views;

public sealed partial class AdminPage
{
    // Devices advertises Silo's Ctrl+K shortcut. Build it from accessible pages of this installation.
    private void ShowAdminPages(FrameworkElement anchor)
    {
        var menu = new MenuFlyout();
        foreach (var item in Lists.SelectMany(list => list.Items.OfType<ListViewItem>()))
        {
            if (item.Tag is not string page || item.Visibility != Visibility.Visible)
            {
                continue;
            }
            var target = new MenuFlyoutItem { Text = AutomationProperties.GetName(item) };
            target.Click += (_, _) => Open(page);
            menu.Items.Add(target);
        }
        menu.ShowAt(anchor);
    }
}
