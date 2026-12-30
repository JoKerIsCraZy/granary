using Granary.Core.Api.Catalog;
using Granary.Core.Playback;
using static Granary.Tests.Playback.ServerPlaybackFixture;

namespace Granary.Tests.Playback;

public sealed class ShufflePlaybackTests
{
    [Fact]
    public async Task StartingOver_PlaysTheFirstPartEvenWhenTheLastWasPlayedBefore()
    {
        var fixture = new ServerPlaybackFixture();
        var watch = ServerPlaybackSettingsTests.TwoFiles
            .Replace("\"file_id\": \"42\"", "\"file_id\": \"42\", \"presentation_kind\": \"multipart_movie\", \"presentation_part_index\": 1", StringComparison.Ordinal)
            .Replace("\"file_id\": \"43\"", "\"file_id\": \"43\", \"presentation_kind\": \"multipart_movie\", \"presentation_part_index\": 2", StringComparison.Ordinal)
            .Replace("\"last_file_id\": \"3\"", "\"last_file_id\": \"43\"", StringComparison.Ordinal);
        fixture.Silo.On(HttpMethod.Get, "api/v2/watch/" + MovieId, Ok(watch));
        var request = PlayRequest.Shuffled(new LibraryShuffle
        {
            Id = "17",
            Current = new LibraryShufflePick { ContentId = MovieId, Type = "movie" },
        }, "srv1", "7");

        await fixture.StartAsync(request);

        var start = fixture.Body(HttpMethod.Post, StartPath);
        Assert.Equal("42", start.GetProperty("file_id").GetString());
        Assert.False(start.GetProperty("allow_alternate_versions").GetBoolean());
        Assert.Equal(0, start.GetProperty("start_position").GetDouble());
    }
}
