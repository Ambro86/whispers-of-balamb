using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Ff8.Accessibility.Menus;

internal enum OptionAction { None = 0, Up = 1, Down = 2, Left = 4, Right = 8, Cancel = 16, Confirm = 32, Open = 256, Closed = 512 }

internal interface IOptionsPage
{
    OptionAction Next(uint owner);
    void Show(string[] names, string[] values, int selection, bool armed);
    void Close();
}

// Bind only after the existing EFIGS identity check. The game owns all widgets,
// textures and input dispatch. Managed code never holds a native widget reference.
internal sealed class AccessibilityPanel : IDisposable, IOptionsPage
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Start(IntPtr engine);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate OptionAction Read(uint owner);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Publish(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string lines, int selection, int armed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void End();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Status();

    private readonly Read read;
    private readonly Publish publish;
    private readonly End close, stop;
    private readonly Status status;
    private readonly Action<string> log;
    private int lastStatus;

    private AccessibilityPanel(IntPtr dll, IntPtr engine, Action<string> log)
    {
        T Bind<T>(string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(dll, name));
        read = Bind<Read>("OptionsRead");
        publish = Bind<Publish>("OptionsShow");
        close = Bind<End>("OptionsClose");
        stop = Bind<End>("OptionsStop");
        status = Bind<Status>("OptionsStatus");
        this.log = log;
        int result = Bind<Start>("OptionsStart")(engine);
        if (result != 0) throw new InvalidOperationException("Native options status " + result);
    }

    internal static AccessibilityPanel Attach(string directory, IntPtr engine, Action<string> log)
    {
        try
        {
            // Detours can still be on a game thread's stack when Reloaded stops.
            var panel = new AccessibilityPanel(NativeLibrary.Load(Path.Combine(directory, "ff8-access-options.dll")), engine, log);
            log("Accessibility added to the Game Options builder.");
            return panel;
        }
        catch (Exception e)
        {
            log("Accessibility settings unavailable. " + e.Message);
            return null;
        }
    }

    public OptionAction Next(uint owner)
    {
        int state = status();
        if (state != lastStatus)
        {
            lastStatus = state;
            log(state < 0 ? "Game Options widget unavailable. Status " + state : "Game Options widget ready.");
        }
        return read(owner);
    }

    public void Show(string[] names, string[] values, int selection, bool armed)
    {
        string[] lines = new string[names.Length];
        for (int i = 0; i < lines.Length; i++) lines[i] = names[i] + "\t" + values[i];
        publish(string.Join("\n", lines), selection, armed ? 1 : 0);
    }
    public void Close() => close();
    public void Dispose() => stop();
}
