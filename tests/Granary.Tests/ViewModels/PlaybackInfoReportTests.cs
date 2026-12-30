using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Player;

namespace Granary.Tests.ViewModels;

/// <summary>Playback protocol v3 §7.1. The server explains the choice. The report can only name known values.</summary>
public sealed class PlaybackInfoReportTests
{
    private static PlaybackPlan Plan(string delivery, string reason, params string[] transformations) => new()
    {
        Delivery = delivery,
        DecisionReason = reason,
        Transformations = [.. transformations.Select(name => new PlaybackTransformation { Executor = "server", Name = name })],
    };

    [Theory]
    [InlineData(PlaybackDeliveries.OriginalHttp, "validated_original_playback", "Direct Play",
        "The original file is delivered without modification.")]
    [InlineData(PlaybackDeliveries.ServerRemuxProgressive, "container_normalization", "Direct Streaming",
        "Audio and video are copied into a streaming container without re-encoding.")]
    [InlineData(PlaybackDeliveries.ServerRemuxHls, "hls_packaging_required", "Direct Streaming",
        "The server packages the original streams for HLS playback.")]
    [InlineData("new_delivery", "quality_fixed_rung", "Unknown", "The server has not reported a recognized playback method.")]
    public void TheExplanation_NeverCallsADirectStreamOrAnUnknownDeliveryATranscode(string delivery, string reason,
        string heading, string detail)
    {
        var explanation = PlaybackInfo.Explain(Plan(delivery, reason));

        Assert.Equal(heading, explanation.Heading);
        Assert.Equal(detail, explanation.Detail);
    }

    [Theory]
    [InlineData("quality_fixed_rung", "The server converts the stream to the selected quality.")]
    [InlineData("audio_adaptation", "The server converts the audio track for playback.")]
    [InlineData("surround_bitstream_conversion", "The server converts surround sound for the audio output.")]
    [InlineData("quality_device_limit", "The server adjusts the quality to fit this device’s limits.")]
    [InlineData("quality_bandwidth_limit", "The server lowers the bitrate to fit the estimated connection speed.")]
    [InlineData("quality_bandwidth_cap", "The original bitrate exceeds the configured limit.")]
    [InlineData("subtitle_burn_in_required", "The server needs to draw the selected subtitles onto the video.")]
    [InlineData("evidence_insufficient_for_direct", "The server couldn’t confirm that this device can play the original file.")]
    [InlineData("", "The reason for transcoding is unknown.")]
    [InlineData("transcode_required", "The reason for transcoding is unknown.")]
    [InlineData("quality_original", "The reason for transcoding is unknown.")]
    [InlineData("quality_auto_source", "The reason for transcoding is unknown.")]
    [InlineData("future_reason", "The reason for transcoding is unknown.")]
    [InlineData("validated_original_playback", "The reason for transcoding is unknown.")]
    public void OnlyTheServersReason_ExplainsATranscode(string reason, string detail)
    {
        var plan = Plan(PlaybackDeliveries.ServerTranscodeHls, reason, "video_to_h264") with
        {
            ActiveQuality = "1080p",
            DegradationWarnings = [new DegradationWarning("audio_converted", "Private server text")],
        };

        var explanation = PlaybackInfo.Explain(plan);

        Assert.Equal("Why is it transcoding?", explanation.Heading);
        Assert.Equal(detail, explanation.Detail);
    }

