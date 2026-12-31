using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Granary.App.Controls;

/// <summary>The slow pulse of a place whose content has not arrived yet, as the web's skeletons have it.</summary>
internal static class SkeletonPulse
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(2);

    // On the compositor, so a screen of skeletons costs the UI thread nothing.
    public static void Start(UIElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var pulse = visual.Compositor.CreateScalarKeyFrameAnimation();
        pulse.InsertKeyFrame(0f, 1f);
        pulse.InsertKeyFrame(0.5f, 0.5f);
        pulse.InsertKeyFrame(1f, 1f);
        pulse.Duration = Duration;
        pulse.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("Opacity", pulse);
    }
}
