using System.Globalization;
using System.Runtime.InteropServices;
using Granary.Core.Downloads;
using Microsoft.Win32.SafeHandles;

namespace Granary.App.Interop;

/// <summary>
/// Windows' hard links (<c>CreateHardLinkW</c>) and file identities (<c>GetFileInformationByHandleEx</c> with
/// <c>FileIdInfo</c>: the volume's serial number and the file's 128-bit id, the same for each of a file's names), and a
/// name taken away through the open file whose identity was read (<c>SetFileInformationByHandle</c>).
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

    private const uint Delete = 0x00010000;
    private const uint FileAttributeDirectory = 0x10;
    private const uint FileAttributeReparsePoint = 0x400;
    private const int FileStandardInfo = 1;
    private const int FileDispositionInfo = 4;
    private const int FileAttributeTagInfo = 9;
    private const int FileDispositionInfoEx = 21;

    // FILE_DISPOSITION_DELETE | FILE_DISPOSITION_POSIX_SEMANTICS: the name goes as soon as this handle closes, also while a
    // player still reads the file through a handle of its own (Windows 10 1709 and later, on NTFS).
    private const uint DispositionDeletePosix = 0x1 | 0x2;

    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorInvalidName = 123;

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
        return handle.IsInvalid ? null : IdentityOf(handle);
    }

    private static string? IdentityOf(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandleEx(handle, FileIdInfo, out FileIdInformation info, (uint)Marshal.SizeOf<FileIdInformation>()))
        {
            return null;
        }
        // A file system without such ids answers zero for every file: that tells none apart.
        if (info.FileIdLow == 0 && info.FileIdHigh == 0)
        {
            return null;
        }
        return string.Create(CultureInfo.InvariantCulture, $"{info.VolumeSerialNumber:x16}-{info.FileIdHigh:x16}{info.FileIdLow:x16}");
    }

    /// <summary>
    /// Takes the name <paramref name="path"/> away while the file there has <paramref name="identity"/>. The file is opened
    /// once, itself and never what a link there points at; its kind and identity are read from that handle and the name is
    /// deleted through it, so what is deleted is what was looked at. Without <paramref name="evenTheLastName"/>, a file
    /// with no other name stays.
    /// </summary>
    public static LinkRemoval RemoveIfSame(string path, string identity, bool evenTheLastName)
    {
        using SafeFileHandle handle = CreateFileW(Extended(path), Delete | FileReadAttributes, FileShareAll, IntPtr.Zero, OpenExisting,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            // Nothing there is nothing to do; anything else (held without delete sharing, no access) may pass.
            return Marshal.GetLastPInvokeError() is ErrorFileNotFound or ErrorPathNotFound or ErrorInvalidName ? LinkRemoval.Left : LinkRemoval.NotNow;
        }
        if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfo, out FileAttributeTagInformation kind, (uint)Marshal.SizeOf<FileAttributeTagInformation>()))
        {
            return LinkRemoval.NotNow;
        }
        if ((kind.FileAttributes & (FileAttributeDirectory | FileAttributeReparsePoint)) != 0)
        {
            return LinkRemoval.Left;
        }
        if (IdentityOf(handle) is not { } found)
        {
            return LinkRemoval.NotNow;
        }
        if (!string.Equals(found, identity, StringComparison.Ordinal))
        {
            return LinkRemoval.Left;
        }
        if (!evenTheLastName)
        {
            if (!GetFileInformationByHandleEx(handle, FileStandardInfo, out FileStandardInformation standard, (uint)Marshal.SizeOf<FileStandardInformation>()))
            {
                return LinkRemoval.NotNow;
            }
            if (standard.NumberOfLinks < 2)
            {
                return LinkRemoval.Left;
            }
        }
        uint flags = DispositionDeletePosix;
        if (SetFileInformationByHandle(handle, FileDispositionInfoEx, in flags, sizeof(uint)))
        {
            return LinkRemoval.Removed;
        }
        // A file system or Windows without that form: the plain one, where the name goes once every handle is closed.
        byte delete = 1;
        return SetFileInformationByHandle(handle, FileDispositionInfo, in delete, sizeof(byte)) ? LinkRemoval.Removed : LinkRemoval.NotNow;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct FileStandardInformation
    {
        public long AllocationSize;
        public long EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending;
        public byte Directory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileAttributeTagInformation
    {
        public uint FileAttributes;
        public uint ReparseTag;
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

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int fileInformationClass, out FileAttributeTagInformation information,
        uint bufferSize);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int fileInformationClass, out FileStandardInformation information,
        uint bufferSize);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle file, int fileInformationClass, in uint information, uint bufferSize);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle file, int fileInformationClass, in byte information, uint bufferSize);
}
