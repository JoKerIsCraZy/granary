using System.Runtime.InteropServices;

namespace Granary.App.Interop;

/// <summary>How long ago Windows last had mouse, touch or key input, for any window.</summary>
internal static partial class LastInput
{
    public static TimeSpan Ago()
    {
        var info = new Info { Size = (uint)Marshal.SizeOf<Info>() };
        // Both count milliseconds since Windows started in 32 bits, and begin again together.
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref Info info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Size;
        public uint Time;
    }
}
