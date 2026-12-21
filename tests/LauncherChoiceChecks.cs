using System;
using System.Collections.Generic;
using Ff8.Launcher.Proton;

// The Proton starter's choice of launcher bytes. The stock launcher is game code and never in
// the repository, so these checks name stand-in bytes by the real launchers' hashes.
internal static class LauncherChoiceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        byte[] stock = { 1 }, patched = { 2 }, unknown = { 3 }, wrongPatch = { 4 };
        var hashes = new Dictionary<byte[], string>
        {
            [stock] = LauncherPatcher.StockSha256,
            [patched] = LauncherPatcher.PatchedSha256,
            [unknown] = "1111111111111111111111111111111111111111111111111111111111111111",
            [wrongPatch] = "2222222222222222222222222222222222222222222222222222222222222222",
        };
        string Hash(byte[] data) => hashes[data];
        var log = new List<string>();
        int patches = 0;
        byte[] Choose(byte[] launcher, Func<byte[], byte[]> patch)
        {
            log.Clear();
            return LauncherChoice.Choose(launcher, bytes => { patches++; return patch(bytes); }, log.Add, Hash);
        }

        check(Choose(stock, _ => patched) == patched && patches == 1 && log.Count == 1 &&
              log[0].Contains("nothing was written"),
            "The stock launcher is patched in memory and the patched bytes run");
        patches = 0;
        check(Choose(patched, _ => throw new InvalidOperationException()) == patched && patches == 0,
            "A launcher the Windows setup already patched runs as it is, without patching again");
        check(Choose(unknown, _ => patched) == unknown && patches == 0 &&
              log[0].Contains(hashes[unknown]),
            "An unknown launcher build runs unchanged and the log names its hash");
        check(Choose(stock, _ => wrongPatch) == stock && log[0].Contains("differs"),
            "A patch result that differs from the Windows setup's launcher is not run");
        check(Choose(stock, _ => throw new InvalidOperationException("broken")) == stock &&
              log[0].Contains("broken"),
            "A failed patch starts the stock launcher and logs why");
    }
}
