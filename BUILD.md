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

Obtain [MinHook 1.3.4](https://github.com/TsudaKageyu/minhook/releases/tag/v1.3.4). Extract the [Windows beta ZIP](https://github.com/buu420/whispers-of-balamb/releases/tag/v0.1.235) to a separate folder. The ZIP supplies the pinned loader, x86 Prism, directional cues and finished narration. The launcher and game binaries come from the player at installation. The loader source version and patches are in [notices/Reloaded](notices/Reloaded/README.md).

Set the paths in the first three lines. Use a fresh output folder.

```powershell
$files = 'C:\build\beta\files'
$minhook = 'C:\build\minhook-1.3.4'
$out = 'C:\build\output'
$r = "$files\Reloaded-II"
$mod = "$r\Mods\ff8.accessibility.field"
Copy-Item -LiteralPath "$mod\descriptions-en.f8ad" -Destination game\descriptions
# The launcher sources are unchanged since the Proton merge. For 0.1.235
# reproduce the 0.1.234 binaries so existing developer installs match.
$launcherRev = '7007e549e581a9f61b250ce4f3c84c19f7c1309b'
git diff --exit-code $launcherRev -- launcher
if ($LASTEXITCODE) { throw 'Check launcher changes before reusing the release revision.' }
dotnet build launcher\Runtime -c Release -p:DebugType=none "-p:SourceRevisionId=$launcherRev"
dotnet build launcher\Patch -c Release -p:DebugType=none "-p:SourceRevisionId=$launcherRev"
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
amm-author package build --source "$out\staging\files" --project $catalog --game final-fantasy-viii-remastered --version 0.1.235 --output "$out\author.zip"
python packaging\Finalize.py $out amm
amm-author package validate --zip "$out\archives\WhispersOfBalamb-v0.1.235-beta-amm.zip" --project $catalog --game final-fantasy-viii-remastered --plugin buu420 --version 0.1.235
```

Test both packages on isolated installations before distributing. Check launcher rollback, conflicting proxies and unsupported versions. Keep the complete working game, installation receipts, personal settings, saves, media sources, model files and voice reference out of the repository and release assets.

## Linux (Proton) package

The Windows ZIP and the Amethyst package keep Prism 0.18.0. The Proton package, which the Accessibility Mod Manager installs on Linux, is made from the finished Amethyst ZIP with a 32-bit Prism 1.0 that you build and the Proton launcher starter. [Linux support](LINUX.md) explains each part. The Amethyst ZIP is only read, not changed.

```powershell
dotnet build launcher\Proton -c Release -p:DebugType=none "-p:SourceRevisionId=$launcherRev"
python packaging\linux\make-proton-package.py "$out\archives\WhispersOfBalamb-v0.1.235-beta-amm.zip" C:\build\prism-x86\bin\Release\prism.dll C:\build\prism-src launcher\Proton\bin\Release\net48
python packaging\linux\test_proton_packaging.py
```

The tool writes `…-beta-proton.zip` with its own manifest (`targetPlatform` `proton`, `protonLaunch` with `replaceExecutable`, `Ff8.Launcher.Proton.exe` and `dinput8=n,b`). It leaves out `Prepare.ps1` and `Build\`, swaps both copies of `prism.dll`, replaces Prism's notices with those of the given source checkout, names the x86 .NET 9 Desktop Runtime for the manager to install, and adds the starter and Mono.Cecil, a Reloaded II profile with `AppLocation` `FFVIII.exe` and `LINUX.md`. It refuses an Amethyst ZIP whose assemblies predate Linux support, a Prism DLL that is not x86, lacks one of the functions the mod binds or is the Windows packages' Prism. It prints the Prism hash and the package's SHA-256.

Publish the package with the release and add it to the catalog release as `linuxPackage` with `targetPlatform` `proton`, its URL and SHA-256. The game entry's `exeName` must be `FFVIII_LAUNCHER.exe` (as in `packaging/game.json`), because that is what Steam starts and what the manager's launch wrapper looks for. To move to a newer runtime patch, update the version and the installer's SHA-512 in `make-proton-package.py` from Microsoft's `release-metadata/9.0/releases.json`.

Prism publishes no 32-bit Windows builds. Build Prism 1.0 (currently [v1.0.0-rc1](https://github.com/ethindp/prism/tree/v1.0.0-rc1)) for Win32 with Visual Studio from an unmodified checkout:

```powershell
git clone --branch v1.0.0-rc1 https://github.com/ethindp/prism.git C:\build\prism-src
cmake -S C:\build\prism-src -B C:\build\prism-x86 -G "Visual Studio 17 2022" -A Win32 -DBUILD_SHARED_LIBS=ON -DPRISM_ENABLE_TESTS=OFF -DPRISM_ENABLE_DEMOS=OFF -DPRISM_ENABLE_SHIMS=OFF -DPRISM_ENABLE_GDK_SPEECH_BACKEND=OFF -DPRISM_ENABLE_LEGACY_BACKENDS=ON -DPRISM_ENABLE_ONECORE_BACKEND=OFF
cmake --build C:\build\prism-x86 --config Release
```

The mod uses `prism.dll` directly. You can omit the Tolk and other compatibility DLLs. The contributor tested a clang-cl build on Linux. Both builds use `-DPRISM_ENABLE_LEGACY_BACKENDS=ON` and `-DPRISM_ENABLE_ONECORE_BACKEND=OFF` (clang has no 32-bit C++ coroutines). The 0.1.235 Proton package uses MSVC. Its x86 exports and configuration were checked on Windows. Live testing with Linda on Linux is still needed for this build. Check the result is PE32 x86 and that its CRT is linked statically (Prism's default as a top-level project), so no Visual C++ runtime has to be shipped.
