using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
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
    private Thread writer;
    private readonly BlockingCollection<string> messages = new(2048);

    public void Start(IModLoaderV1 loader) => StartWorker(null);
    public void StartEx(IModLoaderV1 loader, IModConfigV1 config) => StartWorker(config?.ModVersion);

    private void StartWorker(string version)
    {
        if (worker != null || !string.Equals(Path.GetFileName(Environment.ProcessPath), "FFVIII.exe",
                StringComparison.OrdinalIgnoreCase)) return;

        writer = new Thread(WriteLog) { Name = "FFVIII navigation log", IsBackground = true };
        writer.Start();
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
        messages.CompleteAdding();
        writer?.Join(800);
    }

    // A disk flush can outlast the native movement lease. Keep both speech
    // and movement responsive even on a busy drive, without extending it.
    private void Log(string message)
    {
        try
        {
            messages.TryAdd(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz") + " " + message);
        }
        catch (InvalidOperationException) { } // Shutdown raced a final callback.
    }

    private void WriteLog()
    {
        string path = Path.Combine(Directory, "field-navigation.log");
        var batch = new StringBuilder();
        foreach (string first in messages.GetConsumingEnumerable())
        {
            batch.Clear().AppendLine(first);
            while (batch.Length < 16384 && messages.TryTake(out string next)) batch.AppendLine(next);
            try { File.AppendAllText(path, batch.ToString()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
