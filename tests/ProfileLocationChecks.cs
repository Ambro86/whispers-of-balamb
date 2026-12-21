using System;
using System.Collections.Generic;
using Ff8.Shared;

// The field host's profile check. The real file identity call needs Windows or Wine, so these
// checks give SameFile a table of identities, the way Wine reports one file under two drives.
internal static class ProfileLocationChecks
{
    private const string AppId = "ffviii.exe";
    private const string SteamDrive = @"S:\steamapps\common\FINAL FANTASY VIII Remastered\FFVIII.exe";
    private const string RootDrive = @"Z:\mnt\games\SteamLibrary\steamapps\common\FINAL FANTASY VIII Remastered\FFVIII.exe";
    private const string OtherCopy = @"Z:\home\player\FF8 backup\FFVIII.exe";

    internal static void Run(Action<bool, string> check)
    {
        var game = new SameFile.Identity(0, 0xA6D762, 5_000_000, 133_000_000_000_000_000);
        var identities = new Dictionary<string, SameFile.Identity?>(StringComparer.OrdinalIgnoreCase)
        {
            [SteamDrive] = game,
            [RootDrive] = game,
            [OtherCopy] = new SameFile.Identity(0, 0xB00000, 5_000_000, 133_000_000_000_000_000),
        };
        int lookups = 0;
        SameFile.Identity? Lookup(string path)
        {
            lookups++;
            return identities.TryGetValue(path, out var identity) ? identity : null;
        }
        bool Same(string left, string right) => SameFile.Check(left, right, Lookup);
        bool Names(string location, string running) =>
            ProfileLocation.NamesRunningGame(location, running, AppId, Same);

        check(Names(SteamDrive, SteamDrive), "A profile written with the running path is accepted as before");
        check(Names(SteamDrive.ToUpperInvariant(), SteamDrive), "The path comparison still ignores letter case");
        lookups = 0;
        Names(SteamDrive, SteamDrive);
        check(lookups == 0, "An identical path is accepted without opening the file, as on Windows before");
        check(Names(RootDrive, SteamDrive), "A Z: profile is accepted when Proton runs the same FFVIII.exe from S:");
        check(!Names(OtherCopy, SteamDrive), "A profile naming another game copy is still refused");
        check(!Names(@"Z:\missing\FFVIII.exe", SteamDrive), "A profile naming a missing file is refused");
        check(Names("FFVIII.exe", SteamDrive), "The Proton package's AppLocation FFVIII.exe names the game beside Reloaded-II");
        check(Names("ffviii.EXE", RootDrive), "The bare game name is matched without regard to case");
        check(!Names(@"..\FFVIII.exe", SteamDrive), "A relative path that leaves the game folder is refused");
        check(!Names(@"Game\FFVIII.exe", SteamDrive), "A relative path other than the bare game name is refused");
        check(!Names("FFVIII_LAUNCHER.exe", SteamDrive), "A bare name other than the game is refused");
        check(!Names("", SteamDrive), "An empty AppLocation is refused");
        check(!Names("FFVIII.exe", @"S:\steamapps\common\Other\Game.exe"), "The bare name only fits when FFVIII.exe is running");
        check(ProfileLocation.IsWindowsRooted(@"\\server\share\FFVIII.exe") &&
              ProfileLocation.IsWindowsRooted("C:FFVIII.exe") &&
              !ProfileLocation.IsWindowsRooted("FFVIII.exe"),
            "Drive, UNC and bare paths are told apart with Windows rules on any host");
    }
}
