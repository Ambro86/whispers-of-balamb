using System;
using System.Collections.Generic;
using Ff8.Launcher.Accessibility;

// Drives PrismNativeSpeaker.SelectBackend with a fake Prism so both paths are checked without
// a real prism.dll: Windows keeps Prism's own choice, Wine (Proton) only uses a Linux bridge.
internal static class PrismSelectionChecks
{
    private sealed class FakePrism
    {
        internal int BestCalls;
        internal readonly List<ulong> Created = new();
        internal readonly List<IntPtr> Freed = new();
        internal readonly List<IntPtr> Initialized = new();
        internal readonly Dictionary<ulong, (bool Supported, PrismError Opened)> Bridges = new();

        internal IntPtr Select(bool underWine) => PrismNativeSpeaker.SelectBackend(
            underWine,
            () => { BestCalls++; return new IntPtr(1); },
            id =>
            {
                Created.Add(id);
                return Bridges.ContainsKey(id) ? Handle(id) : IntPtr.Zero;
            },
            backend => Bridge(backend).Supported ? 1UL : 0UL,
            backend => { Initialized.Add(backend); return Bridge(backend).Opened; },
            backend => Freed.Add(backend));

        internal static IntPtr Handle(ulong id) => new IntPtr(100 + Array.IndexOf(PrismNativeSpeaker.LinuxBridgeOrder, id));

        private (bool Supported, PrismError Opened) Bridge(IntPtr backend) =>
            Bridges[PrismNativeSpeaker.LinuxBridgeOrder[backend.ToInt32() - 100]];
    }

    internal static void Run(Action<bool, string> check)
    {
        const ulong orca = PrismNativeSpeaker.PrismBackendOrca;
        const ulong speechd = PrismNativeSpeaker.PrismBackendSpeechDispatcher;
        const ulong spiel = PrismNativeSpeaker.PrismBackendSpiel;

        check(PrismNativeSpeaker.LinuxBridgeOrder.Length == 3 &&
            PrismNativeSpeaker.LinuxBridgeOrder[0] == 0x10AA1FC05A17F96CUL &&
            PrismNativeSpeaker.LinuxBridgeOrder[1] == 0xE3D6F895D949EBFEUL &&
            PrismNativeSpeaker.LinuxBridgeOrder[2] == 0x478B44F14AD3D89CUL,
            "Linux bridges use prism.h's Orca, Speech Dispatcher and Spiel ids in Prism's order");

        var windows = new FakePrism();
        windows.Bridges[orca] = (true, PrismError.Ok);
        check(windows.Select(false) == new IntPtr(1) && windows.BestCalls == 1 &&
            windows.Created.Count == 0 && windows.Freed.Count == 0,
            "On Windows Prism keeps its own backend choice and no bridge is asked for");

        var orcaRunning = new FakePrism();
        orcaRunning.Bridges[orca] = (true, PrismError.Ok);
        orcaRunning.Bridges[speechd] = (true, PrismError.Ok);
        check(orcaRunning.Select(true) == FakePrism.Handle(orca) && orcaRunning.BestCalls == 0 &&
            orcaRunning.Created.Count == 1 && orcaRunning.Freed.Count == 0,
            "Under Wine Orca comes first and Prism's own choice is never used");

        var speechdOnly = new FakePrism();
        speechdOnly.Bridges[orca] = (false, PrismError.Ok);
        speechdOnly.Bridges[speechd] = (true, PrismError.AlreadyInitialized);
        check(speechdOnly.Select(true) == FakePrism.Handle(speechd) &&
            speechdOnly.Freed.Count == 1 && speechdOnly.Freed[0] == FakePrism.Handle(orca) &&
            !speechdOnly.Initialized.Contains(FakePrism.Handle(orca)),
            "An unsupported bridge is freed unopened and an already initialized one is accepted");

        var spielOnly = new FakePrism();
        spielOnly.Bridges[orca] = (true, (PrismError)16);
        spielOnly.Bridges[spiel] = (true, PrismError.Ok);
        check(spielOnly.Select(true) == FakePrism.Handle(spiel) &&
            spielOnly.Created.Count == 3 && spielOnly.Freed.Count == 1,
            "A bridge that fails to open is freed and the next one is tried");

        var none = new FakePrism();
        none.Bridges[orca] = (false, PrismError.Ok);
        check(none.Select(true) == IntPtr.Zero && none.BestCalls == 0 &&
            none.Freed.Count == 1 && none.Created.Count == 3,
            "Without a Linux bridge Wine reports no backend instead of a mute one");
    }
}
