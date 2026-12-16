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

Obtain [MinHook 1.3.4](https://github.com/TsudaKageyu/minhook/releases/tag/v1.3.4). Extract the [Windows beta ZIP](https://github.com/buu420/whispers-of-balamb/releases/tag/v0.1.218) to a separate folder. The ZIP supplies the pinned loader, x86 Prism, directional cues and finished narration. The launcher and game binaries come from the player at installation. The loader source version and patches are in [notices/Reloaded](notices/Reloaded/README.md).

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
amm-author package build --source "$out\staging\files" --project $catalog --game final-fantasy-viii-remastered --version 0.1.218 --output "$out\author.zip"
python packaging\Finalize.py $out amm
amm-author package validate --zip "$out\archives\WhispersOfBalamb-v0.1.218-beta-amm.zip" --project $catalog --game final-fantasy-viii-remastered --plugin buu420 --version 0.1.218
```

Test both packages on isolated installations before distributing. Check launcher rollback, conflicting proxies and unsupported versions. Keep the complete working game, installation receipts, personal settings, saves, media sources, model files and voice reference out of the repository and release assets.
