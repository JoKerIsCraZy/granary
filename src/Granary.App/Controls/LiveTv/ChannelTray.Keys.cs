using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace Granary.App.Controls.LiveTv;

// The keys of the channel list, as the web's ChannelTray.tsx: the arrows, Page Up and Down, Home and End go along the rows, and
// digits, letters and Backspace type a channel's number or a search. A remote has no Tab, so here the arrows also go from the
// first row up to what is above it, and from the groups on to the search and the close button.
public sealed partial class ChannelTray
{
    // The focus is in the rows. It stays so while the rows under it are replaced, and the row that comes takes it.
    private bool _isInList;

    // The key pressed last in the list may write a character. A digit is taken as the key it is, so its character is not taken again;
    // nor is that of the digit that opened the list, whose key the list never saw.
    private bool _mayWrite;

    private void InitializeKeys()
    {
        GotFocus += (_, e) =>
        {
            var element = e.OriginalSource as DependencyObject;
            _isInList = element is not null && IsWithin(element, Scroller);
            if (!_isInList)
            {
                // The viewer went elsewhere, to the search box say: a row still to be made does not take the focus back.
                _focusPlace = null;
                if (element is not null && !IsWithin(element, MessageArea))
                {
                    ViewModel.List.LeaveFocus();
                }
            }
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>One step with an arrow key, or a game controller's pad; false when it is not the list's to make.</summary>
    public bool MoveFocus(FocusNavigationDirection way)
    {
        if (XamlRoot is not { } root || FocusManager.GetFocusedElement(root) is not DependencyObject focused || !IsWithin(focused, this))
        {
            return false;
        }
        if (FlowDirection == FlowDirection.RightToLeft)
        {
            way = way switch
            {
                FocusNavigationDirection.Left => FocusNavigationDirection.Right,
                FocusNavigationDirection.Right => FocusNavigationDirection.Left,
                _ => way,
            };
        }
        if (IsWithin(focused, Scroller))
        {
            MoveInList(way);
            return true;
        }
        if (IsWithin(focused, GroupGrid))
        {
            MoveInGroups(way, focused);
            return true;
        }
        if (IsWithin(focused, SearchArea))
        {
            if (way == FocusNavigationDirection.Up)
            {
                CloseButton.Focus(_focusState());
            }
            else if (way == FocusNavigationDirection.Down)
            {
                LeaveSearchDown();
            }
            return way is FocusNavigationDirection.Up or FocusNavigationDirection.Down;
        }
        if (IsWithin(focused, Header))
        {
            if (way == FocusNavigationDirection.Down)
            {
                SearchBox.Focus(_focusState());
            }
            return true;
        }
        if (way == FocusNavigationDirection.Up && IsWithin(focused, MessageArea))
        {
            FocusAboveList();
            return true;
        }
        if (way == FocusNavigationDirection.Up && focused is TextBox)
        {
            // The picker's box: back to what opened it.
            PickerChip.FocusFace(_focusState());
            return true;
        }
        return false;
    }

    /// <summary>A step back: the sources' groups close first, then the list.</summary>
    public void GoBack()
    {
        if (ViewModel.ClosePicker())
        {
            PickerChip.FocusFace(_focusState());
        }
        else
        {
            ViewModel.CloseCommand.Execute(null);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (HasModifier())
        {
            return;
        }
        if (BackKeys.IsBack(e.Key, XamlRoot, e.OriginalSource))
        {
            // A held key steps back once.
            e.Handled = true;
            if (e.Key == VirtualKey.Back && _isInList && ViewModel.TakeBack())
            {
                return;
            }
            if (!e.KeyStatus.WasKeyDown)
            {
                GoBack();
            }
            return;
        }
        var way = e.Key switch
        {
            VirtualKey.Up => FocusNavigationDirection.Up,
            VirtualKey.Down => FocusNavigationDirection.Down,
            VirtualKey.Left => FocusNavigationDirection.Left,
            VirtualKey.Right => FocusNavigationDirection.Right,
            _ => FocusNavigationDirection.None,
        };
        if (way != FocusNavigationDirection.None)
        {
            e.Handled = MoveFocus(way);
        }
        else if (e.Key is VirtualKey.Home or VirtualKey.End && IsWithin((DependencyObject)e.OriginalSource, GroupGrid))
        {
            e.Handled = true;
            ChooseGroup(e.Key == VirtualKey.Home ? 0 : int.MaxValue);
        }
    }

    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        _mayWrite = false;
        if (e.Handled || HasModifier())
        {
            return;
        }
        int page = Math.Max(1, (int)(Scroller.ActualHeight / RowHeight) - 1);
        switch (e.Key)
        {
            case VirtualKey.PageDown:
                ViewModel.Move(page);
                break;
            case VirtualKey.PageUp:
                ViewModel.Move(-page);
                break;
            case VirtualKey.Home:
                ViewModel.GoToEnd(isLast: false);
                break;
            case VirtualKey.End:
                ViewModel.GoToEnd(isLast: true);
                break;
            default:
                if (DigitOf(e.Key) is { } digit)
                {
                    ViewModel.Type(digit);
                    break;
                }
                _mayWrite = true;
                return;
        }
        e.Handled = true;
    }

    // Letters, and what a channel's number has between its digits.
    private void OnListCharacter(UIElement sender, CharacterReceivedRoutedEventArgs args)
    {
        if (_mayWrite)
        {
            args.Handled = ViewModel.Type(args.Character);
        }
    }

    /// <summary>The digit a key stands for, on either row of the keyboard; null for another key.</summary>
    internal static char? DigitOf(VirtualKey key) => key switch
    {
        >= VirtualKey.Number0 and <= VirtualKey.Number9 => (char)('0' + (key - VirtualKey.Number0)),
        >= VirtualKey.NumberPad0 and <= VirtualKey.NumberPad9 => (char)('0' + (key - VirtualKey.NumberPad0)),
        _ => null,
    };

    private void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            ViewModel.PickFirst();
        }
    }

