using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text.Json;
using Reloaded.Mod.Interfaces.Internal;
using Reloaded.Mod.Loader.IO.Config;
using Reloaded.Mod.Loader.Mods.Structs;
using Reloaded.Mod.Loader.Utilities;
using Ff8.Shared;

namespace Ff8.FieldHost;

public static class Entry
{
    private const string ModId = "ff8.accessibility.field";
    private const string AppId = "ffviii.exe";
    private static ModInstance? resident;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    public static int Start(nint path)
    {
        string? log = null;
        try
        {
            if (resident != null) return 0;
            string root = Marshal.PtrToStringUni(path)
                ?? throw new InvalidOperationException("The game-local Reloaded directory is missing.");
            log = Path.Combine(root, "ff8-bootstrap.log");
            string executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("Could not identify the FFVIII executable.");
            if (!string.Equals(Path.GetFileName(executable), AppId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(root, Path.Combine(Path.GetDirectoryName(executable)!, "Reloaded-II"),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The host is outside its game-local Reloaded directory.");

            using JsonDocument app = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "Apps", AppId, "AppConfig.json")));
            if (!ProfileLocation.NamesRunningGame(app.RootElement.GetProperty("AppLocation").GetString()!,
                    executable, AppId, SameFile.Check))
                throw new InvalidOperationException("The Reloaded application profile is for a different game copy.");
            if (!app.RootElement.GetProperty("EnabledMods").EnumerateArray()
                    .Any(value => string.Equals(value.GetString(), ModId, StringComparison.Ordinal)))
                return 0;

            // Like Resonance, use the portable profile and Reloaded's own mod
            // adapter. This game uses Reloaded's managed load context.
            string mods = Path.Combine(root, "Mods");
            var entry = ModConfig.GetAllMods(mods).Single(item => item.Config.ModId == ModId);
            string assembly = Path.GetFullPath(entry.Config.GetDllPath(entry.Path));
            if (!string.Equals(assembly, Path.Combine(mods, ModId, "Ff8.Accessibility.Reloaded.dll"),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The installed FFVIII mod differs from its portable profile.");

            var context = LoadContext.BuildModLoadContext(assembly, false, new[] { typeof(IModV1) },
                AssemblyLoadContext.GetLoadContext(typeof(Entry).Assembly));
            var type = context.LoadDefaultAssembly().GetExportedTypes().Single(
                candidate => !candidate.IsAbstract && typeof(IModV1).IsAssignableFrom(candidate));
            var mod = (IModV1)Activator.CreateInstance(type)!;
            var instance = new ModInstance(context, mod, entry.Config);
            instance.Start(null!);
            resident = instance;
            WriteLog(log, "Reloaded II loaded the FFVIII field mod from its portable profile.");
            return 0;
        }
        catch (Exception error)
        {
            if (log != null) WriteLog(log, error.ToString());
            return 1;
        }
    }

    private static void WriteLog(string path, string message)
    {
        try { File.AppendAllText(path, message + Environment.NewLine); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
