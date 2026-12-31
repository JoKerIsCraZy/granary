using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// What a channel's card or row offers on a right click and with a remote's Menu key: its small buttons, which the arrow keys
/// pass over, so that they move from channel to channel.
/// </summary>
internal static class OnNowMenu
{
    public static bool Show(FrameworkElement owner, OnNowCardViewModel? card, FlyoutShowOptions options)
    {
        if (card is null)
        {
            return false;
        }
        var menu = new MenuFlyout();
        menu.Items.Add(new MenuFlyoutItem
        {
            Text = card.WatchLabel, Icon = new FontIcon { Glyph = card.Text.Plays ? "\uF5B0" : "\uE823" }, Command = card.WatchCommand,
        });
        if (card.Text.HasMatch)
        {
            menu.Items.Add(new MenuFlyoutItem
            {
                Text = card.Text.MatchLabel, Icon = new HudIcon { Shape = "CalendarClock", Size = 16 }, Command = card.ShowMatchCommand,
            });
        }
        if (card.Text.HasProgram)
        {
            menu.Items.Add(new MenuFlyoutItem
            {
                Text = AppText.Get("web.tv.onNow.details"), Icon = new FontIcon { Glyph = "\uE946" }, Command = card.ShowDetailsCommand,
            });
        }
        menu.Items.Add(new MenuFlyoutItem
        {
            Text = card.FavoriteLabel, Icon = new FontIcon { Glyph = StarGlyph(card.IsFavorite) }, Command = card.ToggleFavoriteCommand,
        });
        menu.ShowAt(owner, options);
        return true;
    }

    public static void Show(FrameworkElement owner, OnNowCardViewModel? card, ContextRequestedEventArgs args)
    {
        var options = new FlyoutShowOptions();
        if (args.TryGetPosition(owner, out var point))
        {
            options.Position = point;
        }
        args.Handled = Show(owner, card, options);
    }

    /// <summary>Watches a card's channel; false without one.</summary>
    public static bool Watch(OnNowCardViewModel? card)
    {
        card?.WatchCommand.Execute(null);
        return card is not null;
    }

    /// <summary>The star: filled for a favorite.</summary>
    public static string StarGlyph(bool isFavorite) => isFavorite ? "\uE735" : "\uE734";
}