    [Theory]
    [InlineData(PlaybackDeliveries.ServerRemuxHls, "future_reason")]
    [InlineData(PlaybackDeliveries.ServerRemuxHls, "quality_fixed_rung")]
    [InlineData(PlaybackDeliveries.ServerRemuxProgressive, "audio_adaptation")]
    public void AnUnknownServerTransformation_KeepsTheTranscodeMethodAndLeavesItsReasonOpen(string delivery, string reason)
    {
        var plan = Plan(delivery, reason, "server_future_filter");

        var explanation = PlaybackInfo.Explain(plan);
        string report = PlaybackInfo.Summary(plan, PlaybackStats.None);

        Assert.Equal(StreamMethod.Transcode, StreamMethods.Of(plan));
        Assert.Equal("Why is it transcoding?", explanation.Heading);
        Assert.Equal("The reason for transcoding is unknown.", explanation.Detail);
        Assert.Contains("Play method · Transcode", report, StringComparison.Ordinal);
        Assert.Contains(explanation.Detail, report, StringComparison.Ordinal);
        Assert.DoesNotContain("recognized playback method", report, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("audio_adaptation")]
    [InlineData("hls_audio_adaptation")]
    public void ARemuxWithConvertedAudio_ExplainsTheAudioTranscode(string reason)
    {
        var plan = Plan(PlaybackDeliveries.ServerRemuxHls, reason, "audio_to_aac");

        var explanation = PlaybackInfo.Explain(plan);

        Assert.Equal("Why is it transcoding?", explanation.Heading);
        Assert.Equal("Video is copied without re-encoding; audio is transcoded.", explanation.Detail);
    }

    [Fact]
    public void ALearnedLimit_ExplainsTheEarlierBufferingOnlyWhenTheServerSaysSo()
    {
        var plan = Plan(PlaybackDeliveries.ServerTranscodeHls, "quality_bandwidth_limit") with
        {
            BandwidthLimit = new PlaybackBandwidthLimit { Kbps = 3500, Source = "observed_rebuffer" },
        };

        Assert.Equal(AppText.Get("web.admin.activity.reason.buffering.description"), PlaybackInfo.Explain(plan).Detail);
    }

    [Fact]
    public void TheReport_ShowsTheStreamsCodecsAndLiveStats_InTheLanguageOnScreen()
    {
        using var german = AppText.Use(TextLanguage.Load("de"));
        var plan = Plan(PlaybackDeliveries.ServerTranscodeHls, "quality_fixed_rung", "video_to_h264") with
        {
            Stream = new PlaybackStream { Protocol = StreamProtocols.Hls },
            Source = new PlaybackSource { VideoCodec = "hevc", Width = 3840, Height = 2160 },
            EffectiveRecipe = new EffectiveRecipe { VideoCodec = "h264", AudioCodec = "aac", BitrateKbps = 5500 },
        };

        string report = PlaybackInfo.Summary(plan, new PlaybackStats(1920, 1080, 5, 2, "d3d11va"));

        Assert.Contains("Wiedergabemethode", report, StringComparison.Ordinal);
        Assert.Contains("Der Server wandelt den Stream in die gewählte Qualität um.", report, StringComparison.Ordinal);
        Assert.Contains("HLS", report, StringComparison.Ordinal);
        Assert.Contains("HEVC", report, StringComparison.Ordinal);
        Assert.Contains("H.264", report, StringComparison.Ordinal);
        Assert.Contains("AAC", report, StringComparison.Ordinal);
        Assert.Contains("5,5 Mbps", report, StringComparison.Ordinal);
        Assert.Contains("3840x2160", report, StringComparison.Ordinal);
        Assert.Contains("1920x1080", report, StringComparison.Ordinal);
        Assert.Contains("d3d11va", report, StringComparison.Ordinal);
    }

    [Fact]
    public void ArbitraryText_CannotReachTheExplanationOrReport_EvenInAFieldThatUsuallyNamesACodec()
    {
        const string secret = "PRIVATE";
        var plan = Plan(PlaybackDeliveries.ServerTranscodeHls, "quality_fixed_rung\nPRIVATE", "video_to_PRIVATE") with
        {
            PlanId = secret,
            PlanAttemptKey = secret,
            SessionId = secret,
            EffectiveMediaFileId = secret,
            RequestedMediaFileId = secret,
            Stream = new PlaybackStream
            {
                Protocol = secret,
                Url = "https://PRIVATE.example/movie?ticket=PRIVATE",
                Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer PRIVATE" },
            },
            Source = new PlaybackSource { Container = @"C:\PRIVATE\clip.mp4", VideoCodec = "HEVC_PRIVATE", AudioCodec = secret },
            EffectiveRecipe = new EffectiveRecipe { VideoCodec = "h264\nPRIVATE", AudioCodec = secret, DynamicRange = secret },
            DegradationWarnings = [new DegradationWarning(secret, secret)],
            ActiveQuality = secret,
            SelectedTracks = new SelectedTracks { Audio = new TrackIdentity(secret) },
        };

        var stats = new PlaybackStats(1920, 1080, 9, 2, "d3d11va PRIVATE");
        string report = PlaybackInfo.Summary(plan, stats);

        Assert.DoesNotContain(secret, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Progressive", report, StringComparison.Ordinal);
        Assert.Contains("The reason for transcoding is unknown.", report, StringComparison.Ordinal);
        Assert.Contains("Dropped frames · 9", report, StringComparison.Ordinal);
        Assert.Contains("Decoder-dropped frames · 2", report, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReport_AllowsOnlyRecognizedCodecNamesAndUsesTheirCanonicalSpelling()
    {
        var local = new PlaybackLocalFile(null, 0, " Vp9 ", false, "alac", 2);

        string report = PlaybackInfo.Summary(null, PlaybackStats.None, local);

        Assert.Contains("Video codec · VP9", report, StringComparison.Ordinal);
        Assert.Contains("Audio codec · ALAC", report, StringComparison.Ordinal);
    }

    [Fact]
    public void LocalPlayback_HasNoServerExplanation_AndDoesNotCopyManifestText()
    {
        var local = new PlaybackLocalFile("PRIVATE", 42, "PRIVATE", false, "aac", 2);

        Assert.Empty(PlaybackInfo.Explain(null).Heading);
        Assert.Empty(PlaybackInfo.Explain(null).Detail);
        string report = PlaybackInfo.Summary(null, PlaybackStats.None, local);
        Assert.Contains("Offline file", report, StringComparison.Ordinal);
        Assert.Contains("AAC", report, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE", report, StringComparison.Ordinal);
        Assert.DoesNotContain("transcod", report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Play method", PlaybackInfo.Summary(null, PlaybackStats.None), StringComparison.Ordinal);
    }
}
