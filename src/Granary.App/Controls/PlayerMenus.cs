using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>
/// For the rows of the player's menus. Static, because x:Bind in a data template calls functions on a type, not on
/// the page.
/// </summary>
public static class PlayerMenus
{
    public static Visibility Shows(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    // Chips are upper case on screen, as on the web; the row's accessible name keeps the words as written. Codec
    // names are identifiers, not prose: "vorbis" stays VORBIS in every culture.
    public static string Upper(string text) => text.ToUpperInvariant();

    // The chosen row's name is heavier than the others.
    public static FontFamily RowFont(bool isSelected) =>
        (FontFamily)Application.Current.Resources[isSelected ? "SiloFontSemiBold" : "SiloFontRegular"];

    /// <summary>"DEFAULT" on the audio track the file plays by default; the web shows its "Default" in capitals.</summary>
    public static string DefaultBadge => AppText.Upper(AppText.Get("web.player.audioMenu.defaultBadge"));

    public static string Status(bool isSelected) => isSelected ? AppText.Get("web.player.quality.selected") : "";

    // "Subtitle delay +300 ms", read when it changes.
    public static string DelayName(string delay) => AppText.Get("granary.player.subtitleDelayName", ("delay", delay));

    // "Audio delay −200 ms", read when it changes.
    public static string AudioDelayName(string delay) => AppText.Get("granary.player.audioDelayName", ("delay", delay));

    // The subtitle menu marks its chosen row as the web does: a faint light behind it and white text, the others dimmed.
    public static Brush SubtitleRowBackground(bool isSelected) =>
        new SolidColorBrush(isSelected ? Windows.UI.Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF) : Microsoft.UI.Colors.Transparent);

    // What a subtitle is and where it comes from, beside its language: "SRT · Embedded".
    public static string SubtitleFacts(string format, string source) =>
        string.Join(" · ", new[] { format, source }.Where(part => part.Length > 0));

    public static Visibility ShowsFacts(string format, string source) => Shows(format + source);

    // A chapter row: "Opening, 4 minutes 5 seconds", and where it starts as the web writes it ("4:05").
    public static string ChapterName(string title, double startSeconds) =>
        AppText.Get("granary.player.chapterName", ("title", title), ("start", PlayerTime.Spoken(startSeconds)));

    // The one that plays goes on with "Now playing", which stands in the accent colour (ChapterNow): "4:05 ·".
    public static string ChapterStart(double startSeconds, bool isCurrent) =>
        isCurrent ? NowPlaying(PlayerTime.Format(startSeconds), isNow: false) : PlayerTime.Format(startSeconds);

    public static string ChapterNow(bool isCurrent) => isCurrent ? NowPlaying("", isNow: true) : "";

    public static string ChapterStatus(bool isCurrent) => isCurrent ? AppText.Get("granary.player.chapterPlaying") : "";

    // Where no chapter has a picture, the rows show their numbers in its place (ChapterOption.Number).
    public static Visibility ShowsPicture(string number) => number.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    public static Brush ChapterNumberBrush(bool isCurrent) => Theme(isCurrent ? "SiloHudLampBrush" : "SiloHudAshBrush");

    // The accent around the picture of the one that plays; around the others the hairline of the panel.
    public static Brush ChapterEdge(bool isCurrent) => Theme(isCurrent ? "SiloHudLampBrush" : "SiloHudHairlineBrush");

    public static Thickness ChapterEdgeWidth(bool isCurrent) => new(isCurrent ? 2 : 1);

    // 88 pixels wide on the row; a chapter without a picture keeps the placeholder.
    public static ImageSource? ChapterThumbnail(Uri? url) => Artwork.Load(url, 88);

    // The picture's blur behind it, and in its place while it loads or when there is none (a download without the server).
    public static ImageSource? ChapterBlur(string? hash) => Thumbhashes.Get(hash);

    // The web's "4:05 · <now>Now playing</now>", either side of where the accent begins.
    private static string NowPlaying(string time, bool isNow) =>
        string.Concat(AppText.Runs("web.player.chaptersMenu.nowPlaying", ("time", time))
            .Where(run => run.Tags.Contains("now") == isNow).Select(run => run.Text)).Trim();

    private static Brush Theme(string key) => (Brush)Application.Current.Resources[key];
}
