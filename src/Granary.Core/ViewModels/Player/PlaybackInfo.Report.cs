using Granary.Core.Api.Playback;
using Granary.Core.Playback;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player;

public sealed record PlaybackExplanation(string Heading, string Detail);

public static partial class PlaybackInfo
{
    // As in the Apple app's PlaybackStats, the reason belongs to the plan that plays. A decision reason (playback
    // protocol v3 §7.1) is about the route. It need not say why the server encodes, even on a transcode.
    public static PlaybackExplanation Explain(PlaybackPlan? plan)
    {
        if (plan is null)
        {
            return new("", "");
        }
        var method = StreamMethods.Of(plan);
        return method switch
        {
            StreamMethod.DirectPlay => new(StreamMethods.Label(method), AppText.Get("web.common.activity.method.direct.description")),
            StreamMethod.DirectStream => new(StreamMethods.Label(method),
                plan.DecisionReason == "hls_packaging_required" && plan.Delivery == PlaybackDeliveries.ServerRemuxHls
                    ? AppText.Get("granary.player.info.reason.hls")
                    : AppText.Get("web.common.activity.method.remux.description")),
            StreamMethod.Transcode => new(AppText.Get("granary.player.info.whyTranscoding"), TranscodeReason(plan)),
            _ => new(AppText.Get("web.common.activity.method.unknown.label"), AppText.Get("web.common.activity.method.unknown.description")),
        };
    }

    private static string TranscodeReason(PlaybackPlan plan) => plan.DecisionReason switch
    {
        // StreamMethods counts an unknown server transformation on a remux as a transcode. The route's reason
        // alone cannot tell us why it might encode either stream.
        _ when plan.Delivery != PlaybackDeliveries.ServerTranscodeHls
            && StreamMethods.EncodesAudio(plan) is null && StreamMethods.EncodesVideo(plan) is null =>
            AppText.Get("granary.player.info.reason.unknown"),
        "audio_adaptation" or "hls_audio_adaptation" when plan.Delivery is PlaybackDeliveries.ServerRemuxHls or PlaybackDeliveries.ServerRemuxProgressive
            && StreamMethods.EncodesAudio(plan) == true && StreamMethods.EncodesVideo(plan) == false =>
            AppText.Get("web.common.activity.method.directStream.description"),
        "audio_adaptation" or "hls_audio_adaptation" => AppText.Get("granary.player.info.reason.audio"),
        "surround_bitstream_conversion" => AppText.Get("granary.player.info.reason.surround"),
        "subtitle_burn_in_required" => AppText.Get("granary.player.info.reason.subtitles"),
        "evidence_insufficient_for_direct" => AppText.Get("granary.player.info.reason.unconfirmed"),
        "quality_fixed_rung" => AppText.Get("granary.player.info.reason.quality"),
        "quality_device_limit" => AppText.Get("granary.player.info.reason.device"),
        "quality_bandwidth_limit" when plan.BandwidthLimit?.Source == "observed_rebuffer" =>
            AppText.Get("web.admin.activity.reason.buffering.description"),
        "quality_bandwidth_limit" => AppText.Get("granary.player.info.reason.bandwidth"),
        "quality_bandwidth_cap" => AppText.Get("granary.player.info.reason.cap"),
        _ => AppText.Get("granary.player.info.reason.unknown"),
    };

    /// <summary>
    /// Only catalog text, known technical names and measurements may leave the player. Never copy the overlay's rows:
    /// even the source audio codec can be a track title. A plan's identifiers, addresses and free text stay out.
    /// </summary>
    public static string Summary(PlaybackPlan? plan, PlaybackStats stats, PlaybackLocalFile? local = null)
    {
        ArgumentNullException.ThrowIfNull(stats);
        List<string> lines = ["Granary · mpv"];
        if (plan is not null)
        {
            var reason = Explain(plan);
            Add(AppText.Get("web.player.info.playMethod"), PlayMethod(plan));
            Add(AppText.Get("web.player.info.streamType"), StreamType(plan.Stream.Protocol));
            lines.Add(reason.Detail);
            var recipe = plan.EffectiveRecipe;
            lines.Add("");
            lines.Add(AppText.Get("web.player.info.section.stream"));
            Add(AppText.Get("web.player.info.videoCodec"), Delivered(plan, KnownCodec(recipe.VideoCodec), StreamMethods.EncodesVideo(plan)));
            Add(AppText.Get("web.player.info.audioCodec"), Delivered(plan, KnownCodec(recipe.AudioCodec), StreamMethods.EncodesAudio(plan)));
            Add(AppText.Get("web.player.info.bitrate"), Mbps(recipe.BitrateKbps ?? 0));
            var source = plan.Source;
            string? video = KnownCodec(source.VideoCodec);
            string? audio = KnownCodec(source.AudioCodec);
            if ((source.Width > 0 && source.Height > 0) || video is not null || audio is not null)
            {
                lines.Add("");
                lines.Add(AppText.Get("web.player.info.section.source"));
                Add(AppText.Get("web.player.info.videoResolution"), Dimensions(source.Width ?? 0, source.Height ?? 0));
                Add(AppText.Get("web.player.info.videoCodec"), video);
                Add(AppText.Get("web.player.info.audioCodec"), audio);
            }
        }
        else if (local is not null)
        {
            Add(AppText.Get("web.player.info.playMethod"), LocalFile);
            Add(AppText.Get("web.player.info.videoCodec"), KnownCodec(local.VideoCodec));
            Add(AppText.Get("web.player.info.audioCodec"), KnownCodec(local.AudioCodec));
        }
        if (KnownCodec(stats.PassthroughCodec) is not null)
        {
            Add(AppText.Get("granary.player.info.soundOutput"), SoundOutput(stats));
        }
        lines.Add("");
        lines.Add(AppText.Get("web.player.info.section.video"));
        Add(AppText.Get("web.player.info.videoResolution"), Dimensions(stats.VideoWidth, stats.VideoHeight));
        Add(AppText.Get("granary.player.info.decoding"), stats.HardwareDecoder switch
        {
            "d3d11va" or "d3d11va-copy" or "dxva2" or "dxva2-copy" or "nvdec" or "nvdec-copy" or "vulkan" or "vulkan-copy" =>
                AppText.Get("granary.player.info.decodingHardware", ("decoder", stats.HardwareDecoder)),
            "no" => AppText.Get("granary.player.info.decodingSoftware"),
            _ => None,
        });
        Add(AppText.Get("web.player.info.droppedFrames"), FrameCount(stats.DroppedFrames));
        Add(AppText.Get("granary.player.info.decoderDroppedFrames"), FrameCount(stats.DecoderDroppedFrames));
        return string.Join(Environment.NewLine, lines);

        void Add(string label, string? value) => lines.Add($"{label} · {value ?? None}");
    }

    // CodecLabel accepts the server's own words as a fallback. Give it only names this app knows, in their own spelling.
    private static readonly HashSet<string> ReportCodecs = new(PlaybackReportBuilder.AudioCodecs, StringComparer.OrdinalIgnoreCase)
    {
        "dtshd", "h264", "hevc", "av1", "vp8", "vp9", "mpeg2video", "mpeg4", "msmpeg4v3", "vc1", "wmv3", "mjpeg",
    };

    private static string? KnownCodec(string? codec) =>
        codec is not null && ReportCodecs.TryGetValue(codec.Trim(), out string? known) ? CodecLabel(known) : null;
}
