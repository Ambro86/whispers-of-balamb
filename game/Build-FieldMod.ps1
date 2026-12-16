[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $BlindSoldierLoader,
    [Parameter(Mandatory)][string] $PrismLibrary,
    [Parameter(Mandatory)][string] $ResonanceCueDirectory,
    [Parameter(Mandatory)][string] $ExitCueBank,
    [Parameter(Mandatory)][string] $ReloadedLicense,
    [Parameter(Mandatory)][string] $BlindSoldierSource,
    [Parameter(Mandatory)][string] $MinHookSource,
    [string] $NativeBootstrap,
    [string] $MenuCapture,
    [string] $AccessOptions
)
$ErrorActionPreference = 'Stop'

$artifacts = Join-Path $PSScriptRoot 'artifacts'
$native = Join-Path $artifacts 'native'
$minHookLicense = Join-Path (Get-Item -LiteralPath $MinHookSource).FullName 'LICENSE.txt'
if (!(Test-Path -LiteralPath $minHookLicense -PathType Leaf)) { throw 'MinHook source must include its license.' }
if (!$NativeBootstrap -or !$MenuCapture -or !$AccessOptions) {
    $targets = @()
    if (!$AccessOptions) { $targets += 'ff8-access-options' }
    if (!$NativeBootstrap) { $targets += 'dinput8' }
    if (!$MenuCapture) { $targets += 'ff8-menu-capture' }
    cmake -S (Join-Path $PSScriptRoot 'native') -B $native -G 'Visual Studio 17 2022' -A Win32 "-DFF8_MINHOOK_SOURCE=$MinHookSource"
    if ($LASTEXITCODE -ne 0) { throw 'Could not configure the FFVIII native components.' }
    cmake --build $native --config Release --parallel 2 --target @targets
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the FFVIII native components.' }
}
if (!$NativeBootstrap) {
    $NativeBootstrap = Join-Path $native 'Release\dinput8.dll'
}
if (!$MenuCapture) {
    $MenuCapture = Join-Path $native 'Release\ff8-menu-capture.dll'
}
if (!$AccessOptions) {
    $AccessOptions = Join-Path $native 'Release\ff8-access-options.dll'
}
dotnet build (Join-Path $PSScriptRoot 'Ff8.Accessibility.Reloaded.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Could not build the FFVIII field mod.' }
dotnet build (Join-Path $PSScriptRoot 'Host\Ff8.FieldHost.csproj') -c Release --nologo "-p:ReloadedSdk=$BlindSoldierLoader"
if ($LASTEXITCODE -ne 0) { throw 'Could not build the portable Reloaded II host.' }

$stage = [IO.Directory]::CreateDirectory((Join-Path $artifacts ('field-payload-' + [Guid]::NewGuid().ToString('N')))).FullName
$packageRoot = Join-Path $stage 'Reloaded-II'
$mods = Join-Path $packageRoot 'Mods\ff8.accessibility.field'
$audio = Join-Path $mods 'navigation'
$loader = Join-Path $packageRoot 'Loader\X86'
$license = Join-Path $packageRoot 'Licenses'
$output = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows'
foreach ($directory in @($audio,$loader,$license)) { [void][IO.Directory]::CreateDirectory($directory) }

$sounds = [ordered]@{
    'route-beacon.bin' = @{ Path = (Join-Path $ResonanceCueDirectory 'route-beacon.bin'); Hash = '83C424C36A3EAF237BEB72BCAB5494B55052FC442F461B0D40BB1BA89AAE7BD4' }
    'field-npc.bin' = @{ Path = (Join-Path $ResonanceCueDirectory 'field-npc.bin'); Hash = 'D774A018846E764EF576963EBC0753342EACC704FE7DABE7390EE81192288729' }
    'field-interactable.bin' = @{ Path = (Join-Path $ResonanceCueDirectory 'field-interactable.bin'); Hash = 'D20417FD8507097A02161CA6AAD29EBCB0BED06183C916D7C50621304A448A94' }
    'field-exit.bin' = @{ Path = $ExitCueBank; Hash = '2EF14640E934C986993B6A5DF15A24536A3A0933FD9B920BCBB0B8EAC90CDC14' }
}
foreach ($cue in $sounds.GetEnumerator()) {
    if ((Get-FileHash -LiteralPath $cue.Value.Path).Hash -ne $cue.Value.Hash) {
        throw "The directional bank does not match the verified cue. $($cue.Key)"
    }
    Copy-Item -LiteralPath $cue.Value.Path -Destination (Join-Path $audio $cue.Key)
}

