using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.LiveTv;

/// <summary>The content of the time zone's dialog (<see cref="LiveTvDialogs"/>).</summary>
public sealed partial class LiveTvTimeZonePanel : UserControl
{
    public LiveTvTimeZonePanel(LiveTvTimeZoneViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ZoneBox.Text = viewModel.ZoneLabel;
    }

    public LiveTvTimeZoneViewModel ViewModel { get; }

    public bool? Checked(bool value) => value;

    public void SetFollowsDevice(bool? value)
    {
        if (value == true)
        {
            ViewModel.FollowsDevice = true;
        }
    }

    public void SetNamesZone(bool? value)
    {
        if (value == true)
        {
            ViewModel.NamesZone = true;
        }
    }

    // Every zone is offered until something is typed, as the web's select opens with the whole list.
    private void OnZoneFocused(object sender, RoutedEventArgs e)
    {
        ViewModel.Find("");
        ZoneBox.IsSuggestionListOpen = true;
    }

    // Words that picked nothing do not stay: the box says the zone that counts.
    private void OnZoneLeft(object sender, RoutedEventArgs e) => ZoneBox.Text = ViewModel.ZoneLabel;

    private void OnZoneTyped(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ViewModel.Find(sender.Text);
        }
    }

    private void OnZoneChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is LiveTvZoneChoice choice)
        {
            ViewModel.Choose(choice);
        }
    }

    // Enter without a pick from the list takes the first match of what was typed.
    private void OnZoneSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is null && args.QueryText != ViewModel.ZoneLabel && ViewModel.Matches is [{ } first, ..])
        {
            ViewModel.Choose(first);
            sender.Text = ViewModel.ZoneLabel;
        }
    }
}
