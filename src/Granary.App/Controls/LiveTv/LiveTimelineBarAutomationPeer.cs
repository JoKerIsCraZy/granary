using Granary.Core.LiveTv.Watch;
using Granary.Core.Texts;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// <see cref="LiveTimelineBar"/> as a slider for screen readers: 0 is live and the seconds behind it are below zero, as the
/// web's. The value text says the place in words ("92 seconds behind live").
/// </summary>
internal sealed partial class LiveTimelineBarAutomationPeer(LiveTimelineBar owner)
    : FrameworkElementAutomationPeer(owner), IRangeValueProvider, IValueProvider
{
    private const double Step = 10;

    private LiveTimelineBar Bar => (LiveTimelineBar)Owner;

    public double Minimum => -Math.Round(Bar.Timeline.Span);

    public double Maximum => 0;

    public double SmallChange => Step;

    public double LargeChange => 3 * Step;

    double IRangeValueProvider.Value => -Math.Round(Bar.ShownBehind);

    string IValueProvider.Value => LiveText.Behind(Bar.Timeline);

    bool IRangeValueProvider.IsReadOnly => !Bar.Timeline.IsSeekable;

    // The text is derived from the place; changes go through the range value.
    bool IValueProvider.IsReadOnly => true;

    public void SetValue(double value) => Bar.RequestBehind(-value);

    public void SetValue(string value) => throw new InvalidOperationException("The timeline's value text is read-only.");

    /// <summary>Tells a screen reader that the picture went to another place.</summary>
    public void RaiseValueChanged(double previous, double current)
    {
        if (ListenerExists(AutomationEvents.PropertyChanged))
        {
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, previous, current);
        }
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

    protected override string GetClassNameCore() => nameof(LiveTimelineBar);

    protected override string GetNameCore() => AppText.Get("web.tv.live.rewind");

    // Full and fixed, it says nothing.
    protected override bool IsControlElementCore() => Bar.Timeline.IsSeekable;

    protected override bool IsContentElementCore() => Bar.Timeline.IsSeekable;

    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface is PatternInterface.RangeValue or PatternInterface.Value ? this : base.GetPatternCore(patternInterface);
}
