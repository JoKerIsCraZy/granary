using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Granary.App.Controls.Companion;

/// <summary>The companion's "Ask". Question, answer and sources are text, never markup.</summary>
public sealed partial class AskView : UserControl
{
    private const double SendOff = 0.42;

    public AskView() => InitializeComponent();

    public AskViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    public Visibility Shows(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility Hides(string? text) => string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Has(IReadOnlyList<AskAnswerPiece>? answer) => answer is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public Visibility HasSources(IReadOnlyList<AskSourceRow>? sources) => sources is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsFacts(string? coverage, IReadOnlyList<AskAnswerPiece>? answer) =>
        string.IsNullOrEmpty(coverage) ? Has(answer) : Visibility.Visible;

    public Visibility ShowsSkipped(string? skipped, IReadOnlyList<AskAnswerPiece>? answer) =>
        string.IsNullOrEmpty(skipped) ? Visibility.Collapsed : Has(answer);

    public double SendOpacity(bool canSend) => canSend ? 1 : SendOff;

    private void OnSendClick(object sender, RoutedEventArgs e) => Send();

    private void Send()
    {
        if (ViewModel is { CanSend: true } ask)
        {
            ask.SendCommand.Execute(null);
        }
    }

    // Enter sends. Up and Down leave the box: a remote could not get past it otherwise.
    private void OnQuestionKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown)
            {
                Send();
            }
        }
        else if (e.Key is VirtualKey.Up or VirtualKey.Down)
        {
            e.Handled = true;
            CompanionPanel.MoveFocusFrom(this, e.Key == VirtualKey.Up ? FocusNavigationDirection.Up : FocusNavigationDirection.Down);
        }
    }

    private void OnQuestionFocusChanged(object sender, RoutedEventArgs e) =>
        FieldRing.Visibility = QuestionBox.FocusState == FocusState.Unfocused ? Visibility.Collapsed : Visibility.Visible;

    // The number's source lights up, comes into view and takes the focus.
    private void OnPinChosen(int number, FocusState focus)
    {
        if (ViewModel is not { } ask)
        {
            return;
        }
        ask.Light(number);
        if (ask.Sources.FirstOrDefault(s => s.Number == number) is { } source && SourceRows.ContainerFromItem(source) is { } row
            && FocusManager.FindFirstFocusableElement(row) is Control target)
        {
            target.Focus(focus == FocusState.Unfocused ? FocusState.Programmatic : focus);
            target.StartBringIntoView();
        }
    }
}
