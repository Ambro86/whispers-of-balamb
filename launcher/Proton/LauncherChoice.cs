using System;

namespace Ff8.Launcher.Proton;

/// <summary>Decides which launcher bytes the Proton starter runs. Tested in tests/.</summary>
internal static class LauncherChoice
{
    /// <summary>
    /// The stock Steam launcher gets the accessibility hooks, and the result must be byte for
    /// byte what the Windows setup installs. A launcher the Windows setup already patched runs
    /// as it is. Anything else (a game update, another mod) runs unchanged, so the game still
    /// starts, and the log says why the launcher is silent.
    /// </summary>
    internal static byte[] Choose(byte[] launcher, Func<byte[], byte[]> patch, Action<string> log,
        Func<byte[], string> sha256 = null)
    {
        // Tests give their own hash function: the stock launcher is game code and never in the repo.
        sha256 ??= LauncherPatcher.Sha256;
        string hash = sha256(launcher);
        if (hash == LauncherPatcher.PatchedSha256)
        {
            log("The launcher was already patched by the Windows setup; starting it as it is.");
            return launcher;
        }
        if (hash != LauncherPatcher.StockSha256)
        {
            log("FFVIII_LAUNCHER.exe is not the Steam build 8131267 launcher (SHA-256 " + hash +
                "). Starting it without launcher accessibility.");
            return launcher;
        }

        byte[] patched;
        try
        {
            patched = patch(launcher);
        }
        catch (Exception error)
        {
            log("Could not patch the launcher in memory. Starting it without launcher accessibility. " + error);
            return launcher;
        }
        string patchedHash = sha256(patched);
        if (patchedHash != LauncherPatcher.PatchedSha256)
        {
            log("The launcher patched in memory differs from the Windows setup's result (SHA-256 " +
                patchedHash + "). Starting it without launcher accessibility.");
            return launcher;
        }
        log("Patched the stock launcher in memory; nothing was written to the game folder.");
        return patched;
    }
}
