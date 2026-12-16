using System;
using System.IO;
using System.Threading;
using Ff8.Accessibility.Navigation;
using Reloaded.Mod.Interfaces.Internal;

namespace Ff8.Accessibility;

public sealed class Mod : IModV1, IModV2
{
    private static readonly string Directory = Path.GetDirectoryName(typeof(Mod).Assembly.Location);
    private readonly CancellationTokenSource stop = new();
    private volatile bool enabled = true;
    private Thread worker;

    public void Start(IModLoaderV1 loader) => StartWorker(null);
    public void StartEx(IModLoaderV1 loader, IModConfigV1 config) => StartWorker(config?.ModVersion);

    private void StartWorker(string version)
    {
        if (worker != null || !string.Equals(Path.GetFileName(Environment.ProcessPath), "FFVIII.exe",
                StringComparison.OrdinalIgnoreCase)) return;

        Log("Reloaded II started FFVIII Field Accessibility. Mod version " + (version ?? "unavailable") + ".");
        worker = new Thread(() => GameNavigation.Run(Directory, Log, () => enabled, stop.Token))
        {
            Name = "FFVIII field navigation",
            IsBackground = true
        };
        worker.Start();
    }

    public void Suspend() => enabled = false;
    public void Resume() => enabled = true;
    public bool CanSuspend() => true;
    public bool CanUnload() => false;
    public Action Disposing => Unload;

    public void Unload()
    {
        stop.Cancel();
        worker?.Join(1200);
    }

    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(Directory, "field-navigation.log"),
                DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz") + " " + message + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
