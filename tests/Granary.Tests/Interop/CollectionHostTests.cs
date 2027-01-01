using Granary.App.Interop;

namespace Granary.Tests.Interop;

/// <summary>Tests that watch whether a full collection ran.</summary>
[CollectionDefinition(nameof(FullCollections), DisableParallelization = true)]
public sealed class FullCollections;

/// <summary>
/// Granary's host for WinUI's full collections is built from .NET's own, which is not public: a new .NET without it, or
/// with another one, fails here and not in the app. They run alone: other tests collect as well.
/// </summary>
[Collection(nameof(FullCollections))]
public sealed unsafe class CollectionHostTests
{
    private const uint Default = 0;
    private const uint Suspending = 1;

    [Fact]
    public void ACollectionGranaryTakes_DoesNotRunAtOnce()
    {
        int asked = 0;
        nint host = CollectionHost.Create(() =>
        {
            asked++;
            return true;
        });
        Assert.NotEqual(0, host);

        var watched = Garbage();
        Assert.Equal(0, Collect(host, Default));

        Assert.Equal(1, asked);
        Assert.True(watched.IsAlive);
    }

    [Fact]
    public void ACollectionGranaryLeaves_RunsAsDotNetsOwn()
    {
        nint host = CollectionHost.Create(() => false);

        var watched = Garbage();
        Assert.Equal(0, Collect(host, Default));

        Assert.False(watched.IsAlive);
    }

    // .NET then decides itself whether a collection is worth it, so only that it was .NET's to decide shows.
    [Fact]
    public void ACollectionWhileSuspending_IsLeftToDotNet()
    {
        bool asked = false;
        nint host = CollectionHost.Create(() => asked = true);

        Assert.Equal(0, Collect(host, Suspending));

        Assert.False(asked);
    }

    [Fact]
    public void AFailingAnswer_RunsTheCollection()
    {
        nint host = CollectionHost.Create(() => throw new InvalidOperationException());

        var watched = Garbage();
        Assert.Equal(0, Collect(host, Default));

        Assert.False(watched.IsAlive);
    }

    [Fact]
    public void EveryOtherMethod_IsDotNetsOwn()
    {
        nint host = CollectionHost.Create(() => true);
        nint* methods = (nint*)*(nint*)host;
        for (int method = 0; method < CollectionHost.HostMethods; method++)
        {
            Assert.NotEqual(0, methods[method]);
        }

        // IUnknown, memory pressure: callable through the copy.
        var hostId = new Guid("29a71c6a-3c42-4416-a39d-e2825a07a773");
        nint found = 0;
        Assert.Equal(0, ((delegate* unmanaged[MemberFunction]<nint, Guid*, nint*, int>)methods[0])(host, &hostId, &found));
        Assert.Equal(host, found);
        Assert.Equal(0, ((delegate* unmanaged[MemberFunction]<nint, long, int>)methods[7])(host, 1000));
        Assert.Equal(0, ((delegate* unmanaged[MemberFunction]<nint, long, int>)methods[8])(host, 1000));
    }

    private static int Collect(nint host, uint flags)
    {
        nint* methods = (nint*)*(nint*)host;
        return ((delegate* unmanaged[MemberFunction]<nint, uint, int>)methods[CollectionHost.DisconnectUnusedReferenceSources])(host, flags);
    }

    // An object only a full collection takes away: two collections have made it old.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference Garbage()
    {
        object old = new byte[64];
        GC.Collect();
        GC.Collect();
        return new WeakReference(old);
    }
}