$loaderHash = (Get-FileHash -LiteralPath (Join-Path $BlindSoldierLoader 'Reloaded.Mod.Loader.dll')).Hash
if ($loaderHash -ne '9910FED400FFAE2CEFA45427E897981E45688660A54BB97B568467AD4ABE7757') {
    throw 'The package requires the verified Blind Soldier x86 Reloaded II 1.30.3 loader.'
}
$loaderFiles = @(
    'Colorful.Console.dll','DelayInjectHooks.json','Indieteur.SAMAPI.dll','Indieteur.VDFAPI.dll','McMaster.NETCore.Plugins.dll',
    'Reloaded.Memory.dll','Reloaded.Mod.Interfaces.dll','Reloaded.Mod.Loader.deps.json',
    'Reloaded.Mod.Loader.dll','Reloaded.Mod.Loader.IO.dll','Reloaded.Mod.Loader.runtimeconfig.json'
)
foreach ($relative in $loaderFiles) {
    $destination = Join-Path $loader $relative
    [void][IO.Directory]::CreateDirectory((Split-Path $destination -Parent))
    Copy-Item -LiteralPath (Join-Path $BlindSoldierLoader $relative) -Destination $destination
}

$proxy = (Get-Item -LiteralPath $NativeBootstrap).FullName
$hostOutput = Join-Path $PSScriptRoot 'Host\bin\Release\net9.0-windows'
foreach ($file in @('Ff8.FieldHost.dll','Ff8.FieldHost.deps.json')) {
    Copy-Item -LiteralPath (Join-Path $hostOutput $file) -Destination (Join-Path $loader $file)
}
foreach ($file in @($proxy,$PrismLibrary,$MenuCapture,$AccessOptions)) {
    $buffer = [IO.File]::ReadAllBytes($file)
    $pe = [BitConverter]::ToInt32($buffer, 0x3c)
    if ([BitConverter]::ToUInt32($buffer, $pe) -ne 0x4550 -or [BitConverter]::ToUInt16($buffer, $pe + 4) -ne 0x014c) {
        throw "Expected a 32-bit Windows DLL. $file"
    }
}

foreach ($relative in @('ModConfig.json','Ff8.Accessibility.Reloaded.dll',
        'Ff8.Accessibility.Reloaded.deps.json','NAudio.Core.dll','NAudio.WinMM.dll')) {
    Copy-Item -LiteralPath (Join-Path $output $relative) -Destination (Join-Path $mods $relative)
}
Copy-Item -LiteralPath $PrismLibrary -Destination (Join-Path $mods 'prism.dll')
Copy-Item -LiteralPath $MenuCapture -Destination (Join-Path $mods 'ff8-menu-capture.dll')
Copy-Item -LiteralPath $AccessOptions -Destination (Join-Path $mods 'ff8-access-options.dll')
foreach ($file in @('descriptions-en.f8ad','AudioDescriptions.txt')) {
    $sourceFile = Join-Path $PSScriptRoot "descriptions\$file"
    if (Test-Path -LiteralPath $sourceFile -PathType Leaf) {
        Copy-Item -LiteralPath $sourceFile -Destination (Join-Path $mods $file)
    }
}
Copy-Item -LiteralPath $proxy -Destination (Join-Path $stage 'dinput8.dll')
Copy-Item -LiteralPath $ReloadedLicense -Destination (Join-Path $license 'Reloaded-II-LICENSE.txt')
Copy-Item -LiteralPath $minHookLicense -Destination (Join-Path $license 'MinHook-LICENSE.txt')
foreach ($file in @('README.md','Reloaded-II-1.30.3-delay-injection.patch','Reloaded-II-1.30.3-hostfxr.patch')) {
    Copy-Item -LiteralPath (Join-Path $BlindSoldierSource $file) -Destination $license
}
[IO.File]::WriteAllBytes((Join-Path $packageRoot 'portable.txt'), @())

$files = [ordered]@{}
foreach ($file in (Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName)) {
    $files[$file.FullName.Substring($stage.Length + 1)] = (Get-FileHash -LiteralPath $file.FullName).Hash
}
$modConfig = Get-Content -LiteralPath (Join-Path $mods 'ModConfig.json') -Raw | ConvertFrom-Json
[pscustomobject]@{ Version = $modConfig.ModVersion; Reloaded = '1.30.3'; Files = $files } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $stage 'field-payload.json') -Encoding utf8
Set-Content -LiteralPath (Join-Path $artifacts 'current-payload.txt') -Value $stage
Write-Output $stage

