using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Text;

namespace Granary.App.Controls.LiveTv;

/// <summary>The content of the picker's dialog (<see cref="LiveTvDialogs"/>).</summary>
public sealed partial class LiveTvPickerPanel : UserControl
{
    private const double RowHeight = 44;
    private const double MostHeight = 440;

    private readonly Action _done;

    /// <param name="done">Closes the dialog: something was picked.</param>
    public LiveTvPickerPanel(LiveTvPickerViewModel viewModel, Action done)
    {
        ViewModel = viewModel;
        _done = done;
        InitializeComponent();
        // The dialog keeps its height while typing narrows the list.
        Choices.Height = Math.Min(MostHeight, viewModel.Entries.Count * RowHeight);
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

    // Static helpers because x:Bind function bindings in a template call them.
    public static string Upper(string text) => AppText.Upper(text);

    public static FontFamily Font(bool isChosen) => (FontFamily)Application.Current.Resources[isChosen ? "SiloFontSemiBold" : "SiloFontRegular"];

    public static FontWeight Weight(bool isChosen) => isChosen ? FontWeights.SemiBold : FontWeights.Normal;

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
