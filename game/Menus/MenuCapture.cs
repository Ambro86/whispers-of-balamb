using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

namespace Ff8.Accessibility.Menus;

internal sealed class MenuCapture : IDisposable
{
    internal const int MaxCursors = 12;
    internal const int MaxGlyphs = 1024;
    internal const int CursorSize = 8;
    internal const int GlyphSize = 12;
    internal const int HeaderSize = 32;
    internal const int GlyphStart = HeaderSize + MaxCursors * CursorSize;
    internal const int BattleTargetStart = GlyphStart + MaxGlyphs * GlyphSize;
    internal const int ElementalAbsorbMaskOffset = BattleTargetStart + 6;
    internal const int FrameSize = BattleTargetStart + 8;
    internal const int BattlePopupSize = 16;
    internal const int MaxBattlePopups = 24;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Start(IntPtr engine);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(IntPtr frame, uint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Stop();

    private readonly Read read;
    private readonly Read readBattlePopups;
    private readonly Stop stop;

    private MenuCapture(Read read, Read readBattlePopups, Stop stop)
    {
        this.read = read;
        this.readBattlePopups = readBattlePopups;
        this.stop = stop;
    }

    internal static MenuCapture TryStart(string directory, IntPtr engine, Action<string> log)
    {
        try
        {
            // This native DLL stays loaded for the lifetime of the game. A
            // renderer callback can still be returning when this worker stops.
            IntPtr dll = NativeLibrary.Load(Path.Combine(directory, "ff8-menu-capture.dll"));
            var start = Bind<Start>(dll, "FF8MenuCaptureStart");
            var read = Bind<Read>(dll, "FF8MenuCaptureRead");
            var stop = Bind<Stop>(dll, "FF8MenuCaptureStop");
            int result = start(engine);
            if (result == 0)
            {
                log("Native menu capture attached.");
                Read readBattlePopups = null;
                if (NativeLibrary.TryGetExport(dll, "FF8BattlePopupsStart", out IntPtr startPopups) &&
                    NativeLibrary.TryGetExport(dll, "FF8BattlePopupsRead", out IntPtr readPopups))
                {
                    int status = Marshal.GetDelegateForFunctionPointer<Start>(startPopups)(engine);
                    if (status == 0)
                    {
                        readBattlePopups = Marshal.GetDelegateForFunctionPointer<Read>(readPopups);
                        log("Native battle popup capture attached.");
                    }
                    else
                        log("Native battle popup capture could not attach. Status " + status + ".");
                }
                return new MenuCapture(read, readBattlePopups, stop);
            }

            log("Native menu capture could not attach. Status " + result + ".");
        }
        catch (Exception error) when (error is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            log("Native menu capture could not load. " + error.Message);
        }
        return null;
    }

    private static T Bind<T>(IntPtr dll, string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(dll, name));

    internal unsafe bool TryRead(byte[] frame)
    {
        fixed (byte* destination = frame)
        {
            if (read((IntPtr)destination, (uint)frame.Length) != 1) return false;
        }
        ulong time = BinaryPrimitives.ReadUInt64LittleEndian(frame);
        return time != 0 && unchecked((ulong)Environment.TickCount64 - time) <= 250;
    }

    internal unsafe int ReadBattlePopups(byte[] events)
    {
        if (readBattlePopups == null) return 0;
        fixed (byte* output = events)
        {
            return readBattlePopups((IntPtr)output, (uint)events.Length);
        }
    }

    public void Dispose() => stop();
}
