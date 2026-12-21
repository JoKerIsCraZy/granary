using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.ViewModels.Admin;

namespace Granary.Tests.Admin;

public sealed class InsightChartTests
{
    [Fact]
    public void ThePeaksAtTheBusiestMinuteAreSeparateFromEachMethodsOwnPeak()
    {
        var activity = JsonSerializer.Deserialize("""
            {"summary": {}, "tz": "Europe/Berlin", "bucket_unit": "week",
             "from": "2026-03-26T23:00:00Z", "to": "2026-04-05T22:00:00Z",
             "peak_streams": [{"date": "2026-03-27", "peak_streams": 6, "peak_direct": 5, "peak_remux": 2, "peak_transcode": 2,
             "peak_streams_direct": 3, "peak_streams_remux": 1, "peak_streams_transcode": 2}]}
            """, AdminJsonContext.Default.InsightPlayback)!;
        Assert.Equal("Europe/Berlin", activity.Tz);
        Assert.Equal("week", activity.BucketUnit);
        var peak = Assert.Single(activity.PeakStreams!);
        Assert.Equal((5, 2, 2), (peak.PeakDirect, peak.PeakRemux, peak.PeakTranscode));
        Assert.Equal((3, 1, 2), (peak.PeakStreamsDirect, peak.PeakStreamsRemux, peak.PeakStreamsTranscode));
    }

    [Fact]
    public void BandwidthKeepsTheTrackingStartNodeIdentityAndDownloadPeaks()
    {
        var bandwidth = JsonSerializer.Deserialize("""
            {"summary": {}, "from": "2026-01-01T00:00:00Z", "oldest_metric_at": "2026-01-05T00:00:00Z",
             "sources": [{"key":"node:4","kind":"node","name":"East","node_type":"proxy","node_id":"4"}],
             "points": [{"date":"2026-01-08", "peak_download_kbps":42500}]}
            """, AdminJsonContext.Default.InsightBandwidth)!;
        Assert.True(bandwidth.From < bandwidth.OldestMetricAt);
        var source = Assert.Single(bandwidth.Sources!);
        Assert.Equal(("4", "proxy"), (source.NodeId, source.NodeType));
        Assert.Equal(42500, Assert.Single(bandwidth.Points!).PeakDownloadKbps);
    }

    [Fact]
    public void AiKeepsTheProviderQualifiedModelKeyAndTheProviderType()
    {
        var ai = JsonSerializer.Deserialize("""
            {"summary": {}, "models":[{"model":"llama","provider_type":"ollama","key":"local/llama"}]}
            """, AdminJsonContext.Default.InsightAi)!;
        var model = Assert.Single(ai.Models!);
        Assert.Equal(("local/llama", "ollama"), (model.Key, model.ProviderType));
    }
}
