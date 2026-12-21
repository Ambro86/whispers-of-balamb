using System;
using System.IO;
using System.Reflection;
using Ff8.Shared;

namespace Ff8.Launcher.Proton;

/// <summary>
/// Starts Final Fantasy VIII's Steam launcher with Whispers of Balamb's launcher accessibility
/// under Proton, without changing FFVIII_LAUNCHER.exe on disk.
/// </summary>
/// <remarks>
/// On Windows, Prepare.ps1 patches the player's own launcher and the patched copy replaces
/// it. A Linux package cannot do that: the Accessibility Mod Manager runs no setup scripts
/// under Proton, and a patched launcher is derived from the game, so it cannot be shipped.
/// Instead the manager's launch wrapper replaces FFVIII_LAUNCHER.exe in Steam's command
/// with this program and passes the launcher's path as the first argument. This program
/// checks the launcher's hash, applies the same Mono.Cecil patch in memory, checks that the
/// result is byte for byte the Windows setup's launcher, and runs it in this process.
/// It must sit in the game folder: the stock launcher finds its DLLs, FFVIII.exe and
/// FF8LauncherAccess through the program's folder and the current directory.
/// </remarks>
internal static class Program
{
    private const string LauncherName = "FFVIII_LAUNCHER.exe";
    private const string RuntimeName = "Ff8.Launcher.Accessibility.dll";

    private static string Folder => AppDomain.CurrentDomain.BaseDirectory;

    [STAThread]
    private static int Main(string[] args)
    {
        string launcher = Path.Combine(Folder, LauncherName);
        try
        {
            // The wrapper passes the path Steam started, through drive Z:. Proton runs this
            // program through its own drive for the Steam library (S:), so compare files.
            if (args.Length > 0 && !SameFile.Check(args[0], launcher))
            {
                Log("Steam started " + args[0] + ", which is not the launcher beside this program. Nothing was started.");
                return 2;
            }
            // Steam starts the stock launcher in the game folder, and it starts FFVIII.exe
            // from the current directory.
            Environment.CurrentDirectory = Folder;
            byte[] program = LauncherChoice.Choose(File.ReadAllBytes(launcher),
                stock => LauncherPatcher.Patch(stock, Path.Combine(Folder, RuntimeName)), Log);
            return Run(program);
        }
        catch (Exception error)
        {
            Log("Could not start the Final Fantasy VIII launcher. " + error);
            return 1;
        }
    }

    private static int Run(byte[] program)
    {
        Assembly assembly = Assembly.Load(program);
        MethodInfo entry = assembly.EntryPoint
            ?? throw new InvalidOperationException("The launcher has no entry point.");
        object[] arguments = entry.GetParameters().Length == 0 ? null : new object[] { new string[0] };
        try
        {
            return entry.Invoke(null, arguments) is int code ? code : 0;
        }
        catch (TargetInvocationException error) when (error.InnerException != null)
        {
            Log("The launcher stopped with an error. " + error.InnerException);
            return 1;
        }
    }

    // The same log as the launcher's accessibility runtime (Bootstrap.Log).
    private static void Log(string message)
    {
        try
        {
            string directory = Path.Combine(Folder, "FF8LauncherAccess");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "launcher.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " Proton starter: " + message + Environment.NewLine);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
