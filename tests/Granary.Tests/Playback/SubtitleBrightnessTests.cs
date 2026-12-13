using System.Text.Json;
using Granary.Core.Playback;

namespace Granary.Tests.Playback;

/// <summary><c>playback.subtitle_brightness</c> as the web's parseSubtitleBrightness reads it and the clients write it.</summary>
public sealed class SubtitleBrightnessTests
{
    private static SubtitleBrightness From(string json) => SubtitleBrightness.From(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void AStoredValue_IsRead_AndAMissingRangeIsFull()
    {
        Assert.Equal(new SubtitleBrightness(90, 60, 40), From("""{ "sdr": 90, "hdr": 60, "dolbyVision": 40 }"""));
        // A stored value is a sparse override over the default, which is 100 for each range.
        Assert.Equal(new SubtitleBrightness(100, 70, 100), From("""{ "hdr": 70 }"""));
    }

    [Theory]
    [InlineData("""{ "sdr": 9, "hdr": 101, "dolbyVision": 55.5 }""")]
    [InlineData("""{ "sdr": "50", "hdr": null, "dolbyVision": true }""")]
    [InlineData("""[50, 50, 50]""")]
    [InlineData("""70""")]
    [InlineData("""null""")]
    [InlineData("\"not json\"")]
    public void AnythingOutOfRangeOrBroken_IsFull(string json)
    {
        Assert.Equal(SubtitleBrightness.Default, From(json));
    }

    [Fact]
    public void NoValue_IsFull_AndAValueSentAsTextIsReadToo()
    {
        Assert.Equal(SubtitleBrightness.Default, SubtitleBrightness.From(null));
        Assert.Equal(new SubtitleBrightness(100, 30, 100), From("\"{ \\\"hdr\\\": 30 }\""));
    }

    [Fact]
    public void ARange_IsChangedWithinTheContractsLimits_AndWrittenWhole()
    {
        var brightness = SubtitleBrightness.Default.With(SubtitleDynamicRange.Hdr, 65).With(SubtitleDynamicRange.DolbyVision, 3)
            .With(SubtitleDynamicRange.Sdr, 400);

        Assert.Equal(new SubtitleBrightness(100, 65, 10), brightness);
        Assert.Equal((100, 65, 10), (brightness.For(SubtitleDynamicRange.Sdr), brightness.For(SubtitleDynamicRange.Hdr),
            brightness.For(SubtitleDynamicRange.DolbyVision)));
        Assert.Equal("""{"sdr":100,"hdr":65,"dolbyVision":10}""", brightness.ToJson().GetRawText());
    }

    [Fact]
    public void AValueMadeOutsideTheLimits_IsReadAndWrittenWithinThem()
    {
        var brightness = new SubtitleBrightness(Sdr: 0, Hdr: 250, DolbyVision: -5);

        Assert.Equal((10, 100, 10), (brightness.For(SubtitleDynamicRange.Sdr), brightness.For(SubtitleDynamicRange.Hdr),
            brightness.For(SubtitleDynamicRange.DolbyVision)));
        Assert.Equal("""{"sdr":10,"hdr":100,"dolbyVision":10}""", brightness.ToJson().GetRawText());
    }
}
