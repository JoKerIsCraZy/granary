using System.Globalization;
using Granary.Core.Playback;
using Granary.Player;

namespace Granary.Tests.Player;

/// <summary>The read-ahead buffer as mpv's cache options for each title, and the viewer's mpv.conf over them.</summary>
public sealed class MpvReadAheadTests
{
    private const long MiB = 1024 * 1024;

    private static readonly HashSet<string> NoFile = [];

    private static string Bytes(long miB) => (miB * MiB).ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void TheDefault_Reads384MiBAhead_AndKeeps64MiBBehind()
    {
        Assert.Equal(
        [
            new("cache", "yes"), new("demuxer-max-bytes", Bytes(384)), new("demuxer-max-back-bytes", Bytes(64)),
            new("demuxer-readahead-secs", "120"),
        ], MpvReadAhead.Options(ReadAheadBuffer.Default, NoFile));
    }

    [Theory]
    [InlineData(ReadAheadBuffer.Default, 384, 64)]
    [InlineData(ReadAheadBuffer.Mb150, 150, 50)]
    [InlineData(ReadAheadBuffer.Mb768, 768, 128)]
    [InlineData(ReadAheadBuffer.Gb1, 1024, 192)]
    [InlineData(ReadAheadBuffer.Gb2, 2048, 256)]
    public void EachChoice_GivesItsSizes_WithTheCacheOn(ReadAheadBuffer buffer, long aheadMiB, long behindMiB)
    {
        var options = MpvReadAhead.Options(buffer, NoFile).ToDictionary();

        Assert.Equal("yes", options["cache"]);
        Assert.Equal(Bytes(aheadMiB), options["demuxer-max-bytes"]);
        Assert.Equal(Bytes(behindMiB), options["demuxer-max-back-bytes"]);
        Assert.Equal("120", options["demuxer-readahead-secs"]);
    }

    [Theory]
    [InlineData(NetworkTransports.Ethernet, false, false, 8000, 43)]
    [InlineData(NetworkTransports.Wifi, false, false, 8000, 86)]
    [InlineData(NetworkTransports.Other, false, false, 8000, 58)]
    [InlineData(NetworkTransports.Wifi, false, true, 8000, 115)]
    [InlineData(NetworkTransports.Cellular, false, false, 8000, 20)]
    [InlineData(NetworkTransports.Wifi, true, true, 8000, 20)]
    [InlineData(NetworkTransports.Wifi, true, false, 120000, 96)]
    [InlineData(NetworkTransports.Wifi, false, false, 0, 384)]
    [InlineData(NetworkTransports.Wifi, false, false, long.MaxValue, 1024)]
    public void AutoSizesTheDeliveredStreamForTheLink(string transport, bool metered, bool limited, long bitrate, int aheadMiB)
    {
        var (ahead, behind) = ReadAheadBuffers.Automatic(bitrate, limited, new NetworkLink(transport, metered), 32_768 * MiB);
        Assert.Equal(aheadMiB * MiB, ahead);
        Assert.InRange(behind, MiB, 128 * MiB);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(1024)]
    [InlineData(4096)]
    [InlineData(8192)]
    [InlineData(32768)]
    public void AutoLimitsTheCombinedBufferOnSmallMachines(long memoryMiB)
    {
        var (ahead, behind) = ReadAheadBuffers.Automatic(500000, true, NetworkLink.Unknown, memoryMiB * MiB);
        Assert.True(ahead > behind);
        Assert.InRange(ahead + behind, MiB, memoryMiB * MiB / 16);
        Assert.True(ahead <= 1024 * MiB);
    }

    [Fact]
    public void AutoOnlyFillsOptionsTheViewerLeftOpen()
    {
        var source = new MediaSource(new Uri("https://example.test/stream"), []) { BitrateKbps = 8000 };
        var file = new HashSet<string> { "demuxer-max-back-bytes" };
        var link = new NetworkLink(NetworkTransports.Wifi, true);
        var options = MpvReadAhead.Options(ReadAheadBuffer.Auto, file, source, link).ToDictionary();
        // 20 MiB, or less on a machine with little memory.
        var (ahead, _) = ReadAheadBuffers.Automatic(8000, limited: false, link, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
        Assert.Equal(ahead.ToString(CultureInfo.InvariantCulture), options["demuxer-max-bytes"]);
        Assert.False(options.ContainsKey("demuxer-max-back-bytes"));
        Assert.Empty(MpvReadAhead.Options(ReadAheadBuffer.Auto, new HashSet<string> { "cache" }, source));
        Assert.Equal(MpvReadAhead.Options(ReadAheadBuffer.Gb1, NoFile),
            MpvReadAhead.Options(ReadAheadBuffer.Gb1, NoFile, source, link));
    }

    [Fact]
    public void WhatTheViewersMpvConfSets_IsLeftToIt()
    {
        var options = MpvReadAhead.Options(ReadAheadBuffer.Gb1, new HashSet<string> { "demuxer-max-bytes" });

        Assert.Equal([new("cache", "yes"), new("demuxer-max-back-bytes", Bytes(192)), new("demuxer-readahead-secs", "120")], options);
    }

    // cache=no keeps memory and delay low on purpose: a large read-ahead must not come in through the sizes.
    [Fact]
    public void AMpvConfThatSetsTheCache_HasTheWholeBufferLeftToIt() =>
        Assert.Empty(MpvReadAhead.Options(ReadAheadBuffer.Gb2, new HashSet<string> { "cache" }));

    [Fact]
    public void TheNamesAMpvConfMaySet_AreTheOptionsTheBufferSets() =>
        Assert.Equal(MpvReadAhead.Names.Order(), MpvReadAhead.Options(ReadAheadBuffer.Default, NoFile).Select(o => o.Key).Order());

    [Fact]
    public void EachChoice_HasItsOwnName_AndAnUnknownNameIsTheDefault()
    {
        Assert.Equal(ReadAheadBuffers.All, ReadAheadBuffers.All.Select(b => ReadAheadBuffers.FromName(ReadAheadBuffers.Name(b))));
        Assert.Equal(ReadAheadBuffer.Default, ReadAheadBuffers.FromName("3gb"));
        Assert.Equal(ReadAheadBuffer.Default, ReadAheadBuffers.FromName(null));
        Assert.Equal(ReadAheadBuffer.Gb1, ReadAheadBuffers.FromName(" 1GB "));
    }
}
