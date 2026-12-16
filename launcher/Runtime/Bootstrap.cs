using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Automation.Provider;
using System.Windows.Forms;

namespace Ff8.Launcher.Accessibility;

public static class Bootstrap
{
    private static readonly ConditionalWeakTable<Form, LauncherAccessibility> Launchers = new();
    private static readonly object LogLock = new();

    internal static readonly string SupportDirectory =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FF8LauncherAccess");

    public static void EnableFrameworkAccessibility()
    {
        // The stock launcher targets .NET Framework 4.5. Opt its WinForms controls
        // into the accessibility features available on the installed 4.8 runtime.
        AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures", false);
        AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.2", false);
        AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.3", false);
    }


    public static void AttachLauncher(Form form)
    {
        try
        {
            GetLauncher(form).Attach();
        }
        catch (Exception error)
        {
            Log("Could not attach launcher accessibility. " + error);
        }
    }

    public static void AttachSettings(Form form)
    {
        try
        {
            new SettingsAccessibilitySession(form).Attach();
        }
        catch (Exception error)
        {
            Log("Could not attach Settings accessibility. " + error);
        }
    }

    public static void LauncherSelectionChanged(Form form, int index)
    {
        if (Launchers.TryGetValue(form, out var launcher))
        {
            launcher.SelectionChanged(index);
        }
    }

    public static void LauncherButtonHovered(Form form, object button)
    {
        if (Launchers.TryGetValue(form, out var launcher))
        {
            launcher.ButtonHovered(button);
        }
    }

    public static AccessibleObject CreateLauncherAccessibleObject(Form form)
    {
        return new LauncherAccessibleObject(GetLauncher(form));
    }

    public static bool HandleLauncherWindowMessage(Form form, ref Message message)
    {
        const int WmGetObject = 0x003D;
        if (message.Msg != WmGetObject ||
            message.LParam.ToInt64() != AutomationInteropProvider.RootObjectId)
        {
            return false;
        }

        try
        {
            message.Result = AutomationInteropProvider.ReturnRawElementProvider(
                message.HWnd, message.WParam, message.LParam, GetLauncher(form).UiaProvider);
            return true;
        }
        catch (Exception error)
        {
            Log("Could not return the launcher UI Automation provider. " + error.Message);
            return false;
        }
    }

    internal static LauncherSpeech GetOwnerSpeech(Form owner)
    {
        return owner != null && Launchers.TryGetValue(owner, out var launcher)
            ? launcher.Speech
            : null;
    }

    internal static void Log(string message)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(SupportDirectory);
                File.AppendAllText(Path.Combine(SupportDirectory, "launcher.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine);
            }
        }
        catch (IOException error)
        {
            Trace.WriteLine(error.Message);
        }
        catch (UnauthorizedAccessException error)
        {
            Trace.WriteLine(error.Message);
        }
    }

    private static LauncherAccessibility GetLauncher(Form form) =>
        Launchers.GetValue(form, owner => new LauncherAccessibility(owner));
}
