#nullable enable
using System;

namespace Ff8.Shared;

/// <summary>
/// Decides whether the portable Reloaded II profile's AppLocation names the running game.
/// </summary>
/// <remarks>
/// The Windows setup writes the absolute path of the player's FFVIII.exe. The Proton package
/// is installed by the Accessibility Mod Manager, which copies files and cannot write a
/// player's path into a file, so it ships AppLocation "FFVIII.exe": the FFVIII.exe beside this
/// Reloaded-II folder. The caller has already checked that the game folder is the one that
/// holds the running program, so that form always names this copy.
/// An absolute AppLocation is compared as a file, not as text. Under Proton the game runs
/// from drive S: while other tools name it through Z:, and both are the same file.
/// </remarks>
internal static class ProfileLocation
{
    internal static bool NamesRunningGame(string appLocation, string runningExecutable,
        string appId, Func<string, string, bool> sameFile)
    {
        if (string.IsNullOrEmpty(appLocation) || string.IsNullOrEmpty(runningExecutable)) return false;
        if (!IsWindowsRooted(appLocation))
        {
            // Only the bare file name, never a relative path that could leave the game folder.
            return string.Equals(appLocation, appId, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(FileName(runningExecutable), appId, StringComparison.OrdinalIgnoreCase);
        }
        return sameFile(appLocation, runningExecutable);
    }

    // Path.IsPathRooted follows the host's rules; these profiles always hold Windows paths,
    // and the tests run on Linux too.
    internal static bool IsWindowsRooted(string path) =>
        path.Length > 0 && (path[0] == '\\' || path[0] == '/' ||
                            path.Length >= 2 && path[1] == ':');

    private static string FileName(string path)
    {
        int slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
        return slash < 0 ? path : path.Substring(slash + 1);
    }
}
