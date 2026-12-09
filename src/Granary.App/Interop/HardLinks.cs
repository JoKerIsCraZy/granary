using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Granary.App.Interop;

/// <summary>
/// Windows' hard links (<c>CreateHardLinkW</c>) and file identities (<c>GetFileInformationByHandleEx</c> with
/// <c>FileIdInfo</c>: the volume's serial number and the file's 128-bit id, the same for each of a file's names).
/// </summary>
internal static partial class HardLinks
{
    // Windows' file names stop here unless the path is written in its extended form (\\?\).
    private const int MaxPath = 260;

    private const uint FileReadAttributes = 0x80;
    private const uint FileShareAll = 0x1 | 0x2 | 0x4;
    private const uint OpenExisting = 3;

    // A symbolic link or junction at the path is opened itself, never followed.
    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const int FileIdInfo = 18;

    /// <summary>Makes <paramref name="link"/> a second name of <paramref name="target"/>; false with the system's error code.</summary>
    public static bool Create(string link, string target, out int error)
    {
        if (CreateHardLinkW(Extended(link), Extended(target), IntPtr.Zero))
        {
            error = 0;
            return true;
        }
        error = Marshal.GetLastPInvokeError();
        return false;
    }

    /// <summary>The file's volume serial number and id, in hex; null when it cannot be opened or Windows does not say.</summary>
    public static string? Identity(string path)
    {
        using SafeFileHandle handle = CreateFileW(Extended(path), FileReadAttributes, FileShareAll, IntPtr.Zero, OpenExisting,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return null;
        }
        if (!GetFileInformationByHandleEx(handle, FileIdInfo, out FileIdInformation info, (uint)Marshal.SizeOf<FileIdInformation>()))
        {
            return null;
        }
        return string.Create(CultureInfo.InvariantCulture, $"{info.VolumeSerialNumber:x16}-{info.FileIdHigh:x16}{info.FileIdLow:x16}");
    }

    // A path deeper than Windows' usual 260 characters goes in the extended form, as Interop/DiskSpace.cs does.
    private static string Extended(string path)
    {
        path = Path.GetFullPath(path);
        if (path.Length < MaxPath || path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return path;
        }
        return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInformation
    {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateHardLinkW(string fileName, string existingFileName, IntPtr securityAttributes);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int fileInformationClass, out FileIdInformation information,
        uint bufferSize);
}
