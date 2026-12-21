using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Ff8.Launcher.Accessibility;

// Drives PrismNativeSpeaker.SelectBackend with a fake Prism so both paths are checked without
// a real prism.dll: Windows keeps Prism's own choice; Wine (Proton) only uses NVDA (a Linux
// screen reader serving NVDA's interface in the prefix) or one of Prism's Linux bridges.
internal static class PrismSelectionChecks
{
    private sealed class FakePrism
    {
        internal int BestCalls;
        internal readonly List<ulong> Created = new();
        internal readonly List<IntPtr> Freed = new();
        internal readonly List<IntPtr> Initialized = new();
        internal readonly Dictionary<ulong, (bool Supported, PrismError Opened)> Backends = new();

        internal IntPtr Select(bool underWine) => PrismNativeSpeaker.SelectBackend(
            underWine,
            () => { BestCalls++; return new IntPtr(1); },
            id =>
            {
                Created.Add(id);
                return Backends.ContainsKey(id) ? Handle(id) : IntPtr.Zero;
            },
            backend => Backend(backend).Supported ? 1UL : 0UL,
            backend => { Initialized.Add(backend); return Backend(backend).Opened; },
            backend => Freed.Add(backend));

        internal static IntPtr Handle(ulong id) => new IntPtr(100 + Array.IndexOf(PrismNativeSpeaker.WineBackendOrder, id));

        private (bool Supported, PrismError Opened) Backend(IntPtr backend) =>
            Backends[PrismNativeSpeaker.WineBackendOrder[backend.ToInt32() - 100]];
    }

    internal static void Run(Action<bool, string> check)
    {
        const ulong nvda = PrismNativeSpeaker.PrismBackendNvda;
        const ulong orca = PrismNativeSpeaker.PrismBackendOrca;
        const ulong speechd = PrismNativeSpeaker.PrismBackendSpeechDispatcher;
        const ulong spiel = PrismNativeSpeaker.PrismBackendSpiel;

        check(PrismNativeSpeaker.WineBackendOrder.Length == 4 &&
            PrismNativeSpeaker.WineBackendOrder[0] == 0x89CC19C5C4AC1A56UL &&
            PrismNativeSpeaker.WineBackendOrder[1] == 0x10AA1FC05A17F96CUL &&
            PrismNativeSpeaker.WineBackendOrder[2] == 0xE3D6F895D949EBFEUL &&
            PrismNativeSpeaker.WineBackendOrder[3] == 0x478B44F14AD3D89CUL,
            "Wine order uses prism.h's NVDA, Orca, Speech Dispatcher and Spiel ids, NVDA first");

        // prism.h 1.0.0-rc1: PRISM_CONFIG_VERSION 4 appends a pointer after the bool.
        var baselineOffset = Marshal.OffsetOf<PrismConfig>(nameof(PrismConfig.AvailabilityBaselineCallback)).ToInt32();
        var configSize = Marshal.SizeOf<PrismConfig>();
        check(PrismNativeSpeaker.SupportedPrismConfigVersion == 4 &&
            baselineOffset == (IntPtr.Size == 4 ? 32 : 48) &&
            configSize == (IntPtr.Size == 4 ? 36 : 56),
            "PrismConfig matches Prism 1.0's version 4 layout (36 bytes on x86)");

        var windows = new FakePrism();
        windows.Backends[nvda] = (true, PrismError.Ok);
        windows.Backends[orca] = (true, PrismError.Ok);
        check(windows.Select(false) == new IntPtr(1) && windows.BestCalls == 1 &&
            windows.Created.Count == 0 && windows.Freed.Count == 0,
            "On Windows Prism keeps its own backend choice and nothing is asked for by id");

        var nvdaRunning = new FakePrism();
        nvdaRunning.Backends[nvda] = (true, PrismError.Ok);
        nvdaRunning.Backends[orca] = (true, PrismError.Ok);
        check(nvdaRunning.Select(true) == FakePrism.Handle(nvda) && nvdaRunning.BestCalls == 0 &&
            nvdaRunning.Created.Count == 1 && nvdaRunning.Freed.Count == 0,
            "Under Wine NVDA comes first and Prism's own choice is never used");

        var orcaRunning = new FakePrism();
        orcaRunning.Backends[nvda] = (false, PrismError.Ok);
        orcaRunning.Backends[orca] = (true, PrismError.Ok);
        orcaRunning.Backends[speechd] = (true, PrismError.Ok);
        check(orcaRunning.Select(true) == FakePrism.Handle(orca) && orcaRunning.BestCalls == 0 &&
            orcaRunning.Created.Count == 2 && orcaRunning.Freed.Count == 1 &&
            orcaRunning.Freed[0] == FakePrism.Handle(nvda) &&
            !orcaRunning.Initialized.Contains(FakePrism.Handle(nvda)),
            "Without NVDA in the prefix it is freed unopened and Orca is used next");

        var nvdaFailsToOpen = new FakePrism();
        nvdaFailsToOpen.Backends[nvda] = (true, (PrismError)16);
        nvdaFailsToOpen.Backends[orca] = (true, PrismError.Ok);
        check(nvdaFailsToOpen.Select(true) == FakePrism.Handle(orca) &&
            nvdaFailsToOpen.Freed.Count == 1 && nvdaFailsToOpen.Freed[0] == FakePrism.Handle(nvda),
            "NVDA that reports support but fails to open is freed and Orca is tried");

        var speechdOnly = new FakePrism();
        speechdOnly.Backends[orca] = (false, PrismError.Ok);
        speechdOnly.Backends[speechd] = (true, PrismError.AlreadyInitialized);
        check(speechdOnly.Select(true) == FakePrism.Handle(speechd) &&
            speechdOnly.Freed.Count == 1 && speechdOnly.Freed[0] == FakePrism.Handle(orca) &&
            !speechdOnly.Initialized.Contains(FakePrism.Handle(orca)),
            "An unsupported bridge is freed unopened and an already initialized one is accepted");

        var spielOnly = new FakePrism();
        spielOnly.Backends[orca] = (true, (PrismError)16);
        spielOnly.Backends[spiel] = (true, PrismError.Ok);
        check(spielOnly.Select(true) == FakePrism.Handle(spiel) &&
            spielOnly.Created.Count == 4 && spielOnly.Freed.Count == 1,
            "A bridge that fails to open is freed and the next one is tried");

        var none = new FakePrism();
        none.Backends[nvda] = (false, PrismError.Ok);
        none.Backends[orca] = (false, PrismError.Ok);
        check(none.Select(true) == IntPtr.Zero && none.BestCalls == 0 &&
            none.Freed.Count == 2 && none.Created.Count == 4,
            "With nothing that reaches Linux Wine reports no backend instead of a mute one");
    }
}
