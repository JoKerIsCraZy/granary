using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Granary.App.Controls;

/// <summary>
/// A heading in the admin sidebar that opens to list its pages, as the web's <c>SideNavTopic</c> (components/SideNav.tsx). Its
/// click only opens or folds it; its owner keeps which it is. A screen reader hears it expanded or collapsed.
/// </summary>
public sealed partial class SideNavTopic : Button
{
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(nameof(IsOpen), typeof(bool),
        typeof(SideNavTopic), new PropertyMetadata(false, (sender, _) => ((SideNavTopic)sender).OnIsOpenChanged()));

    public static readonly DependencyProperty PagesProperty = DependencyProperty.Register(nameof(Pages), typeof(FrameworkElement),
        typeof(SideNavTopic), new PropertyMetadata(null, (sender, _) => ((SideNavTopic)sender).Apply()));

    private HudIcon? _chevron;

    /// <summary>Whether its pages show.</summary>
    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <summary>The list of its pages, right under it.</summary>
    public FrameworkElement? Pages
    {
        get => (FrameworkElement?)GetValue(PagesProperty);
        set => SetValue(PagesProperty, value);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _chevron = GetTemplateChild("Chevron") as HudIcon;
        Apply();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SideNavTopicAutomationPeer(this);

    private void OnIsOpenChanged()
    {
        Apply();
        if (IsOpen && IsLoaded)
        {
            Reveal();
        }
        if (FrameworkElementAutomationPeer.FromElement(this) is { } peer)
        {
            var (before, now) = IsOpen ? (ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded)
                : (ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
            peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, before, now);
        }
    }

    private void Apply()
    {
        // The heading is muted while folded, as the web's.
        Foreground = (Brush)Application.Current.Resources[IsOpen ? "SiloForegroundBrush" : "SiloMutedBrush"];
        _chevron?.Shape = IsOpen ? "ChevronDown" : "ChevronRight";
        if (Pages is not { } pages)
        {
            return;
        }
        // Focus on a page that folds away goes to its heading, or the arrows and a remote would have lost their place.
        if (!IsOpen && RowFocus.IsIn(pages) && FocusManager.GetFocusedElement(pages.XamlRoot) is Control focused)
        {
            Focus(focused.FocusState);
        }
        pages.Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    // As the web: pages listed below the sidebar's fold would make the press seem to do nothing.
    private void Reveal()
    {
        if (Pages is { } pages)
        {
            pages.UpdateLayout();
            pages.StartBringIntoView(new BringIntoViewOptions
            {
                AnimationDesired = new UISettings().AnimationsEnabled,
                TargetRect = new Rect(0, -ActualHeight, pages.ActualWidth, ActualHeight + pages.ActualHeight),
            });
        }
    }

    private sealed partial class SideNavTopicAutomationPeer(SideNavTopic owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public ExpandCollapseState ExpandCollapseState => owner.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand()
        {
            if (!owner.IsOpen)
            {
                Invoke();
            }
        }

        public void Collapse()
        {
            if (owner.IsOpen)
            {
                Invoke();
            }
        }

        protected override string GetClassNameCore() => nameof(SideNavTopic);

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPatternCore(patternInterface);
    }
}
