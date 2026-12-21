# Building Whispers of Balamb

Use 64-bit Windows, PowerShell 7, Visual Studio 2022 C++ with Win32 tools, CMake 3.20 or newer, the .NET Framework 4.8 developer pack and SDKs for .NET 8 and 9. The game is a 32-bit process. Install the x86 .NET 9 Runtime to run it. The launcher patcher uses Mono.Cecil and runs only during setup.

## Code checks

From the repository root run the following commands.

```powershell
dotnet run --project tests -c Release
cmake -S game/native -B build -G "Visual Studio 17 2022" -A Win32
cmake --build build --config Release --target ff8-navigation-tests
.\build\Release\ff8-navigation-tests.exe
```

These are offline checks. Live speech, controller behavior, timing and transitions require testing on a supported copy of the game.

## Build the package

Obtain [MinHook 1.3.4](https://github.com/TsudaKageyu/minhook/releases/tag/v1.3.4). Extract the [Windows beta ZIP](https://github.com/buu420/whispers-of-balamb/releases/tag/v0.1.233) to a separate folder. The ZIP supplies the pinned loader, x86 Prism, directional cues and finished narration. The launcher and game binaries come from the player at installation. The loader source version and patches are in [notices/Reloaded](notices/Reloaded/README.md).

Set the paths in the first three lines. Use a fresh output folder.

```powershell
$files = 'C:\build\beta\files'
$minhook = 'C:\build\minhook-1.3.4'
$out = 'C:\build\output'
$r = "$files\Reloaded-II"
$mod = "$r\Mods\ff8.accessibility.field"
Copy-Item -LiteralPath "$mod\descriptions-en.f8ad" -Destination game\descriptions
dotnet build launcher\Runtime -c Release -p:DebugType=none
dotnet build launcher\Patch -c Release -p:DebugType=none
$params = @{
  BlindSoldierLoader = "$r\Loader\X86"
  PrismLibrary = "$mod\prism.dll"
  ResonanceCueDirectory = "$mod\navigation"
  ExitCueBank = "$mod\navigation\field-exit.bin"
  ReloadedLicense = "$r\Licenses\Reloaded-II-LICENSE.txt"
  BlindSoldierSource = "$r\Licenses"
  MinHookSource = $minhook
}
.\game\Build-FieldMod.ps1 @params
$payload = (Get-Content game\artifacts\current-payload.txt -Raw).Trim()
.\packaging\Stage.ps1 -FieldPayload $payload -Destination "$out\staging\files"
python packaging\Finalize.py $out windows
```

For an Amethyst build, use a local checkout of the author catalog containing the entry from `packaging/game.json`. The author CLI builds a base ZIP. Finalization assigns the temporary launcher and profile to their real destinations and removes setup tools from the list of installed files. Python 3.11 or newer is recommended.

```powershell
amm-author package build --source "$out\staging\files" --project $catalog --game final-fantasy-viii-remastered --version 0.1.233 --output "$out\author.zip"
python packaging\Finalize.py $out amm
amm-author package validate --zip "$out\archives\WhispersOfBalamb-v0.1.233-beta-amm.zip" --project $catalog --game final-fantasy-viii-remastered --plugin buu420 --version 0.1.233
```

Test both packages on isolated installations before distributing. Check launcher rollback, conflicting proxies and unsupported versions. Keep the complete working game, installation receipts, personal settings, saves, media sources, model files and voice reference out of the repository and release assets.

## Linux package

The Windows ZIP and the Amethyst package keep Prism 0.18.0. The Linux ZIP is made from the finished Windows ZIP with a 32-bit Prism 1.0 that you build. [Linux support](LINUX.md) explains why. The Windows ZIP is only read, not changed.

```powershell
python packaging\linux\make-linux-package.py "$out\archives\WhispersOfBalamb-v0.1.231-beta-windows.zip" C:\build\prism-x86\bin\Release\prism.dll C:\build\prism-src
python packaging\linux\test_linux_packaging.py
```

The tool swaps both copies of `prism.dll`, replaces Prism's notices with those of the given source checkout, updates `Build\Inventory.json`, adds `install-linux.py` and `LINUX.md`, and leaves out `Install.cmd`, `Restore.cmd` and `Setup.ps1`. It refuses a Windows ZIP whose launcher or field mod predates Prism 1.0's config layout, a DLL that is not x86 or lacks one of the functions the mod binds, and the Prism already in the Windows ZIP. It prints the SHA-256 of the Prism it used; publish that with the release.

Prism publishes no 32-bit Windows builds. Build Prism 1.0 (currently [v1.0.0-rc1](https://github.com/ethindp/prism/tree/v1.0.0-rc1)) for Win32 with Visual Studio from an unmodified checkout:

```powershell
git clone --branch v1.0.0-rc1 https://github.com/ethindp/prism.git C:\build\prism-src
cmake -S C:\build\prism-src -B C:\build\prism-x86 -G "Visual Studio 17 2022" -A Win32 -DBUILD_SHARED_LIBS=ON -DPRISM_ENABLE_TESTS=OFF -DPRISM_ENABLE_DEMOS=OFF -DPRISM_ENABLE_SHIMS=OFF -DPRISM_ENABLE_GDK_SPEECH_BACKEND=OFF
cmake --build C:\build\prism-x86 --config Release
```

The mod binds only `prism.dll`; the shims (Tolk and other compatibility DLLs) are not needed. The Linux test on 2026-12-21 used a Prism 1.0.0-rc1 x86 built with clang-cl from the same tag and these options plus `-DPRISM_ENABLE_LEGACY_BACKENDS=ON` and `-DPRISM_ENABLE_ONECORE_BACKEND=OFF` (clang has no 32-bit C++ coroutines). An MSVC build has not been tested yet. Check the result is PE32 x86 and that its CRT is linked statically (Prism's default as a top-level project), so no Visual C++ runtime has to be shipped.
