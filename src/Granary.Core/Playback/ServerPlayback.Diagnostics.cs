using Granary.Core.Api.Playback;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Playback;

// Why a title is transcoded on this PC, for the log: what the client told the server it plays, and what the server
// chose and why. The plan's reason is an open registry (docs/api-contract.md, 8.5); it is logged, never branched on.
public sealed partial class ServerPlayback
{
    // Only the first successful load of this title. Keep this local to the PC: Silo's first_frame_ms
    // measures from load to playback, and includes neither preparation nor the playback decision.
    private Startup? _startup;

    private sealed class Startup(long started)
    {
        public long Started { get; } = started;
        public long Requested { get; set; }
        public long? Decided { get; set; }
        public long Loading { get; set; }
        public long? Opened { get; set; }
    }

    private void LogStartup()
    {
        var startup = _startup;
        _startup = null;
        if (startup is not { Decided: { } decision, Opened: { } open })
        {
            return;
        }
        long frame = _time.GetTimestamp();
        long Ms(long start, long end) => (long)_time.GetElapsedTime(start, end).TotalMilliseconds;
        _logger.LogInformation(
            "Playback startup: prepare {PrepareMs} ms, decision {DecisionMs} ms, stream {StreamMs} ms, open {OpenMs} ms, first frame {FrameMs} ms, total {TotalMs} ms",
            Ms(startup.Started, startup.Requested), Ms(startup.Requested, decision), Ms(decision, startup.Loading),
            Ms(startup.Loading, open), Ms(open, frame), Ms(startup.Started, frame));
    }

    private void LogReport(PlaybackClientReport report)
    {
        var capabilities = report.ClientCapabilities;
        bool mapsHdr = report.ClientPlaybackContext.Deliveries.TryGetValue(DeliveryClasses.OriginalHttp, out var original)
            && original.ValidatedClaims.Contains(DeliveryClaims.ClientManagedDynamicRangeV1);
        // The claim covers the files this start may get, so it speaks for this title only.
        _logger.LogInformation("This PC plays {Codecs} ({Hardware} in hardware); HDR originals of this title are {Hdr}",
            Listed(capabilities.CodecsVideo), Listed(capabilities.CodecsVideoHardware),
            mapsHdr ? "played directly" : "tone-mapped by the server");
    }

    private void LogDecision(PlaybackPlan plan)
    {
        var recipe = plan.EffectiveRecipe;
        _logger.LogInformation(
            "The server's reason: {Reason}; it sends {Codec} {Width}x{Height} {Range} (Dolby Vision: {DolbyVision}; warnings: {Warnings})",
            Named(plan.DecisionReason), Named(recipe.VideoCodec), recipe.Width, recipe.Height, Named(recipe.DynamicRange),
            Named(plan.Claims.Video.DolbyVisionReason), Listed([.. plan.DegradationWarnings.Select(w => w.Code)]));
    }

    private static string Named(string? value) => string.IsNullOrEmpty(value) ? "none" : value;

    private static string Listed(IReadOnlyList<string> values) => values.Count == 0 ? "none" : string.Join(", ", values);
}
