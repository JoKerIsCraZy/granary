using Granary.Core.Overlays;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls;

// The watch status in the artwork's top right corner, as the web's WatchStatusBadge: the check of a watched title, on a poster
// and a wide card, or on a poster the episodes a started series or season has left, and those of one not started when the profile asks for them
// (docs/ui-design.md).
public sealed partial class MediaCardView
{
    // The check's share of its disc, as the web's.
    private const double CheckShare = 0.7;
    // The count's side padding, in its font size.
    private const double CountPadding = 0.4;

    private static readonly UISettings TextSettings = new();

    // Windows' text size, which the status follows itself, to a limit.
    private static double TextScale => TextSettings.TextScaleFactor;

    // Raised off the UI thread while the card is on screen.
    private void OnTextScaleChanged(UISettings sender, object args) => DispatcherQueue.TryEnqueue(PlaceBadges);

    private enum WatchStatus
    {
        None,
        Watched,
        EpisodesLeft,
    }

    private void ShowWatchStatus(MediaCard? card, MediaCardState state)
    {
        // The count stands in the check's place until the series or season is watched; a mark from a card takes the title's
        // count away for the session (MediaCardActions.EpisodesLeft).
        int left = card is null ? 0 : _actions.EpisodesLeft(card, state, _unstarted.IsOn) ?? 0;
        var status = card?.ShowsWatchedMark == true && state.IsWatched ? WatchStatus.Watched
            : left > 0 ? WatchStatus.EpisodesLeft
            : WatchStatus.None;
        if (status == WatchStatus.Watched && WatchedMark is null)
        {
            FindName(nameof(WatchedMark));
            AutomationProperties.SetName(WatchedMark, AppText.Get("web.item.card.watched"));
        }
        if (status == WatchStatus.EpisodesLeft && LeftMark is null)
        {
            FindName(nameof(LeftMark));
        }
        if (status != _watchStatus)
        {
            _watchStatus = status;
            WatchedMark?.Visibility = Visible(status == WatchStatus.Watched);
            LeftMark?.Visibility = Visible(status == WatchStatus.EpisodesLeft);
        }
        if (status == WatchStatus.EpisodesLeft && left != _episodesLeft)
        {
            string count = AppText.Number(left);
            LeftText!.Text = count;
            AutomationProperties.SetName(LeftMark, AppText.Get("web.common.overlays.episodesLeft", ("count", left), ("count_text", count)));
        }
        _episodesLeft = left;
    }

    // The profile turned the counts on shows not started on or off: only their posters change.
    private void OnUnstartedCountsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UnstartedCountSetting.IsOn))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (Card?.UnstartedEpisodes is not null)
                {
                    ShowState();
                }
            });
        }
    }

    // Sizes the status for artwork of this inner width; returns the space it takes in the corner, its insets included, and
    // nothing without one.
    private Size PlaceWatchStatus(double width)
    {
        if (_watchStatus == WatchStatus.None)
        {
            return new Size(0, 0);
        }
        double height = Art.Height - Art.BorderThickness.Top - Art.BorderThickness.Bottom;
        var look = WatchStatusLook.Of(width, height, _landscape, TextScale);
        var margin = new Thickness(0, look.Inset, look.Inset, 0);
        if (_watchStatus == WatchStatus.Watched)
        {
            WatchedMark!.Margin = margin;
            WatchedMark.Width = WatchedMark.Height = look.CheckDiameter;
            WatchedMark.CornerRadius = new CornerRadius(look.CheckDiameter / 2);
            WatchedCheck!.Width = WatchedCheck.Height = look.CheckDiameter * CheckShare;
            return new Size(look.CheckDiameter + look.Inset, look.CheckDiameter + look.Inset);
        }
        LeftMark!.Margin = margin;
        LeftMark.Height = LeftMark.MinWidth = look.CountHeight;
        LeftMark.CornerRadius = new CornerRadius(look.CountHeight / 2);
        LeftMark.Padding = new Thickness(look.FontSize * CountPadding, 0, look.FontSize * CountPadding, 0);
        LeftText!.FontSize = look.FontSize;
        // As wide as its number, which the badges beside it leave free.
        LeftMark.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(LeftMark.DesiredSize.Width, look.CountHeight + look.Inset);
    }
}
