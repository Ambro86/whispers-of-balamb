# Whispers of Balamb on Linux (Steam with Proton)

Whispers of Balamb is a Windows mod. Linux players install it from the Accessibility Mod Manager for Linux, version 2.0.20 or newer, which runs Windows mods through Steam's Proton. Each release has a separate **Proton package** (`…-beta-proton.zip`, the release's `linuxPackage` in the catalog). The manager selects it automatically on Linux. Windows players can choose the Windows ZIP or install through Amethyst. This page explains what the Proton package does, what you need and what has been tested.

## Why there is a separate Proton package

The manager on Linux installs a Proton package by copying files, checking their hashes and adding one launch text to the game's Steam launch options. It runs no setup scripts there. Four things in the Windows packages need something else under Proton, and the Proton package handles each of them itself, so the manager needs no change for this game:

| Windows packages | Proton package |
|---|---|
| `Prepare.ps1` patches your own `FFVIII_LAUNCHER.exe` and the patched copy replaces it. | `Ff8.Launcher.Proton.exe` is started in the launcher's place. It checks the stock launcher's hash, applies the same patch in memory, checks the result is byte for byte the Windows setup's launcher, and runs it. `FFVIII_LAUNCHER.exe` on disk is never changed, and no game file is shipped. |
| The game needs the Windows x86 .NET 9 runtime installed on the PC. | The package names Microsoft's x86 .NET 9 Desktop Runtime. The manager downloads it from Microsoft, checks its SHA-512 and installs it in the game's Wine prefix, where `dinput8.dll` looks as on Windows. It stays there after uninstalling the mod. |
| The Reloaded II profile names the absolute path of your `FFVIII.exe`. | The profile says `FFVIII.exe`, meaning the game beside the `Reloaded-II` folder. The manager only copies files, and Proton runs the game from drive `S:` while other tools name it through `Z:`; the field host now compares absolute paths as files, so both work. |
| Prism 0.18.0 (x86). | Prism 1.0 (x86), see below. |

Steam starts `FFVIII_LAUNCHER.exe`, not `FFVIII.exe`. The manager's launch wrapper only acts when the game's catalog executable appears in Steam's command, so the catalog names `FFVIII_LAUNCHER.exe` (`packaging/game.json`). The wrapper replaces it with `Ff8.Launcher.Proton.exe`, passes the launcher's path, and adds the Wine setting `dinput8=n,b`, which makes Wine load the mod's `dinput8.dll` (the Reloaded II bootstrap) instead of its own. The launcher starts `FFVIII.exe` as usual, and the game inherits that setting.

## Why the Proton package carries Prism 1.0

