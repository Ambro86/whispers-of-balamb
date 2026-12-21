using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Ff8.Launcher.Accessibility;

internal sealed class PrismNativeSpeaker : ISpeechOutput, IDisposable
{
    private const uint LoadLibrarySearchDllLoadDir = 0x00000100;
    private const uint LoadLibrarySearchDefaultDirs = 0x00001000;

    private readonly Action<string> log;
    private readonly object backendSync = new object();
    private Func<IntPtr, IntPtr, bool, PrismError> output;
    private Action<IntPtr> stop;
    private Action<IntPtr> freeBackend;
    private Action<IntPtr> shutdown;
    private Action<IntPtr> freeLibrary;
    private Func<PrismError, IntPtr> errorString;
    private IntPtr context;
    private IntPtr backend;
    private IntPtr library;
    private bool available;
    private bool disposed;

    private PrismConfigInitDelegate configInitNative;
    private PrismInitDelegate initNative;
    private PrismShutdownDelegate shutdownNative;
    private PrismCreateBestDelegate createBestNative;
    private PrismBackendNameDelegate backendNameNative;
    private PrismBackendOutputDelegate outputNative;
    private PrismBackendStopDelegate stopNative;
    private PrismBackendFreeDelegate backendFreeNative;
    private PrismErrorStringDelegate errorStringNative;
    private PrismCreateDelegate createNative;
    private PrismBackendGetFeaturesDelegate getFeaturesNative;
    private PrismBackendInitializeDelegate initializeNative;

    private PrismNativeSpeaker(Action<string> log)
    {
        this.log = log ?? delegate { };
    }

    internal static PrismNativeSpeaker TryCreate(string absoluteLibraryPath, Action<string> log)
    {
        var speaker = new PrismNativeSpeaker(log);
        speaker.TryInitialize(absoluteLibraryPath);
        return speaker;
    }

