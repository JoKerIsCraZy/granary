using System.Globalization;
using Granary.Core.Api.Images;

namespace Granary.Core.LiveTv;

/// <summary>
/// The addresses of Live TV's own pictures (the web's <c>lib/tv/channelLogo.ts</c> and <c>programImage.ts</c>): a live
/// channel's logo as its source names it, and the picture a guide names for a program. The server fetches both itself, takes
/// the width they are drawn at as <c>w</c>, and may answer 503 the first time while it still fetches one, so a try that
/// fails is made again after <see cref="RetryDelay"/>. An administrator's own logo has one size and one try.
/// </summary>
public static class TvPictures
{
    /// <summary>How often a picture that failed is asked for again.</summary>
    public const int Retries = 3;

    private const string LogoPath = "/api/v2/tv/channel-logos/";
    private const string ProgramPath = "/api/v2/tv/program-images/";

    // The largest tile draws its logo about 61 px wide, 122 on a screen at 200 %; one size for every tile shares one request.
    private const int LogoWidth = 128;

    // What the server keeps of a program's picture.
    private static readonly int[] ProgramWidths = [320, 640, 1280];

    public static Uri? Logo(Uri server, string? url) =>
        ArtworkUrl.Resolve(server, url) is { } logo ? IsLogo(logo) ? With(logo, "w", LogoWidth) : logo : null;

    /// <summary>A program's picture, at the smallest width that covers <paramref name="width"/> device pixels.</summary>
    public static Uri? Program(Uri server, string? url, int width)
    {
        if (ArtworkUrl.Resolve(server, url) is not { } picture || !IsProgram(picture))
        {
            return ArtworkUrl.Resolve(server, url);
        }
        return With(picture, "w", ProgramWidths.FirstOrDefault(kept => kept >= width, ProgramWidths[^1]));
    }

    /// <summary>The server fetches it itself, so a first try that failed says nothing yet.</summary>
    public static bool MayComeLater(Uri url) => IsLogo(url) || IsProgram(url);

    /// <summary>How long to wait before the next try: 3 seconds, then twice and four times as long.</summary>
    /// <param name="tried">How often it was asked for again already.</param>
    public static TimeSpan RetryDelay(int tried) => TimeSpan.FromSeconds(3 * (1 << Math.Clamp(tried, 0, Retries)));

    /// <summary>The address of the <paramref name="retry"/>th try: another one, so no cache answers it with the last one's failure.</summary>
    public static Uri Again(Uri url, int retry) => retry <= 0 ? url : With(url, "retry", retry);

    private static bool IsLogo(Uri url) => url.AbsolutePath.Contains(LogoPath, StringComparison.Ordinal);

    private static bool IsProgram(Uri url) => url.AbsolutePath.Contains(ProgramPath, StringComparison.Ordinal);

    private static Uri With(Uri url, string name, int value)
    {
        string text = url.AbsoluteUri;
        return new Uri(text + (text.Contains('?') ? "&" : "?") + name + "=" + value.ToString(CultureInfo.InvariantCulture));
    }
}
