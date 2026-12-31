namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>A place in the guide's lanes, or a way through them.</summary>
public readonly record struct GuidePoint(double X, double Y)
{
    public double Length => Math.Sqrt((X * X) + (Y * Y));

    public static GuidePoint operator +(GuidePoint a, GuidePoint b) => new(a.X + b.X, a.Y + b.Y);

    public static GuidePoint operator -(GuidePoint a, GuidePoint b) => new(a.X - b.X, a.Y - b.Y);

    public static GuidePoint operator *(GuidePoint a, double times) => new(a.X * times, a.Y * times);
}

/// <summary>
/// Pulling the guide with the mouse (the web's <c>components/tv/guidePan.ts</c>): a press that hardly moves is a click, and a pull that
/// is let go while it moves runs on a little.
/// </summary>
public sealed class GuidePull
{
    // Room for the hand to move while it clicks a program.
    private const double Threshold = 5;

    // Only the last part of a pull counts, so a pause before letting go leaves the guide where it is.
    private static readonly TimeSpan Counted = TimeSpan.FromMilliseconds(80);

    // One short movement lasts at least two frames, so that a few pixels never make a high speed.
    private const double LeastTime = 32;

    // Pixels per millisecond.
    private const double LeastSpeed = 0.15;
    private const double FlickSpeed = 1;
    private const double MostSpeed = 6;

    private readonly List<(GuidePoint At, TimeSpan Time)> _samples = [];
    private readonly GuidePoint _pressed;

    public GuidePull(GuidePoint pressed, TimeSpan time)
    {
        _pressed = pressed;
        _samples.Add((pressed, time));
    }

    /// <summary>The mouse moved far enough: the guide goes with it, and the press is no click any more.</summary>
    public bool IsPulling { get; private set; }

    /// <summary>How far the guide goes from where it was at the press.</summary>
    public GuidePoint Move(GuidePoint at, TimeSpan time)
    {
        if (!IsPulling && (at - _pressed).Length < Threshold)
        {
            return default;
        }
        IsPulling = true;
        _samples.RemoveAll(sample => time - sample.Time > Counted);
        if (_samples.Count > 1)
        {
            // A mouse that turns back is measured from the turn.
            var (way, next) = (_samples[^1].At - _samples[0].At, at - _samples[^1].At);
            if ((way.X * next.X) + (way.Y * next.Y) < 0)
            {
                _samples.RemoveRange(0, _samples.Count - 1);
            }
        }
        _samples.Add((at, time));
        return _pressed - at;
    }

    /// <summary>How the guide runs on once the mouse lets go of it; null when it stays.</summary>
    public GuideGlide? Release(TimeSpan time)
    {
        if (!IsPulling || _samples.Count < 2)
        {
            return null;
        }
        var way = _samples[0].At - _samples[^1].At;
        double speed = way.Length / Math.Max(LeastTime, (time - _samples[0].Time).TotalMilliseconds);
        if (time - _samples[^1].Time >= Counted || speed < LeastSpeed)
        {
            return null;
        }
        // A gentle pull goes on at its own speed; only what is above a flick's is made more.
        double launch = Math.Min(MostSpeed, speed + (Math.Max(0, speed - FlickSpeed) * 0.5));
        double duration = Math.Min(480, 240 + (60 * launch));
        // It starts at three times its average speed.
        return new GuideGlide(way * (launch * duration / (3 * way.Length)), TimeSpan.FromMilliseconds(duration));
    }
}

/// <summary>A movement of the guide that slows down to its end.</summary>
public sealed record GuideGlide(GuidePoint Way, TimeSpan Duration)
{
    // A turn of the wheel arrives in this time, as a browser's does.
    private static readonly TimeSpan WheelTime = TimeSpan.FromMilliseconds(180);

    /// <summary>The way a turn of the wheel goes.</summary>
    public static GuideGlide Wheel(GuidePoint way) => new(way, WheelTime);

    public bool IsOver(TimeSpan elapsed) => elapsed >= Duration;

    /// <summary>How far it has come.</summary>
    public GuidePoint At(TimeSpan elapsed)
    {
        double left = 1 - Math.Clamp(elapsed / Duration, 0, 1);
        return Way * (1 - (left * left * left));
    }
}
