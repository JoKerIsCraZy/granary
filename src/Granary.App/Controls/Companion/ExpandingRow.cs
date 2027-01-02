using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.Companion;

/// <summary>A row that opens what is under it. A screen reader hears whether it is open, and that it changed.</summary>
public sealed partial class ExpandingRow : Button
{
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(nameof(IsOpen), typeof(bool),
        typeof(ExpandingRow), new PropertyMetadata(false, (sender, _) => ((ExpandingRow)sender).OnIsOpenChanged()));

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ExpandingRowAutomationPeer(this);

    private static ExpandCollapseState StateOf(bool isOpen) => isOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    private void OnIsOpenChanged() => FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(
        ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, StateOf(!IsOpen), StateOf(IsOpen));

    private sealed partial class ExpandingRowAutomationPeer(ExpandingRow owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public ExpandCollapseState ExpandCollapseState => StateOf(owner.IsOpen);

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

        protected override string GetClassNameCore() => nameof(ExpandingRow);

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPatternCore(patternInterface);
    }
}
