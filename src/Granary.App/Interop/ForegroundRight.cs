using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Granary.App.Interop;

/// <summary>
/// Windows lets only the program in front bring a window to the front. The Granary the browser starts with a sign-in's
/// redirect has that right (the browser was in front); it hands it to the Granary that waits for the redirect, which then
/// comes to the front with the person's sign-in.
/// </summary>
internal static partial class ForegroundRight
{
    /// <summary>Lets the process at the other end of <paramref name="pipe"/> take the foreground. Does nothing when Windows refuses.</summary>
    public static void GiveToPipeServer(SafePipeHandle pipe)
    {
        if (GetNamedPipeServerProcessId(pipe, out uint processId) && processId != 0)
        {
            AllowSetForegroundWindow(processId);
        }
    }

    /// <summary>Brings <paramref name="hwnd"/> to the front, as far as Windows allows this process.</summary>
    public static void Take(nint hwnd) => SetForegroundWindow(hwnd);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);
}
