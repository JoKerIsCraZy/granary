using Granary.Core.ViewModels;
using Granary.Tests.Fakes;

namespace Granary.Tests.Browse;

/// <summary>A library is read before the viewer opens it, so the click shows its titles at once.</summary>
public sealed class LibraryAheadTests
{
    private readonly LibraryHarness _harness = new();
    private readonly RecordingArtworkPrefetcher _artwork = new();

    [Fact]
    public async Task ALibraryGotReady_OpensWithoutAskingTheServer()
    {
        _harness.KeepAnswers();
        await Ahead().PrepareAsync("1", 1);
        int asked = _harness.Silo.Sent.Count;
        var library = _harness.Create();

        var opening = library.ActivateAsync("1");

        Assert.True(opening.IsCompletedSuccessfully);
        Assert.Equal(LibraryLoadState.Ready, library.Recommended.State);
        Assert.Equal(asked, _harness.Silo.Sent.Count);
    }

    [Fact]
    public async Task TheFirstPictures_AreFetchedToo()
    {
        _harness.KeepAnswers();

        await Ahead().PrepareAsync("1", 1);

        var library = _harness.Create();
        await library.ActivateAsync("1");
        Assert.Equal(library.Recommended.Rows.SelectMany(row => row.Cards).Select(card => card.ImageUrl).OfType<Uri>().Order(Comparer<Uri>.Create(ByText)),
            _artwork.Urls.Order(Comparer<Uri>.Create(ByText)));
    }

    [Fact]
    public async Task EachLibraryInTurn_IsGotReady()
    {
        _harness.KeepAnswers();

        await Ahead().PrepareAsync(["1", "2"], 1);

        Assert.Equal(1, _harness.Count("api/v2/library/1/sections"));
        Assert.Equal(1, _harness.Count("api/v2/library/2/sections"));
        Assert.Equal(1, _harness.Count("api/v2/user/libraries"));
    }

    [Fact]
    public async Task WhatIsReadyAlready_IsNotReadAgain()
    {
        _harness.KeepAnswers();
        var ahead = Ahead();
        await ahead.PrepareAsync("1", 1);
        int asked = _harness.Silo.Sent.Count;

        await ahead.PrepareAsync("1", 1);

        Assert.Equal(asked, _harness.Silo.Sent.Count);
    }

    [Fact]
    public async Task ALibraryBeingRead_IsNotStartedAgain()
    {
        _harness.KeepAnswers();
        var release = new TaskCompletionSource();
        _harness.Answer("api/v2/user/libraries", LibraryHarness.Held(release, LibraryPayloads.Libraries));
        var ahead = Ahead();
        var first = ahead.PrepareAsync("1", 1);

        var second = ahead.PrepareAsync("1", 1);

        Assert.True(second.IsCompleted);
        release.SetResult();
        await first;
    }

    [Fact]
    public async Task ALibraryThePointerRestsOn_IsGotReady()
    {
        _harness.KeepAnswers();
        var pointed = Ahead().PointAtAsync(PointedBy.Pointer, "1", 1);
        Assert.Empty(_harness.Silo.Sent);

        _harness.Clock.Advance(LibraryAhead.Rest);
        await pointed;

        Assert.Equal(1, _harness.Count("api/v2/library/1/sections"));
    }

    [Fact]
    public async Task LibrariesThePointerOnlyPasses_AreLeftAlone()
    {
        _harness.KeepAnswers();
        var ahead = Ahead();
        var passed = ahead.PointAtAsync(PointedBy.Pointer, "1", 1);
        var left = ahead.PointAtAsync(PointedBy.Pointer, "2", 1);
        ahead.PointAway(PointedBy.Pointer, "1");
        ahead.PointAway(PointedBy.Pointer, "2");

        _harness.Clock.Advance(LibraryAhead.Rest);
        await Task.WhenAll(passed, left);

        Assert.Empty(_harness.Silo.Sent);
    }

    [Fact]
    public async Task LeavingOneLibrary_ForTheNext_StillGetsThatOneReady()
    {
        _harness.KeepAnswers();
        var ahead = Ahead();
        var passed = ahead.PointAtAsync(PointedBy.Pointer, "1", 1);
        var next = ahead.PointAtAsync(PointedBy.Pointer, "2", 1);
        // The row left says so after the row entered did.
        ahead.PointAway(PointedBy.Pointer, "1");

        _harness.Clock.Advance(LibraryAhead.Rest);
        await Task.WhenAll(passed, next);

        Assert.Equal(0, _harness.Count("api/v2/library/1/sections"));
        Assert.Equal(1, _harness.Count("api/v2/library/2/sections"));
    }

    [Fact]
    public async Task ALibraryWithTheFocus_IsGotReady_ThoughThePointerPassesAnother()
    {
        _harness.KeepAnswers();
        var ahead = Ahead();
        var focused = ahead.PointAtAsync(PointedBy.Focus, "1", 1);
        var passed = ahead.PointAtAsync(PointedBy.Pointer, "2", 1);
        ahead.PointAway(PointedBy.Pointer, "2");

        _harness.Clock.Advance(LibraryAhead.Rest);
        await Task.WhenAll(focused, passed);

        Assert.Equal(1, _harness.Count("api/v2/library/1/sections"));
        Assert.Equal(0, _harness.Count("api/v2/library/2/sections"));
    }

    [Fact]
    public async Task TwoShortVisits_AreNotOneLongOne()
    {
        _harness.KeepAnswers();
        var ahead = Ahead();
        var first = ahead.PointAtAsync(PointedBy.Pointer, "1", 1);
        ahead.PointAway(PointedBy.Pointer, "1");
        _harness.Clock.Advance(LibraryAhead.Rest - TimeSpan.FromMilliseconds(10));
        var second = ahead.PointAtAsync(PointedBy.Pointer, "1", 1);

        _harness.Clock.Advance(TimeSpan.FromMilliseconds(10));
        await first;

        Assert.Empty(_harness.Silo.Sent);
        ahead.PointAway(PointedBy.Pointer, "1");
        _harness.Clock.Advance(LibraryAhead.Rest);
        await second;
        Assert.Empty(_harness.Silo.Sent);
    }

    [Fact]
    public async Task APageThatCannotBeMade_IsTriedAgain()
    {
        _harness.KeepAnswers();
        bool fails = true;
        var ahead = new LibraryAhead(() => fails ? throw new InvalidOperationException() : _harness.Create(), _artwork, _harness.Clock,
            _harness.Logs.For<LibraryAhead>());
        await ahead.PrepareAsync("1", 1);
        fails = false;

        await ahead.PrepareAsync("1", 1);

        Assert.Equal(1, _harness.Count("api/v2/library/1/sections"));
    }

    private LibraryAhead Ahead() => new(_harness.Create, _artwork, _harness.Clock, _harness.Logs.For<LibraryAhead>());

    private static int ByText(Uri first, Uri second) => string.CompareOrdinal(first.AbsoluteUri, second.AbsoluteUri);
}
