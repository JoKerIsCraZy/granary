using Granary.Core.Api.LiveTv;
using Granary.Core.Playback;

namespace Granary.Core.LiveTv.Watch;

/// <summary>Where a channel's logo stands over its picture, in the player's own measure.</summary>
/// <param name="X">The left of the square the logo is fitted into, aligned to its corner.</param>
/// <param name="Side">The square's width and height: the logo is as wide, and at most as tall.</param>
/// <param name="FrameWidth">The width of the picture, or of the player, that all its measures are parts of.</param>
public readonly record struct ScreenLogoPlace(double X, double Y, double Side, double FrameWidth);

/// <summary>How far the logo stands off its place: a step of -1, 0 or 1 each way.</summary>
public readonly record struct ScreenLogoStep(int X, int Y)
{
    /// <summary>A step's part of the frame's width.</summary>
    public const double Part = 0.002;
}

/// <summary>
/// When a channel's logo is up over its picture and where it stands (the web's <c>lib/tv/onScreenLogo.ts</c> and
/// <c>OnScreenLogo.tsx</c>). It follows the position in the program alone, so every viewer sees it over the same pictures.
/// </summary>
public static class ScreenLogos
{
    /// <summary>How long the logo rests on one spot.</summary>
    public static readonly TimeSpan StepTime = TimeSpan.FromSeconds(180);

    private static readonly ScreenLogoStep[] Steps = [new(0, 0), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1), new(0, -1), new(1, -1)];

    /// <summary>It is turned on, and each of its choices is one Granary knows.</summary>
    public static bool CanDraw(TvOnScreenLogo logo)
    {
        ArgumentNullException.ThrowIfNull(logo);
        return logo is
        {
            Enabled: true, Corner: "top_left" or "top_right" or "bottom_left" or "bottom_right", Anchor: "picture" or "screen", Style: "color" or "white",
        };
    }

    /// <summary>The position is in one of the marked parts the logo stays off for.</summary>
    public static bool IsQuiet(double position, IReadOnlyList<PlaybackMarker> quiet)
    {
        ArgumentNullException.ThrowIfNull(quiet);
        return quiet.Any(part => part.Contains(position));
    }

    /// <summary>
    /// The logo is up at <paramref name="position"/>: each period has one showing, due at its start. One due in a quiet part
    /// comes up when that ends, unless its period is over by then, and a quiet part during a showing takes the logo off.
    /// </summary>
    public static bool IsUp(TvOnScreenLogo logo, double position, IReadOnlyList<PlaybackMarker> quiet)
    {
        ArgumentNullException.ThrowIfNull(logo);
        if (!logo.Enabled || !(position >= 0) || IsQuiet(position, quiet))
        {
            return false;
        }
        if (logo.EverySeconds <= 0)
        {
            return true;
        }
        double start = Math.Floor(position / logo.EverySeconds) * logo.EverySeconds;
        foreach (var part in quiet.OrderBy(part => part.StartSeconds))
        {
            start = part.Contains(start) ? part.EndSeconds : start;
        }
        return position >= start && position < start + logo.ShowSeconds;
    }

    /// <summary>
    /// The logo's step at this moment, so its edges never rest on the same pixels for long. By the clock and not the position:
    /// on a channel of short clips that one starts over before the logo would ever move.
    /// </summary>
    public static ScreenLogoStep StepAt(DateTimeOffset now) => Steps[Math.Max(0, now.ToUnixTimeSeconds()) / (long)StepTime.TotalSeconds % Steps.Length];

    /// <summary>
    /// The logo's place in a player this large; null while there is none to give. In the picture it waits for the picture's
    /// shape and keeps off its bars; a picture that <paramref name="fills"/> the player has the player's corners.
    /// </summary>
    /// <param name="aspect">The picture's width over its height; 0 while it is not known.</param>
    public static ScreenLogoPlace? Place(TvOnScreenLogo logo, double width, double height, double aspect, bool fills)
    {
        ArgumentNullException.ThrowIfNull(logo);
        bool isInPicture = logo.Anchor == "picture" && !fills;
        if (!(width > 0 && height > 0) || (isInPicture && !(aspect > 0)))
        {
            return null;
        }
        var (frameWidth, frameHeight) = isInPicture ? (Math.Min(width, height * aspect), Math.Min(height, width / aspect)) : (width, height);
        double side = frameWidth * logo.WidthPercent / 100;
        double marginX = frameWidth * logo.MarginXPercent / 100;
        double marginY = frameWidth * logo.MarginYPercent / 100;
        return new ScreenLogoPlace(
            ((width - frameWidth) / 2) + (IsLeft(logo) ? marginX : frameWidth - marginX - side),
            ((height - frameHeight) / 2) + (IsTop(logo) ? marginY : frameHeight - marginY - side),
            side, frameWidth);
    }

    public static bool IsLeft(TvOnScreenLogo logo) => logo?.Corner is "top_left" or "bottom_left";

    public static bool IsTop(TvOnScreenLogo logo) => logo?.Corner is "top_left" or "top_right";
}