Speech goes through [Prism](https://github.com/ethindp/prism). Final Fantasy VIII Remastered is a 32-bit game, so the mod uses a 32-bit (x86) `prism.dll`.

- Prism's Linux bridges (Orca, Speech Dispatcher, Spiel) exist only for 64-bit Windows programs. Prism publishes no 32-bit Windows builds at all; mod authors build x86 themselves.
- The one route a 32-bit Prism has to a Linux screen reader is NVDA's controller interface. [Linda](https://github.com/getlinda/linda), a port of NVDA to Linux, serves that interface inside the game's Wine prefix.
- Prism 0.18 cannot use it under Wine: its NVDA check calls `RpcMgmtInqIfIds`, which Wine only stubs, so NVDA is never found ([Prism issue #200](https://github.com/ethindp/prism/issues/200)). Prism 1.0.0-rc1 fixed this ("Probe NVDA controller interfaces when the server cannot list them").
- The Proton package uses Prism 1.0.0-rc1. Windows packages keep Prism 0.18.0. Both use the same mod build.

The mod's own code detects Wine (`ntdll` exports `wine_get_version`). On Windows it lets Prism choose exactly as before. Under Wine it asks only for backends a Linux player can hear: NVDA first, then Prism's Orca, Speech Dispatcher and Spiel bridges. It never falls back to Prism's own choice there, which would be UIA or Wine's SAPI: they accept text and nobody hears it. The logs (`FF8LauncherAccess/launcher.log`, `Reloaded-II/Mods/ff8.accessibility.field/field-navigation.log`) say `Wine detected: Prism speaks through NVDA.` when this works.

## What you need

- Final Fantasy VIII Remastered from Steam, build 8131267, started at least once with Proton (this creates its prefix in `steamapps/compatdata/1026680`).
- The Accessibility Mod Manager for Linux, 2.0.20 or newer. Older versions cannot install 32-bit .NET.
- Linda, running, with its Wine services set up in the game's prefix (step 2 below).

Nothing else: the manager installs .NET. There is no need for .NET for Linux, .NET Framework 4.8 (the launcher runs on Proton's Wine Mono) and no Python.

## Install

1. Start the game once from Steam and quit, then close it.
2. Set up Linda's NVDA services in the game's prefix once:
   `linda --setup-wine --wine-prefix "<Steam library>/steamapps/compatdata/1026680/pfx"`
3. In Steam, open the game's Properties, General, Launch Options, and enter this line, with your own user id instead of `<uid>` (the number `id -u` prints):

   ```
   WINE_HOST_XDG_RUNTIME_DIR=/run/user/<uid> PRESSURE_VESSEL_FILESYSTEMS_RO=/run/user/<uid>/linda %command%
   ```

   - `WINE_HOST_XDG_RUNTIME_DIR` tells Linda's helpers inside the prefix where Linda's `linda/wine-bridge.json` is.
   - `PRESSURE_VESSEL_FILESYSTEMS_RO` makes that folder visible, read-only, inside Steam's container.

   The manager puts its own launch text directly before `%command%` and keeps everything you wrote. You can also do this step after installing.
4. In the manager, enable the buu420 catalog and Beta releases, refresh Mods, find **Whispers of Balamb (Beta)** and choose Install. The manager may ask you to close Steam while it changes the launch options.

Start Linda, then start the game from Steam.

Uninstall from the manager. It removes the mod's files and only its own launch text; your Linda variables stay. Linda's setup stays in the prefix; `linda --unsetup-wine --wine-prefix …` removes it.

If you used the earlier hand installation or `install-linux.py` from a test build, remove that first (restore the original `FFVIII_LAUNCHER.exe` and delete the mod files), so the manager does not find files it does not own.

## Verification for 0.1.237

This beta uses an x86 MSVC build of Prism 1.0.0-rc1 on Proton. During 0.1.234 testing on Windows, both Prism builds initialized with NVDA and the Proton starter applied the launcher patch in memory. The result matched the Windows launcher byte for byte. A live Steam and Linda session on Linux with this release is still unverified.

## Contributor tests before release

| Date | What | Result |
|---|---|---|
| 2026-12-21 | In the game, Proton Experimental (experimental-11.0-20261209), Linda's Wine services set up in the prefix, this source's launcher and field mod assemblies with a Prism 1.0.0-rc1 x86 build, installed by hand with the launcher patched on disk | both logs: `Wine detected: Prism speaks through NVDA.`, `Prism initialized. Backend: NVDA`; speech heard in the launcher and in the game |
| 2026-12-21 | The unchanged manager 2.0.17's own install code (catalog release with `linuxPackage`, `ProtonSteamInstallCoordinator`) on a Proton package built by `make-proton-package.py`, with stand-ins for Steam and the game folder | the Proton package is chosen and accepted; Steam's launch option becomes the user's Linda variables, then the manager's wrapper with `replaceExecutable`, `Ff8.Launcher.Proton.exe` and `dinput8=n,b`, then `%command%`; uninstall restores the launch option byte for byte and leaves only the original files. With the catalog naming `FFVIII.exe` the manager refuses the package, as expected |
| 2026-12-21 | The manager's real wrapper program and Steam's expanded command, ending in Wine (11.23) in a throwaway prefix with Proton's `S:` and `Z:` drives, a copy of the stock launcher | the wrapper passes `Z:\…\FFVIII_LAUNCHER.exe` to `Ff8.Launcher.Proton.exe`, which runs from `S:`; it patched the launcher in memory under Wine Mono to exactly `A72BD44E…3051` and ran it. That launcher then stopped where the stock one does without Steam and sound, which this test did not provide |
| 2026-12-21 | A stand-in `FFVIII.exe` (it only loads `dinput8.dll`) in that installed folder, with the wrapper's Wine setting, in a prefix with no .NET installed | (an earlier package that carried the runtime itself) `dinput8.dll` started the x86 .NET 9.0.23 runtime, the field host accepted the `FFVIII.exe` profile, and the field mod started (`Reloaded II loaded the FFVIII field mod from its portable profile.`). A `Z:` profile was accepted too; a profile for another file was refused. The 0.1.231 host refused both forms, and the 0.1.231 bootstrap found no runtime |
| 2026-12-21 | This package with manager 2.0.20's install code and real Proton 11.0, in a throwaway prefix with a stand-in `FFVIII.exe` | the manager downloaded and installed the x86 .NET Desktop Runtime 9.0.23; `dinput8.dll` found it and the field mod started. With that .NET folder moved away it did not start (`Path not found`). Uninstalling restored the launch option and the game folder |
| 2026-12-21 | `tests` (.NET 10 on Linux) and `packaging/linux/test_proton_packaging.py` | 329 checks and 11 tests pass |

The contributor’s table does not cover a full start through real Steam and Proton with the manager (the launcher window, the game and speech after a manager install); real Windows; a Prism 1.0 x86 or `dinput8.dll` built with MSVC (the tests used clang-cl builds); Orca or Speech Dispatcher (no 32-bit bridge exists); the Steam Deck; Flatpak Steam.

## Known limits

- **Linda is required.** Orca-only users get no speech: Prism has no 32-bit Wine bridge to Orca or Speech Dispatcher. That would have to come from Prism.
- **Steam Deck:** not covered. Linda's helpers do not reach inside Steam's container there.
- **Silent NVDA without Linda:** under Wine, Prism 1.0's NVDA probe can report success even when nothing serves NVDA (Wine clears the call's error status). Then the log says `Prism speaks through NVDA` and nothing is heard. If that happens, check that Linda runs, that `linda --setup-wine` was done for this prefix and that the launch option has Linda's variables. For this 32-bit game nothing else could speak anyway.
- **Another launcher build:** if Steam updates `FFVIII_LAUNCHER.exe`, `Ff8.Launcher.Proton.exe` starts it without launcher accessibility and writes the reason to `FF8LauncherAccess/launcher.log`. The game itself still starts with the mod, as long as `FFVIII.exe` is still build 8131267.
