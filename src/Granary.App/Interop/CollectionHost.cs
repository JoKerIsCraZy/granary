using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Granary.App.Interop;

/// <summary>
/// Stands between WinUI and .NET where WinUI asks for a full collection (<c>IReferenceTrackerHost</c> of
/// microsoft.ui.xaml.hosting.referencetracker.h). .NET's own host runs <c>GC.Collect()</c> at once, on the UI thread and in
/// the middle of a frame, and neither WinUI nor .NET has a switch for it (microsoft-ui-xaml#12113). This host is .NET's in all
/// but that one call, which it offers to Granary first. Anything unexpected leaves .NET's host in place.
/// </summary>
internal static unsafe class CollectionHost
{
    // The methods of IReferenceTrackerHost, IUnknown's first, and the one this host answers itself.
    internal const int HostMethods = 9;
    internal const int DisconnectUnusedReferenceSources = 3;

    // IReferenceTracker::GetReferenceTrackerManager and IReferenceTrackerManager::SetReferenceTrackerHost.
    private const int GetReferenceTrackerManager = 6;
    private const int SetReferenceTrackerHost = 6;

    // XAML_REFERENCETRACKER_DISCONNECT_SUSPEND: the app is being suspended, no time to wait for.
    private const uint Suspending = 1;

    private static readonly Guid ReferenceTracker = new("11d3b13a-180e-4789-a8be-7712882893e6");

    private static Func<bool>? s_ask;
    private static delegate* unmanaged[MemberFunction]<nint, uint, int> s_collect;
    private static nint s_collectHost;
    private static nint s_captured;

    /// <summary>
    /// Has WinUI ask <paramref name="ask"/> before each full collection it wants: true when Granary runs it itself later,
    /// false to run it at once as .NET does. <paramref name="xamlObject"/> is any XAML object .NET has already seen: .NET
    /// puts its own host in with the first one, and never again. False when it could not be put in.
    /// </summary>
    public static bool Install(nint xamlObject, Func<bool> ask)
    {
        nint host = Create(ask);
        if (host == 0 || Marshal.QueryInterface(xamlObject, in ReferenceTracker, out nint tracker) < 0)
        {
            return false;
        }
        try
        {
            nint manager = 0;
            var getManager = (delegate* unmanaged[MemberFunction]<nint, nint*, int>)Method(tracker, GetReferenceTrackerManager);
            if (getManager(tracker, &manager) < 0 || manager == 0)
            {
                return false;
            }
            try
            {
                return ((delegate* unmanaged[MemberFunction]<nint, nint, int>)Method(manager, SetReferenceTrackerHost))(manager, host) >= 0;
            }
            finally
            {
                Marshal.Release(manager);
            }
        }
        finally
        {
            Marshal.Release(tracker);
        }
    }

    /// <summary>
    /// A copy of .NET's host whose full collections go to <paramref name="ask"/> first, or 0 when .NET's could not be found.
    /// It lives as long as the process, as .NET's does: WinUI may call it until the very end.
    /// </summary>
    internal static nint Create(Func<bool> ask)
    {
        nint original = FindRuntimeHost();
        if (original == 0)
        {
            return 0;
        }
        nint* methods = (nint*)NativeMemory.Alloc(HostMethods, (nuint)sizeof(nint));
        for (int method = 0; method < HostMethods; method++)
        {
            methods[method] = Method(original, method);
        }
        s_collect = (delegate* unmanaged[MemberFunction]<nint, uint, int>)methods[DisconnectUnusedReferenceSources];
        s_collectHost = original;
        s_ask = ask;
        methods[DisconnectUnusedReferenceSources] = (nint)(delegate* unmanaged[MemberFunction]<nint, uint, int>)&OnCollectionWanted;
        // .NET's host is one pointer to its methods and holds nothing else.
        nint* host = (nint*)NativeMemory.Alloc(1, (nuint)sizeof(nint));
        host[0] = (nint)methods;
        return (nint)host;
    }

    // .NET hands its host only to a reference tracker manager, so it gets one that keeps what it is given. The method is
    // .NET's own and not public; CollectionHostTests notices should a new .NET no longer have it.
    private static nint FindRuntimeHost()
    {
        var give = typeof(object).Assembly.GetType("System.Runtime.InteropServices.ReferenceTrackerHost")
            ?.GetMethod("SetReferenceTrackerHost", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(nint)]);
        if (give is null)
        {
            return 0;
        }
        nint* methods = stackalloc nint[SetReferenceTrackerHost + 1];
        methods[SetReferenceTrackerHost] = (nint)(delegate* unmanaged[MemberFunction]<nint, nint, int>)&KeepHost;
        nint* manager = stackalloc nint[1];
        manager[0] = (nint)methods;
        s_captured = 0;
        give.Invoke(null, [(nint)manager]);
        return s_captured;
    }

    private static nint Method(nint instance, int index) => ((nint*)*(nint*)instance)[index];

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvMemberFunction)])]
    private static int KeepHost(nint manager, nint host)
    {
        s_captured = host;
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvMemberFunction)])]
    private static int OnCollectionWanted(nint host, uint flags)
    {
        try
        {
            if ((flags & Suspending) == 0 && s_ask is { } ask && ask())
            {
                return 0;
            }
        }
        catch (Exception)
        {
            // Called by WinUI in the middle of a frame: nothing may escape, and the collection runs as it would have.
        }
        return s_collect(s_collectHost, flags);
    }
}
