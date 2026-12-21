# Whispers of Balamb on Linux (Steam with Proton)

Whispers of Balamb is a Windows mod. Under Steam's Proton it runs with a separate **Linux ZIP** (`…-beta-linux.zip`) and the `install-linux.py` script in it. This page explains what that package does, what you need and what has been tested.

## Why there is a separate Linux ZIP

Speech goes through [Prism](https://github.com/ethindp/prism). Final Fantasy VIII Remastered is a 32-bit game, so the mod uses a 32-bit (x86) `prism.dll`.

- Prism's Linux bridges (Orca, Speech Dispatcher, Spiel) exist only for 64-bit Windows programs. Prism publishes no 32-bit Windows builds at all; mod authors build x86 themselves.
- The one route a 32-bit Prism has to a Linux screen reader is NVDA's controller interface. [Linda](https://github.com/getlinda/linda), a port of NVDA to Linux, serves that interface inside the game's Wine prefix.
- Prism 0.18 cannot use it under Wine: its NVDA check calls `RpcMgmtInqIfIds`, which Wine only stubs, so NVDA is never found ([Prism issue #200](https://github.com/ethindp/prism/issues/200)). Prism 1.0.0-rc1 fixed this ("Probe NVDA controller interfaces when the server cannot list them").
- Prism 1.0 is still a pre-release and has not been tested with this mod on Windows. So the Windows ZIP keeps Prism 0.18.0, and only the Linux ZIP carries Prism 1.0. Both use the same mod build. Once Prism 1.0 is final and tested on Windows, one Prism can serve both again.

The mod's own code detects Wine (`ntdll` exports `wine_get_version`). On Windows it lets Prism choose exactly as before. Under Wine it asks only for backends a Linux player can hear: NVDA first, then Prism's Orca, Speech Dispatcher and Spiel bridges. It never falls back to Prism's own choice there, which would be UIA or Wine's SAPI: they accept text and nobody hears it. The logs (`FF8LauncherAccess/launcher.log`, `Reloaded-II/Mods/ff8.accessibility.field/field-navigation.log`) say `Wine detected: Prism speaks through NVDA.` when this works.

## What you need

- Final Fantasy VIII Remastered from Steam, build 8131267, started at least once with Proton (this creates its prefix in `steamapps/compatdata/1026680`).
- Linda, running, with its Wine services set up in the game's prefix (step 3 below).
- Python 3 and the .NET runtime for Linux, version 9 or newer (`dotnet`; on most distributions the package `dotnet-runtime`). It is used once, to patch the Steam launcher the same way the Windows setup does.
- The Windows x86 .NET 9 runtime inside the game's prefix (step 2). .NET Framework 4.8 is not needed: the launcher runs on Proton's Wine Mono.

The Accessibility Mod Manager cannot install this mod on Linux. It refuses Windows setup scripts such as `Prepare.ps1` under Proton, and it supplies the .NET runtime and Prism bridges only for 64-bit games.

## Install

Close the game. Extract the Linux ZIP outside the game folder and open a terminal in the extracted folder.

1. `python3 install-linux.py status` shows what is found and what is missing.
2. `python3 install-linux.py install-dotnet` downloads Microsoft's `dotnet-runtime-9.0.23-win-x86.exe`, checks it against Microsoft's published SHA-512 and the SHA-256 Amethyst uses, and runs it with the game's own Proton (`/install /quiet /norestart`). It asks before changing anything.
3. Set up Linda's NVDA services in the game's prefix once:
   `linda --setup-wine --wine-prefix "<Steam library>/steamapps/compatdata/1026680/pfx"`
   (`status` and `install` print the exact path.)
4. `python3 install-linux.py install` checks the game build, the package files and the original launcher, patches the launcher, writes the Reloaded II profile and copies the mod. It asks first. Use `--game "<folder>"` if the game is not found automatically.
5. In Steam, open the game's Properties, General, Launch Options, and enter the line `install` prints. It looks like this, with your own user id instead of `<uid>` (the number `id -u` prints):

   ```
   WINEDLLOVERRIDES="dinput8=n,b" WINE_HOST_XDG_RUNTIME_DIR=/run/user/<uid> PRESSURE_VESSEL_FILESYSTEMS_RO=/run/user/<uid>/linda %command%
   ```

   - `WINEDLLOVERRIDES="dinput8=n,b"` makes Wine load the mod's `dinput8.dll` (the Reloaded II bootstrap) instead of its own.
   - `WINE_HOST_XDG_RUNTIME_DIR` tells Linda's helpers inside the prefix where Linda's `linda/wine-bridge.json` is.
   - `PRESSURE_VESSEL_FILESYSTEMS_RO` makes that folder visible, read-only, inside Steam's container.

Start Linda, then start the game from Steam.

To remove the mod, run `python3 install-linux.py remove` and clear the launch option. It restores the original launcher and every file it replaced. The .NET runtime and Linda's setup stay in the prefix; `linda --unsetup-wine --wine-prefix …` removes Linda's part.

### What install-linux.py does differently from Install.cmd

It is a port of `Setup.ps1` and `Prepare.ps1`, with the same hashes and the same receipt (`WhispersOfBalamb/Standalone/installed.json`) and backups. One thing is specific to Proton: the field host compares the profile's `AppLocation` with the running `FFVIII.exe` path exactly. Proton maps the Steam library that holds the game to drive `S:` (its "gamedrive" option), so the game runs as `S:\steamapps\common\FINAL FANTASY VIII Remastered\FFVIII.exe`, not `Z:\…`. A profile with the `Z:` path was refused ("The Reloaded application profile is for a different game copy."). The script reads the prefix's `dosdevices` and uses the drive Wine itself would choose, which is why the game must have been started once first.

## Tested

| Date | What | Result |
|---|---|---|
| 2026-12-21 | In the game, Proton Experimental (experimental-11.0-20261209), Linda's Wine services set up in the prefix, this source's launcher and field mod assemblies with a Prism 1.0.0-rc1 x86 build | both logs: `Wine detected: Prism speaks through NVDA.`, `Prism initialized. Backend: NVDA`; speech heard in the launcher and in the game |
| 2026-12-21 | `PrismNativeSpeaker` under Wine 11.23 and Wine Mono, against Prism 0.18.0 x86 and Prism 1.0.0-rc1 x86, no speech | 0.18.0: config version 3 accepted, no Linux backend (NVDA not found under Wine, as described above); 1.0.0-rc1: config version 4 accepted, NVDA chosen |
| 2026-12-21 | `install-linux.py` install, reinstall and remove against a copy of the needed game files | launcher patched to the expected hash with Linux .NET 10; profile path `S:\…`; remove restored the original files |
| 2026-12-21 | `install-linux.py install-dotnet` with a throwaway Proton Experimental prefix (outside Steam) | installer verified, .NET 9.0.23 x86 installed in the prefix |
| 2026-12-17 | The launcher patch with Linux `dotnet` on a real installation | byte-identical to the Windows result (`A72BD44E…3051`) |

Not tested: Prism 1.0 on real Windows; a Prism 1.0 x86 built with MSVC (the test used a clang-cl build); Orca or Speech Dispatcher (no 32-bit bridge exists); the Steam Deck; Flatpak Steam.

## Known limits

- **Linda is required.** Orca-only users get no speech: Prism has no 32-bit Wine bridge to Orca or Speech Dispatcher. That would have to come from Prism.
- **Steam Deck:** not covered. Linda's helpers do not reach inside Steam's container there.
- **Silent NVDA without Linda:** under Wine, Prism 1.0's NVDA probe can report success even when nothing serves NVDA (Wine clears the call's error status). Then the log says `Prism speaks through NVDA` and nothing is heard. If that happens, check that Linda runs and that `linda --setup-wine` was done for this prefix. For this 32-bit game nothing else could speak anyway.