    internal static bool IsAbsoluteLibraryPath(string path)
    {
        return !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path);
    }

    /// <summary>
    /// The PRISM_CONFIG_VERSION that <see cref="PrismConfig"/> below is declared for.
    /// </summary>
    /// <remarks>
    /// Prism's header undertakes to increment this whenever a field is added to or
    /// removed from the struct, and it has: 1, then 2 when the struct was cut back to the
    /// version byte alone, then 3 when the registry and availability fields arrived, then 4
    /// in Prism 1.0 when the availability baseline callback was appended.
    /// Whoever brings the DLL forward moves this and the struct together.
    /// </remarks>
    internal const byte SupportedPrismConfigVersion = 4;

    // Backend ids from prism.h. They are the same in every Prism release from 0.17.3 through
    // 1.0.0-rc1.
    internal const ulong PrismBackendNvda = 0x89CC19C5C4AC1A56UL;
    internal const ulong PrismBackendOrca = 0x10AA1FC05A17F96CUL;
    internal const ulong PrismBackendSpeechDispatcher = 0xE3D6F895D949EBFEUL;
    internal const ulong PrismBackendSpiel = 0x478B44F14AD3D89CUL;
    private const ulong PrismBackendIsSupportedAtRuntime = 1UL << 0;

    /// <summary>
    /// The only Prism backends a Linux player can hear under Wine or Proton, tried in this
    /// order. NVDA comes first: a Linux screen reader can serve NVDA's controller interface
    /// inside the Wine prefix (Linda does), and Prism 1.0 can find it there because it probes
    /// the interface when Wine cannot list it. The rest are Prism's Wine bridges to services
    /// on the Linux desktop, in Prism's own priority order.
    /// <para>Known gap: under Wine 11 a failed NVDA probe call can come back as success
    /// (Wine's RPC client clears the status when an NVDA function has both comm_status and
    /// fault_status on its return value), so Prism 1.0 may report and open NVDA even when
    /// nothing serves it in the prefix. Then speech is silent, as it would be with any other
    /// choice where no Linux screen reader listens.</para>
    /// </summary>
    internal static readonly ulong[] WineBackendOrder =
    {
        PrismBackendNvda,
        PrismBackendOrca,
        PrismBackendSpeechDispatcher,
        PrismBackendSpiel
    };

    public bool Speak(string text, bool interrupt = true)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        lock (backendSync)
        {
            if (!available || disposed || backend == IntPtr.Zero || output == null)
            {
                return false;
            }

            var bytes = Encoding.UTF8.GetBytes(text + "\0");
            unsafe
            {
                fixed (byte* textPointer = bytes)
                {
                    var result = output(backend, new IntPtr(textPointer), interrupt);
                    if (result == PrismError.Ok)
                    {
                        return true;
                    }

                    log("Prism output failed: " + ErrorToString(result));
                    return false;
                }
            }
        }
    }

    public void Dispose()
    {
        lock (backendSync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            available = false;

            if (backend != IntPtr.Zero)
            {
                try
                {
                    stop?.Invoke(backend);
                }
                catch (Exception exception)
                {
                    log("Prism stop failed during shutdown: " + exception.Message);
                }

                try
                {
                    freeBackend?.Invoke(backend);
                }
                catch (Exception exception)
                {
                    log("Prism backend release failed: " + exception.Message);
                }
                backend = IntPtr.Zero;
            }

            if (context != IntPtr.Zero)
            {
                try
                {
                    shutdown?.Invoke(context);
                }
                catch (Exception exception)
                {
                    log("Prism context shutdown failed: " + exception.Message);
                }
                context = IntPtr.Zero;
            }

            if (library != IntPtr.Zero)
            {
                try
                {
                    freeLibrary?.Invoke(library);
                }
                catch (Exception exception)
                {
                    log("Prism library release failed: " + exception.Message);
                }
                library = IntPtr.Zero;
            }
        }
    }

    private void TryInitialize(string absoluteLibraryPath)
    {
        if (!IsAbsoluteLibraryPath(absoluteLibraryPath))
        {
            log("Prism initialization refused a non-absolute library path: " + (absoluteLibraryPath ?? "<null>"));
            return;
        }

        if (Environment.Is64BitProcess)
        {
            log("Prism initialization refused a 64-bit launcher process; the launcher dependency is x86.");
            return;
        }

        if (!File.Exists(absoluteLibraryPath))
        {
            log("Prism library is missing: " + absoluteLibraryPath);
            return;
        }

        try
        {
            library = LoadLibraryEx(
                absoluteLibraryPath,
                IntPtr.Zero,
                LoadLibrarySearchDllLoadDir | LoadLibrarySearchDefaultDirs);
            if (library == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "LoadLibraryEx failed for " + absoluteLibraryPath);
            }

            freeLibrary = handle => FreeLibrary(handle);
            BindExports();

            var config = configInitNative();
            if (config.Version == 0 || config.Version > SupportedPrismConfigVersion)
            {
                // A newer Prism may have grown the struct past what is declared here.
                log("Prism initialization refused: the library's config version " + config.Version +
                    " is newer than this speaker declares (" + SupportedPrismConfigVersion + ").");
                ReleaseFailedInitialization();
                return;
            }

            context = initNative(ref config);
            if (context == IntPtr.Zero)
            {
                log("Prism initialization returned a null context.");
                ReleaseFailedInitialization();
                return;
            }

            // Under Wine, create_best picks UIA or Wine's SAPI. Both accept text and report
            // success, but no Linux screen reader hears them. Under Wine only NVDA (served by a
            // Linux screen reader inside the prefix) and Prism's Wine bridges are asked for.
            // Windows is unchanged.
            var underWine = RunningUnderWine();
            if (underWine)
            {
                BindWineSelectionExports();
            }

            backend = SelectBackend(
                underWine,
                () => createBestNative(context),
                id => createNative(context, id),
                backendPointer => getFeaturesNative(backendPointer),
                backendPointer => initializeNative(backendPointer),
                backendPointer => backendFreeNative(backendPointer));
            if (underWine)
            {
                log(backend == IntPtr.Zero
                    ? "Wine detected: no Prism backend that reaches Linux (NVDA, Orca, Speech Dispatcher, Spiel) is available."
                    : "Wine detected: Prism speaks through " +
                      (PtrToStringUtf8(backendNameNative(backend)) ?? "<unknown>") + ".");
            }

            if (backend == IntPtr.Zero)
            {
                log("Prism did not find an available speech backend.");
                ReleaseFailedInitialization();
                return;
            }

            output = (backendPointer, textPointer, interrupt) => outputNative(backendPointer, textPointer, interrupt);
            stop = backendPointer => stopNative(backendPointer);
            freeBackend = backendPointer => backendFreeNative(backendPointer);
            shutdown = contextPointer => shutdownNative(contextPointer);
            errorString = error => errorStringNative(error);
            available = true;

            var name = PtrToStringUtf8(backendNameNative(backend));
            log("Prism initialized. Backend: " + (string.IsNullOrEmpty(name) ? "<unknown>" : name));
        }
        catch (Exception exception)
        {
            log("Prism initialization failed: " + exception);
            ReleaseFailedInitialization();
        }
    }

    private void BindExports()
    {
        configInitNative = GetExport<PrismConfigInitDelegate>("prism_config_init");
        initNative = GetExport<PrismInitDelegate>("prism_init");
        shutdownNative = GetExport<PrismShutdownDelegate>("prism_shutdown");
        // create_best, not acquire_best: this speaker frees its backend with
        // prism_backend_free, which is create's ownership contract. acquire_best can hand
        // back a cached instance belonging to someone else, and freeing that is a
        // double-free waiting to happen. The mod made this same correction.
        createBestNative = GetExport<PrismCreateBestDelegate>("prism_registry_create_best");
        backendNameNative = GetExport<PrismBackendNameDelegate>("prism_backend_name");
        outputNative = GetExport<PrismBackendOutputDelegate>("prism_backend_output");
        stopNative = GetExport<PrismBackendStopDelegate>("prism_backend_stop");
        backendFreeNative = GetExport<PrismBackendFreeDelegate>("prism_backend_free");
        errorStringNative = GetExport<PrismErrorStringDelegate>("prism_error_string");
    }

    /// <summary>
    /// Chooses the speech backend. On Windows this is Prism's own choice, exactly as before.
    /// Under Wine it is the first backend in <see cref="WineBackendOrder"/> that is supported
    /// at run time and opens; there is deliberately no fallback to Prism's choice, which would
    /// settle on a mute backend.
    /// </summary>
    internal static IntPtr SelectBackend(
        bool underWine,
        Func<IntPtr> createBest,
        Func<ulong, IntPtr> create,
        Func<IntPtr, ulong> getFeatures,
        Func<IntPtr, PrismError> initialize,
        Action<IntPtr> free)
    {
        if (!underWine)
        {
            return createBest();
        }

        foreach (var id in WineBackendOrder)
        {
            var candidate = create(id);
            if (candidate == IntPtr.Zero)
            {
                continue;
            }

            // Unlike create_best, a backend created by id is not initialized yet.
            if ((getFeatures(candidate) & PrismBackendIsSupportedAtRuntime) != 0)
            {
                var opened = initialize(candidate);
                if (opened == PrismError.Ok || opened == PrismError.AlreadyInitialized)
                {
                    return candidate;
                }
            }

            free(candidate);
        }

        return IntPtr.Zero;
    }

    /// <summary>Wine and Proton export wine_get_version from ntdll; Windows never does.</summary>
    private static bool RunningUnderWine()
    {
        var ntdll = GetModuleHandle("ntdll.dll");
        return ntdll != IntPtr.Zero && GetProcAddress(ntdll, "wine_get_version") != IntPtr.Zero;
    }

    private void BindWineSelectionExports()
    {
        createNative = GetExport<PrismCreateDelegate>("prism_registry_create");
        getFeaturesNative = GetExport<PrismBackendGetFeaturesDelegate>("prism_backend_get_features");
        initializeNative = GetExport<PrismBackendInitializeDelegate>("prism_backend_initialize");
    }

    private T GetExport<T>(string name) where T : class
    {
        var address = GetProcAddress(library, name);
        if (address == IntPtr.Zero)
        {
            throw new MissingMethodException("The Prism library does not export " + name + ".");
        }
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
    }

    private void ReleaseFailedInitialization()
    {
        available = false;

        if (backend != IntPtr.Zero && backendFreeNative != null)
        {
            try
            {
                backendFreeNative(backend);
            }
            catch
            {
            }
            backend = IntPtr.Zero;
        }

        if (context != IntPtr.Zero && shutdownNative != null)
        {
            try
            {
                shutdownNative(context);
            }
            catch
            {
            }
            context = IntPtr.Zero;
        }

        if (library != IntPtr.Zero)
        {
            FreeLibrary(library);
            library = IntPtr.Zero;
        }
    }

    private string ErrorToString(PrismError error)
    {
        try
        {
            var pointer = errorString != null ? errorString(error) : errorStringNative?.Invoke(error) ?? IntPtr.Zero;
            return PtrToStringUtf8(pointer) ?? error.ToString();
        }
        catch
        {
            return error.ToString();
        }
    }

    private static string PtrToStringUtf8(IntPtr pointer)
    {
        if (pointer == IntPtr.Zero)
        {
            return null;
        }

        var length = 0;
        while (Marshal.ReadByte(pointer, length) != 0)
        {
            length++;
        }

        var bytes = new byte[length];
        Marshal.Copy(pointer, bytes, 0, length);
        return Encoding.UTF8.GetString(bytes);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string moduleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr module, string procedureName);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr module);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate PrismConfig PrismConfigInitDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr PrismInitDelegate(ref PrismConfig config);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PrismShutdownDelegate(IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr PrismCreateBestDelegate(IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr PrismCreateDelegate(IntPtr context, ulong backendId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate ulong PrismBackendGetFeaturesDelegate(IntPtr backend);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate PrismError PrismBackendInitializeDelegate(IntPtr backend);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr PrismBackendNameDelegate(IntPtr backend);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate PrismError PrismBackendOutputDelegate(
        IntPtr backend,
        IntPtr text,
        [MarshalAs(UnmanagedType.I1)] bool interrupt);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate PrismError PrismBackendStopDelegate(IntPtr backend);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PrismBackendFreeDelegate(IntPtr backend);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr PrismErrorStringDelegate(PrismError error);
}

internal enum PrismError
{
    Ok = 0,
    // PRISM_ERROR_ALREADY_INITIALIZED, the same value from Prism 0.17.3 through 0.18.3.
    AlreadyInitialized = 15
}

/// <summary>
/// Prism's configuration block, which is an ABI contract and has to move with the
/// DLL it is passed to.
/// </summary>
/// <remarks>
/// <c>prism_config_init</c> returns this <em>by value</em> and <c>prism_init</c> reads
/// it back. Prism 0.18 grew it from a single byte to these eight fields, and 0.4.1
/// shipped that DLL to the launcher while leaving the one-byte declaration here. On x86
/// a struct this size is returned through a hidden pointer, so the native side wrote
/// thirty-two bytes into a one-byte stack slot and the launcher access-violated on
/// startup before it could select a backend — for every user, with any screen reader or
/// none. Verified against the shipped DLL from a .NET Framework x86 probe: version 3,
/// size 32.
///
/// <para>The final field is a plain byte rather than a managed bool carrying
/// <c>[MarshalAs(UnmanagedType.I1)]</c>, which is how the mod declares it. .NET Framework
/// refuses a struct-return delegate whose struct carries that attribute and throws
/// MarshalDirectiveException; the mod runs on .NET 8 and does not hit that rule. Do not
/// "tidy" this to match the mod.</para>
///
/// <para>Natural alignment is required — no <c>Pack</c> — giving 36 bytes on x86 for
/// version 4 (Prism 1.0), which appended <c>availability_baseline_callback</c>. An older
/// Prism writes only its own 32-byte version 3 into this larger block, which is safe; a
/// newer, larger one would not be, hence the version check after
/// <c>prism_config_init</c>.</para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct PrismConfig
{
    public byte Version;
    public IntPtr Registry;
    public IntPtr AvailabilityCallback;
    public IntPtr AvailabilityUserdata;
    public uint AvailabilityPollIntervalMs;
    public uint AvailabilityDebounceSamples;
    public uint AvailabilityBackoffMaxMs;
    public byte AvailabilityAutoPowerManage;
    public IntPtr AvailabilityBaselineCallback;
}
