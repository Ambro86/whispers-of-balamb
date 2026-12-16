using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Ff8.Accessibility.Navigation;

internal sealed class GuestMemory : IDisposable
{
    // Dotemu WEEP's guest-memory read routines use this inline array of host
    // page bases. The array follows the loaded image, including under ASLR.
    private const uint PageTableRva = 0x0188EDD0;
    private const string VerifiedImageSha256 = "B0097E4EDD96FA2C32745B04328939EB8D182C2E89121D51405BC486B13F9108";
    private readonly SafeProcessHandle handle;
    private readonly uint pageTable;
    private readonly byte[] pagePointer = new byte[4];
    private readonly byte[] value = new byte[4];

    private GuestMemory(SafeProcessHandle handle, IntPtr engineBase)
    {
        this.handle = handle;
        EngineBase = engineBase;
        pageTable = unchecked((uint)engineBase.ToInt32()) + PageTableRva;
    }

    internal IntPtr EngineBase { get; }

    internal static GuestMemory TryAttach(Process child, string gameDirectory)
    {
        child.Refresh();
        if (child.HasExited) return null;
        string expectedExe = Path.Combine(gameDirectory, "FFVIII.exe");
        if (!string.Equals(child.MainModule?.FileName, expectedExe, StringComparison.OrdinalIgnoreCase))
            return null;
        foreach (ProcessModule module in child.Modules)
        {
            if (string.Equals(module.ModuleName, "FFVIII_JP.dll", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("The Japanese executable needs its own verified field layout.");
            if (!string.Equals(module.FileName, Path.Combine(gameDirectory, "FFVIII_EFIGS.dll"),
                    StringComparison.OrdinalIgnoreCase))
                continue;

            using var sha = SHA256.Create();
            using var file = File.OpenRead(module.FileName);
            string digest = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
            if (digest != VerifiedImageSha256)
                throw new NotSupportedException("The installed FFVIII game build has an unverified field layout.");

            const uint QueryLimitedInformation = 0x1000;
            const uint VmRead = 0x10;
            SafeProcessHandle handle = OpenProcess(QueryLimitedInformation | VmRead, false, child.Id);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            return new GuestMemory(handle, module.BaseAddress);
        }
        return null;
    }

    internal bool Read(uint guest, byte[] bytes, int count)
    {
        if (guest < 0x00400000 || guest > 0x7FFFFFFF - count || count > bytes.Length) return false;
        int start = 0;
        while (start < count)
        {
            uint address = guest + (uint)start;
            uint withinPage = address & 0xFFF;
            int size = Math.Min(count - start, (int)(0x1000 - withinPage));
            if (!ReadHost(pageTable + (address >> 12) * 4, pagePointer, 0, 4)) return false;
            uint host = BitConverter.ToUInt32(pagePointer, 0);
            if (host == 0 || !ReadHost(host + withinPage, bytes, start, size)) return false;
            start += size;
        }
        return true;
    }

    internal bool Byte(uint address, out byte result)
    {
        result = 0;
        if (!Read(address, value, 1)) return false;
        result = value[0];
        return true;
    }

    internal bool Word(uint address, out ushort result)
    {
        result = 0;
        if (!Read(address, value, 2)) return false;
        result = BitConverter.ToUInt16(value, 0);
        return true;
    }

    internal bool Dword(uint address, out uint result)
    {
        result = 0;
        if (!Read(address, value, 4)) return false;
        result = BitConverter.ToUInt32(value, 0);
        return true;
    }

    internal bool ReadNative(uint address, byte[] bytes, int count) =>
        address >= 0x10000 && count >= 0 && count <= bytes.Length && (ulong)address + (uint)count <= uint.MaxValue &&
        ReadHost(address, bytes, 0, count);

    internal bool NativeDword(uint address, out uint result)
    {
        result = 0;
        if (!ReadNative(address, value, 4)) return false;
        result = BitConverter.ToUInt32(value, 0);
        return true;
    }

    internal bool NativeByte(uint address, out byte result)
    {
        result = 0;
        if (!ReadNative(address, value, 1)) return false;
        result = value[0];
        return true;
    }

    private unsafe bool ReadHost(uint host, byte[] buffer, int offset, int count)
    {
        fixed (byte* destination = &buffer[offset])
        {
            return ReadProcessMemory(handle, (IntPtr)unchecked((int)host), (IntPtr)destination,
                (UIntPtr)count, out UIntPtr expected) && expected.ToUInt32() == count;
        }
    }

    public void Dispose() => handle.Dispose();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(SafeProcessHandle process, IntPtr address,
        IntPtr destination, UIntPtr length, out UIntPtr bytesRead);
}

