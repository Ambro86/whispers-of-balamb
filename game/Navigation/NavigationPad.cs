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
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Read(int scene);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Stop();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Walk(int scene, int directions);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SonyReport();
    private readonly SonyReport report;
    private readonly Action<string> log;
    private readonly System.Collections.Generic.HashSet<int> loggedReports = new();
    private readonly Walk walk;
    private readonly Read read;
    private readonly Stop stop;

    private NavigationPad(IntPtr dll, IntPtr engine, Action<string> log)
    {
        T Bind<T>(string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(dll, name));
        read = Bind<Read>("NavigationPadRead");
        walk = Bind<Walk>("NavigationWalk");
        stop = Bind<Stop>("NavigationPadStop");
        this.log = log;
        if (NativeLibrary.TryGetExport(dll, "NavigationSonyReport", out var info))
            report = Marshal.GetDelegateForFunctionPointer<SonyReport>(info);
        int code = Bind<Start>("NavigationPadStart")(engine);
        if (code != 0) throw new InvalidOperationException("Native input status " + code);
    }

    internal static NavigationPad Attach(string directory, IntPtr engine, Action<string> log)
    {
        try
        {
            var result = new NavigationPad(NativeLibrary.Load(Path.Combine(directory, "ff8-access-options.dll")), engine, log);
            log("Controller navigation attached. Hold LT or L2 to browse or check party information in battle.");
            return result;
        }
        catch (Exception ex)
        {
            log("Controller navigation unavailable. " + ex.Message);
            return null;
        }
    }

    internal bool DirectSony { get; private set; }
    internal NavigationAction Next(int scene)
    {
        int code = read(scene);
        int current = report?.Invoke() ?? 0;
        if (current != 0 && loggedReports.Add(current))
        {
            string model = (current >> 16) == 4 ? "DualShock 4" : "DualSense";
            log($"Sony input detected. {model}, report 0x{(current >> 10) & 63:X2}, {current & 1023} bytes.");
        }
        if (code != 0) DirectSony = (code & 0x100) != 0;
        return (NavigationAction)(code & 0xff);
    }
    internal NavigationAction NextPartyAction() => Next(-3);
    internal int Drive(int scene, int directions) => walk(scene, directions);
    internal void Halt(bool startingDirect = false) => walk(0, startingDirect ? -1 : 0);
    internal void Suspend() => read(0);
    public void Dispose() => stop();
}
