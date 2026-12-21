#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ff8.Shared;

/// <summary>
/// Decides whether two Windows paths name the same file. Compiled into the field host, the
/// Proton launcher starter and the tests.
/// </summary>
/// <remarks>
/// Under Proton one file has several Windows names. Steam's library that holds the game is
/// drive S: (Proton's "gamedrive" option), and the whole Linux file system is drive Z:, so
/// the game runs as S:\steamapps\common\…\FFVIII.exe while Steam and the Accessibility Mod
/// Manager name it Z:\…\FFVIII.exe. A text comparison refuses the same game copy.
/// Windows identifies an open file by its volume serial number and file index. Wine fills
/// both from the Linux file system (device and inode); checked 2026-12-21 with Wine 11:
/// Z:\…\FFVIII.exe and S:\…\FFVIII.exe report the same serial and index. Comparing them
/// therefore works on Windows and under Wine without Wine-specific calls.
/// </remarks>
internal static class SameFile
{
    internal readonly struct Identity : IEquatable<Identity>
    {
        internal Identity(uint volumeSerial, ulong fileIndex, ulong size, long lastWrite)
        {
            VolumeSerial = volumeSerial;
            FileIndex = fileIndex;
            Size = size;
            LastWrite = lastWrite;
        }

        internal uint VolumeSerial { get; }
        internal ulong FileIndex { get; }
        // Size and time guard against two file systems that both report serial 0 and happen
        // to reuse an inode number.
        internal ulong Size { get; }
        internal long LastWrite { get; }

        public bool Equals(Identity other) =>
            VolumeSerial == other.VolumeSerial && FileIndex == other.FileIndex &&
            Size == other.Size && LastWrite == other.LastWrite;

        public override bool Equals(object? obj) => obj is Identity other && Equals(other);

        public override int GetHashCode() => FileIndex.GetHashCode() ^ (int)VolumeSerial;
    }

    /// <summary>True when both paths open the same existing file.</summary>
    internal static bool Check(string left, string right) => Check(left, right, Identify);

    internal static bool Check(string left, string right, Func<string, Identity?> identify)
    {
        if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase)) return true;
        Identity? first = identify(left);
        if (first == null) return false;
        Identity? second = identify(right);
        return second != null && first.Value.Equals(second.Value);
    }

    /// <summary>The file's identity, or null when it cannot be opened.</summary>
    internal static Identity? Identify(string path)
    {
        // No data access is requested, so a running game or launcher can still be identified.
        using SafeFileHandle handle = CreateFileW(path, 0, FileShareAll, IntPtr.Zero, OpenExisting,
            BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out FileInformation info)) return null;
        if ((info.Attributes & DirectoryAttribute) != 0) return null;
        return new Identity(info.VolumeSerialNumber,
            ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow,
            ((ulong)info.FileSizeHigh << 32) | info.FileSizeLow,
            info.LastWriteTime);
    }

    private const uint FileShareAll = 7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint DirectoryAttribute = 0x10;

    // BY_HANDLE_FILE_INFORMATION. Its FILETIME fields are 4-byte aligned, hence Pack = 4.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileInformation
    {
        internal uint Attributes;
        internal long CreationTime;
        internal long LastAccessTime;
        internal long LastWriteTime;
        internal uint VolumeSerialNumber;
        internal uint FileSizeHigh;
        internal uint FileSizeLow;
        internal uint NumberOfLinks;
        internal uint FileIndexHigh;
        internal uint FileIndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string fileName, uint access, uint share,
        IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
}