    // A letter typed in the list started a search: the rest is typed in its box.
    private void OnSearchStarted(object? sender, EventArgs e)
    {
        SearchBox.Focus(FocusState.Keyboard);
        SearchBox.SelectionStart = SearchBox.Text.Length;
    }

    private void MoveInList(FocusNavigationDirection way)
    {
        switch (way)
        {
            case FocusNavigationDirection.Down:
                ViewModel.Move(1);
                break;
            case FocusNavigationDirection.Up when ViewModel.List.Active is not { Place: > 0 }:
                FocusAboveList();
                break;
            case FocusNavigationDirection.Up:
                ViewModel.Move(-1);
                break;
            case FocusNavigationDirection.Left:
                FocusGroup(ViewModel.Group);
                break;
        }
    }

    // The groups lie in a line above the list, or in a column at its left. Going along them chooses; the way to the sources' own is
    // only gone to: a press opens it.
    private void MoveInGroups(FocusNavigationDirection way, DependencyObject focused)
    {
        var forward = _isWide ? FocusNavigationDirection.Down : FocusNavigationDirection.Right;
        var back = _isWide ? FocusNavigationDirection.Up : FocusNavigationDirection.Left;
        var toList = _isWide ? FocusNavigationDirection.Right : FocusNavigationDirection.Down;
        int at = IsWithin(focused, PickerChip) ? ViewModel.Groups.Count : ViewModel.Groups.IndexOf(ViewModel.Group);
        if (way == forward)
        {
            ChooseGroup(at + 1);
        }
        else if (way == back && at > 0)
        {
            ChooseGroup(at - 1);
        }
        else if (way == toList)
        {
            LeaveSearchDown();
        }
        else if (way == FocusNavigationDirection.Up)
        {
            SearchBox.Focus(_focusState());
        }
    }

    private void ChooseGroup(int index)
    {
        if (index >= ViewModel.Groups.Count && ViewModel.HasSourceGroups)
        {
            PickerChip.FocusFace(_focusState());
            return;
        }
        var group = ViewModel.Groups[Math.Clamp(index, 0, ViewModel.Groups.Count - 1)];
        if (group != ViewModel.Group)
        {
            ViewModel.Choose(group);
        }
        FocusGroup(group);
    }

    private void FocusGroup(ChannelGroupViewModel group)
    {
        // Its entry may have come just now.
        GroupItems.UpdateLayout();
        ChipOf(group)?.FocusFace(_focusState());
    }

    // To what stands under the search and the groups: the rows, the picker's list, or the button of a message.
    private void LeaveSearchDown()
    {
        if (ViewModel.IsPicking)
        {
            (PickerHost.Child as LiveTvPickerPanel)?.FocusBox();
        }
        else if (ViewModel.List.Active is not null)
        {
            ViewModel.Move(0);
        }
        else
        {
            FocusMessage();
        }
    }

    private bool FocusMessage() =>
        (ViewModel.OffersRetry && RetryButton.Focus(_focusState())) || (ViewModel.OffersClearSearch && ClearSearchButton.Focus(_focusState()));

    private void FocusAboveList()
    {
        if (_isWide)
        {
            SearchBox.Focus(_focusState());
        }
        else
        {
            FocusGroup(ViewModel.Group);
        }
    }

    // The rows are one stop for Tab: the row the viewer was on, which may be out of view by now.
    private void OnRowsGettingFocus(UIElement sender, GettingFocusEventArgs args)
    {
        if (!IsTab(args) || ViewModel.List.Active is not { } active || (args.OldFocusedElement is { } old && IsWithin(old, Rows)))
        {
            return;
        }
        if (Rows.TryGetElement(active.Place - ViewModel.List.First) is { } row)
        {
            if (!ReferenceEquals(row, args.NewFocusedElement))
            {
                args.TrySetNewFocusedElement(row);
            }
        }
        else if (args.TryCancel())
        {
            DispatcherQueue.TryEnqueue(() => ViewModel.Move(0));
        }
    }

    private void OnRowGotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is UIElement row && Rows.GetElementIndex(row) is >= 0 and var index && index < ViewModel.List.Rows.Count)
        {
            ViewModel.Activate(ViewModel.List.Rows[index]);
        }
    }

    // So are the groups: the one chosen.
    private void OnGroupsGettingFocus(UIElement sender, GettingFocusEventArgs args)
    {
        if (!IsTab(args) || (args.OldFocusedElement is { } old && IsWithin(old, GroupItems)) || ChipOf(ViewModel.Group) is not { } chip)
        {
            return;
        }
        if (args.NewFocusedElement is { } next && !IsWithin(next, chip) && FocusManager.FindFirstFocusableElement(chip) is { } face)
        {
            args.TrySetNewFocusedElement(face);
        }
    }

    private bool HasFocusWithin() =>
        XamlRoot is { } root && FocusManager.GetFocusedElement(root) is DependencyObject focused && IsWithin(focused, this);

    private static bool IsTab(GettingFocusEventArgs args) => args.Direction is FocusNavigationDirection.Next or FocusNavigationDirection.Previous;

    private static bool IsWithin(DependencyObject element, DependencyObject container)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, container))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasModifier() => IsDown(VirtualKey.Control) || IsDown(VirtualKey.Menu);

    private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
}
