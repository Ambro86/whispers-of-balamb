using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Ff8.Accessibility.Navigation;

// The two input paths share the same target list, category and beacon.
// The game-thread filter sees button edges that could fall between field reads.
internal enum NavigationAction
{
    None, PreviousCategory, NextCategory, PreviousTarget, NextTarget, Guide, Stop, Open,
    PreviousMember, NextMember, Health, Status, AutoWalk, Toggle
}

internal sealed class NavigationPad : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Start(IntPtr engine);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate NavigationAction Read(int scene);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Stop();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Walk(int scene, int directions);
    private readonly Walk walk;
    private readonly Read read;
    private readonly Stop stop;

    private NavigationPad(IntPtr dll, IntPtr engine)
    {
        T Bind<T>(string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(dll, name));
        read = Bind<Read>("NavigationPadRead");
        walk = Bind<Walk>("NavigationWalk");
        stop = Bind<Stop>("NavigationPadStop");
        int code = Bind<Start>("NavigationPadStart")(engine);
        if (code != 0) throw new InvalidOperationException("Native input status " + code);
    }

    internal static NavigationPad Attach(string directory, IntPtr engine, Action<string> log)
    {
        try
        {
            var result = new NavigationPad(NativeLibrary.Load(Path.Combine(directory, "ff8-access-options.dll")), engine);
            log("Controller navigation attached. Hold LT to browse or check party information in battle.");
            return result;
        }
        catch (Exception ex)
        {
            log("Controller navigation unavailable. " + ex.Message);
            return null;
        }
    }

    internal NavigationAction Next(int scene) => read(scene);
    internal NavigationAction NextPartyAction() => read(-3);
    internal int Drive(int scene, int directions) => walk(scene, directions);
    internal void Halt() => walk(0, 0);
    internal void Suspend() => read(0);
    public void Dispose() => stop();
}
