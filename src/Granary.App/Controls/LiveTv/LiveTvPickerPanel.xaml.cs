using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Controls.LiveTv;

/// <summary>The content of the picker's dialog (<see cref="LiveTvDialogs"/>), and of the player's channel list while a group is picked.</summary>
public sealed partial class LiveTvPickerPanel : UserControl
{
    private const double RowHeight = 44;
    private const double MostHeight = 440;

    private readonly Action _done;

    /// <param name="done">Closes the dialog: something was picked.</param>
    /// <param name="isOverPicture">It stands in the player: in its colors, and as tall as its place.</param>
    public LiveTvPickerPanel(LiveTvPickerViewModel viewModel, Action done, bool isOverPicture = false)
    {
        ViewModel = viewModel;
        _done = done;
        QuietInk = (Brush)Application.Current.Resources[isOverPicture ? "SiloHudAshBrush" : "SiloMutedBrush"];
        InitializeComponent();
        Choices.ItemTemplate = (DataTemplate)Resources[isOverPicture ? "PictureRow" : "PageRow"];
        if (isOverPicture)
        {
            ChoicesRow.Height = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            // In the player, the box has the colors of the channel list around it.
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///Themes/SiloField.xaml") });
            // The dialog keeps its height while typing narrows the list.
            Choices.Height = Math.Min(MostHeight, viewModel.Entries.Count * RowHeight);
        }
        Loaded += (_, _) =>
        {
            Box.Focus(FocusState.Programmatic);
            if (viewModel.First is { } chosen)
            {
                Choices.ScrollIntoView(chosen);
            }
        };
    }

    public LiveTvPickerViewModel ViewModel { get; }

    public Brush QuietInk { get; }

    /// <summary>Focus to the box, on the way down from what stands above.</summary>
    public void FocusBox() => Box.Focus(FocusState.Keyboard);

    private void OnTyped(object sender, TextChangedEventArgs e) => ViewModel.Typed = Box.Text;

    private void OnChoiceClick(object sender, ItemClickEventArgs e) => Pick(e.ClickedItem as LiveTvPickerEntry);

    private void Pick(LiveTvPickerEntry? entry)
    {
        if (ViewModel.Choose(entry))
        {
            _done();
        }
    }

    // Enter picks the first match, down goes into the list.
    private void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            Pick(ViewModel.First);
        }
        else if (e.Key == VirtualKey.Down)
        {
            e.Handled = true;
            FocusRow(ViewModel.First ?? ViewModel.Entries[0]);
        }
    }

    // Up from the first row goes back to the box.
    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Up && e.OriginalSource is ListViewItem row && Choices.IndexFromContainer(row) == 0)
        {
            e.Handled = true;
            Box.Focus(FocusState.Keyboard);
        }
    }

    private void FocusRow(LiveTvPickerEntry entry)
    {
        Choices.ScrollIntoView(entry);
        Choices.UpdateLayout();
        (Choices.ContainerFromItem(entry) as ListViewItem)?.Focus(FocusState.Keyboard);
    }

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is LiveTvPickerEntry entry && !args.InRecycleQueue)
        {
            args.ItemContainer.IsEnabled = entry.IsChoice;
            AutomationProperties.SetName(args.ItemContainer, entry.Label);
            AutomationProperties.SetItemStatus(args.ItemContainer, SettingsSwatches.Status(entry.IsChosen));
        }
    }
}
