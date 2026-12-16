param([Parameter(Mandatory)][string]$FieldPayload, [Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $PSScriptRoot
if (Test-Path -LiteralPath $Destination) { throw 'Use a new staging folder.' }
$dest = [IO.Directory]::CreateDirectory($Destination).FullName
$build = [IO.Directory]::CreateDirectory("$dest\Build").FullName
$doc = [IO.Directory]::CreateDirectory("$dest\WhispersOfBalamb").FullName
$speech = [IO.Directory]::CreateDirectory("$dest\FF8LauncherAccess").FullName
$payload = Get-Content -LiteralPath "$FieldPayload\field-payload.json" -Raw|ConvertFrom-Json -AsHashtable
foreach ($rel in $payload.Files.Keys) {
    if ($rel -match '[:/]|\.\.' -or ($rel -notmatch '^Reloaded-II\\(Loader\\X86\\|Mods\\ff8\.accessibility\.field\\|Licenses\\|portable\.txt$)|^dinput8\.dll$')) { throw "Unexpected path $rel" }
    if ((Get-FileHash -LiteralPath "$FieldPayload\$rel").Hash -ne $payload.Files[$rel]) { throw "Mismatched $rel" }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName("$dest\$rel"))
    Copy-Item -LiteralPath "$FieldPayload\$rel" -Destination "$dest\$rel"
}
$mod = "$dest\Reloaded-II\Mods\ff8.accessibility.field"
Copy-Item -LiteralPath "$src\game\ModConfig.json","$src\game\descriptions\AudioDescriptions.txt" -Destination $mod -Force
Copy-Item -LiteralPath "$mod\prism.dll" -Destination $speech
Copy-Item -LiteralPath "$src\launcher\Runtime\bin\Release\net48\Ff8.Launcher.Accessibility.dll" -Destination $dest
foreach ($name in 'Ff8.Launcher.Patch.dll','Ff8.Launcher.Patch.deps.json','Mono.Cecil.dll','Mono.Cecil.Rocks.dll','Mono.Cecil.Pdb.dll','Mono.Cecil.Mdb.dll') {
    Copy-Item -LiteralPath "$src\launcher\Patch\bin\Release\net8.0\$name" -Destination $build
}
Copy-Item -LiteralPath "$PSScriptRoot\Prepare.ps1" -Destination $dest
Copy-Item -LiteralPath "$src\notices" -Destination $doc -Recurse
Copy-Item -LiteralPath "$src\LICENSE","$src\README.md" -Destination $doc
$map = [ordered]@{}
foreach ($f in (Get-ChildItem -LiteralPath $dest -File -Recurse|Sort-Object FullName)) {
    $key = $f.FullName.Substring($dest.Length+1)
    if ($key -eq 'Prepare.ps1') { continue }
    $map[$key] = (Get-FileHash $f.FullName).Hash
}
$map | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$build\Inventory.json" -Encoding utf8NoBOM
foreach ($file in 'Launcher.local','Profile.local') {
    [IO.File]::WriteAllText("$build\$file", 'Generated locally by Whispers of Balamb setup.')
}
Write-Output "Staged $($map.Count) verified files."
