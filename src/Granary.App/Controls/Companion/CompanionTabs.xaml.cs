using System.ComponentModel;
using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace Granary.App.Controls.Companion;

/// <summary>A tab for each section the title has. The arrows choose as they move, and go round at the ends.</summary>
public sealed partial class CompanionTabs : UserControl
{
    private readonly Dictionary<CompanionTab, RadioButton> _tabs = [];
    private readonly Border _before = EdgeFade.Make(FadeSide.Left, RailColor());
    private readonly Border _after = EdgeFade.Make(FadeSide.Right, RailColor());

    public CompanionTabs()
    {
        InitializeComponent();
        foreach (var tab in Enum.GetValues<CompanionTab>())
        {
            var button = new RadioButton { Content = WatchCompanionViewModel.LabelOf(tab), Tag = tab, Style = (Style)Resources["TabStyle"] };
            button.Click += OnTabClick;
            _tabs.Add(tab, button);
            Row.Children.Add(button);
        }
        Strip.Children.Add(_before);
        Strip.Children.Add(_after);
        Loaded += (_, _) => Reveal(animates: false);
    }

    public WatchCompanionViewModel? ViewModel
    {
        get;
        set
        {
            if (field is { } before)
            {
                before.PropertyChanged -= OnChanged;
            }
            field = value;
            if (value is not null)
            {
                value.PropertyChanged += OnChanged;
                ShowTabs();
                ShowChosen();
            }
        }
    }

    public Control? Chosen => ViewModel is { } companion ? _tabs[companion.Tab] : null;

    /// <summary>Moves the focus to the chosen tab.</summary>
    public bool FocusChosen(FocusState state) => Chosen?.Focus(state) == true;

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WatchCompanionViewModel.Tab):
                ShowChosen();
                Reveal(animates: true);
                break;
            case nameof(WatchCompanionViewModel.HasPreviously) or nameof(WatchCompanionViewModel.HasRecaps) or nameof(WatchCompanionViewModel.HasAsk):
                ShowTabs();
                break;
        }
    }

    private void ShowTabs()
    {
        if (ViewModel is not { } companion)
        {
            return;
        }
        Show(CompanionTab.Previously, companion.HasPreviously);
        Show(CompanionTab.SoFar, companion.HasRecaps);
        Show(CompanionTab.Ask, companion.HasAsk);

        void Show(CompanionTab tab, bool isThere) => _tabs[tab].Visibility = isThere ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowChosen()
    {
        foreach (var (tab, button) in _tabs)
        {
            button.IsChecked = tab == ViewModel?.Tab;
        }
    }

    private void OnTabClick(object sender, RoutedEventArgs e) => Choose((CompanionTab)((RadioButton)sender).Tag);

    private void Choose(CompanionTab tab)
    {
        ViewModel?.SelectCommand.Execute(tab);
        // One that is chosen already may have been scrolled out of sight.
        Reveal(animates: true);
    }

    // Tab and a remote come to the chosen section, wherever they come from. Inside, where the focus goes is chosen.
    private void OnGettingFocus(UIElement sender, GettingFocusEventArgs args)
    {
        if (ViewModel is not { } companion || args.NewFocusedElement is not RadioButton { Tag: CompanionTab tab } || args.FocusState == FocusState.Pointer)
        {
            return;
        }
        if (args.OldFocusedElement is RadioButton { Tag: CompanionTab })
        {
            if (tab != companion.Tab)
            {
                companion.SelectCommand.Execute(tab);
            }
        }
        else if (tab != companion.Tab)
        {
            args.TrySetNewFocusedElement(_tabs[companion.Tab]);
        }
    }

    private void OnRowKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // A radio button would take these for the next of its group.
        if (e.Key is VirtualKey.Up or VirtualKey.Down)
        {
            e.Handled = true;
            CompanionPanel.MoveFocusFrom(this, e.Key == VirtualKey.Up ? FocusNavigationDirection.Up : FocusNavigationDirection.Down);
            return;
        }
        var shown = Row.Children.OfType<RadioButton>().Where(b => b.Visibility == Visibility.Visible).ToList();
        int at = shown.FindIndex(b => b.Tag is CompanionTab tab && tab == ViewModel?.Tab);
        if (at < 0 || e.Key is not (VirtualKey.Left or VirtualKey.Right or VirtualKey.Home or VirtualKey.End))
        {
            return;
        }
        e.Handled = true;
        bool isOnwards = (e.Key == VirtualKey.Right) == (FlowDirection == FlowDirection.LeftToRight);
        int next = e.Key switch
        {
            VirtualKey.Home => 0,
            VirtualKey.End => shown.Count - 1,
            _ => (at + (isOnwards ? 1 : shown.Count - 1)) % shown.Count,
        };
        shown[next].Focus(FocusState.Keyboard);
    }

    private static Color RailColor() => EdgeFade.Blend(EdgeFade.ColorOf("SiloHudHoverBrush"), EdgeFade.ColorOf("SiloHudPanelBrush"));

    private void OnRailSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Row.MinWidth = e.NewSize.Width;
        ShowFades();
    }

    private void OnRowSizeChanged(object sender, SizeChangedEventArgs e) => ShowFades();

    private void OnRailViewChanged(object? sender, ScrollViewerViewChangedEventArgs e) => ShowFades();

    private void ShowFades()
    {
        _before.Opacity = Rail.HorizontalOffset > 1 ? 1 : 0;
        _after.Opacity = Rail.ScrollableWidth - Rail.HorizontalOffset > 1 ? 1 : 0;
    }

    // The chosen tab comes to rest clear of the fades.

    private void Reveal(bool animates)
    {
        if (ViewModel is not { } companion || _tabs[companion.Tab] is not { ActualWidth: > 0 } chosen)
        {
            return;
        }
        chosen.StartBringIntoView(new BringIntoViewOptions
        {
            AnimationDesired = animates,
            TargetRect = new Rect(-EdgeFade.Depth, 0, chosen.ActualWidth + 2 * EdgeFade.Depth, chosen.ActualHeight),
        });
    }
}
