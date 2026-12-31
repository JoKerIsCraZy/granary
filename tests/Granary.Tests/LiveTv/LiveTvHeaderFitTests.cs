using Granary.Core.LiveTv;

namespace Granary.Tests.LiveTv;

/// <summary>The Live page's header in every width and language: nothing runs out of the page.</summary>
public sealed class LiveTvHeaderFitTests
{
    // As wide as the texts are in the app's font: the day, the channels and the zone, and the two views with their icons.
    private const double Title = 330;
    private const double English = 223;
    private const double German = 280;
    private const double French = 299;

    [Theory]
    [InlineData(1504, English, true, true, 320)]
    [InlineData(1024, French, true, true, 320)]
    [InlineData(1023, French, true, true, 240)]
    // The title, both gaps and the search of 240 need 594 beside the views.
    [InlineData(817, English, true, true, 240)]
    [InlineData(816, English, false, true, 240)]
    [InlineData(817, German, false, true, 240)]
    [InlineData(893, French, true, true, 240)]
    [InlineData(892, French, false, true, 240)]
    // Beside long texts the search gives way.
    [InlineData(512, English, false, true, 240)]
    [InlineData(512, German, false, true, 224)]
    [InlineData(512, French, false, true, 205)]
    // An 820 px window with the sidebar open.
    [InlineData(450, English, false, false, 450)]
    [InlineData(450, French, false, false, 450)]
    public void TheSearchAndTheViews_StandWhereTheyFit(double width, double views, bool isBesideTitle, bool isOneLine, double search) =>
        Assert.Equal(new LiveTvHeaderFit(isBesideTitle, isOneLine, search), LiveTvHeaderFit.At(width, Title, views));

    [Theory]
    [InlineData(English)]
    [InlineData(German)]
    [InlineData(French)]
    // Windows' text size at 150 %.
    [InlineData(400)]
    public void NothingRunsOutOfThePage(double views)
    {
        for (double width = 400; width <= 2000; width++)
        {
            var fit = LiveTvHeaderFit.At(width, Title, views);
            double line = fit.IsOneLine ? fit.SearchWidth + LiveTvHeaderFit.Gap + views : Math.Max(fit.SearchWidth, views);
            Assert.InRange(fit.IsBesideTitle ? Title + LiveTvHeaderFit.TitleGap + line : line, 0, width);
        }
    }
}
