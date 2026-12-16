param([ValidateSet('Install','Restore')][string]$Action='Install', [Parameter(Position=0)][string]$GameFolder)
$ErrorActionPreference = 'Stop'
function Locate-Game {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (!$steam) { return }
    $paths = @($steam)
    if (Test-Path -LiteralPath "$steam\steamapps\libraryfolders.vdf") {
        foreach ($line in [IO.File]::ReadAllLines("$steam\steamapps\libraryfolders.vdf")) {
            if ($line -match '^\s*"path"\s*"([^"]+)"') { $paths += $Matches[1].Replace('\\','\') }
        }
    }
    foreach ($library in $paths) {
        $folder = "$library\steamapps\common\FINAL FANTASY VIII Remastered"
        if ([IO.File]::Exists("$folder\FFVIII.exe")) { return [IO.Path]::GetFullPath($folder) }
    }
}
if (!$GameFolder) {
    $detected = Locate-Game
    if ($detected) { Write-Output "Found $detected" }
    $GameFolder = (Read-Host "$Action Whispers of Balamb. Enter the game folder, or press Enter to use the detected folder").Trim().Trim('"')
    if (!$GameFolder) { $GameFolder = $detected }
}
if (!$GameFolder) { throw 'No game folder selected.' }
$game = (Get-Item -LiteralPath $GameFolder).FullName
if (![IO.File]::Exists("$game\FFVIII.exe")) { throw 'Select the installation containing FFVIII.exe.' }
if (($PSScriptRoot+'\').StartsWith($game+'\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Extract this ZIP outside the game installation before running setup.'
}
foreach ($proc in @(Get-Process -Name FFVIII,FFVIII_LAUNCHER -ErrorAction SilentlyContinue)) {
    if (!$proc.Path -or [IO.Path]::GetDirectoryName($proc.Path) -eq $game) { throw 'Close this game and launcher before running setup.' }
}
function File-Hash([string]$path) {
    if (![IO.File]::Exists($path)) { return '' }
    $stream = [IO.File]::OpenRead($path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Local-Path([string]$name) {
    if (!$name -or $name -match '[:/]|^\\|(^|\\)\.\.?($|\\)') { throw 'Invalid setup file path.' }
    $current = $game
    foreach ($part in $name.Split('\')) {
        $current = Join-Path $current $part
        if ((Test-Path -LiteralPath $current) -and ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing a linked path at $current"
        }
    }
    return $current
}
function Write-FileAtomically([string]$from,[string]$to) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    $pending=$to+'.'+[Guid]::NewGuid().ToString('N')
    try {
        [IO.File]::Copy($from,$pending)
        if ([IO.File]::Exists($to)) { [IO.File]::Replace($pending,$to,[NullString]::Value) }
        else { [IO.File]::Move($pending,$to) }
    } finally { [IO.File]::Delete($pending) }
}
$state = Local-Path 'WhispersOfBalamb\Standalone'
$receipt = Local-Path 'WhispersOfBalamb\Standalone\installed.json'
$prior = @{}
if ([IO.File]::Exists($receipt)) {
    foreach ($row in ([IO.File]::ReadAllText($receipt)|ConvertFrom-Json)) { $prior[$row.Path]=$row }
}
$restore = $Action -eq 'Restore'
if ($restore -and !$prior.Count) { throw 'No standalone installation found. For an Amethyst installation, use Uninstall in Amethyst.' }
if (!$prior.Count -and [IO.Directory]::Exists($state)) { throw "An old recovery folder exists. Preserve it before continuing. $state" }
$session = [IO.Directory]::CreateDirectory([IO.Path]::Combine([IO.Path]::GetTempPath(),'Whispers-'+[Guid]::NewGuid().ToString('N'))).FullName
$work = "$session\files"
$changed = [Collections.Generic.List[object]]::new()
$created = [Collections.Generic.List[string]]::new()
$recover=$false
try {
    $paths = [ordered]@{}
    $index = [IO.File]::ReadAllText("$PSScriptRoot\files\Build\Inventory.json")|ConvertFrom-Json
    foreach ($item in $index.PSObject.Properties) {
        if (!$item.Name.StartsWith('Build\')) { $paths[$item.Name]=$item.Name }
    }
    $paths['Reloaded-II\Apps\ffviii.exe\AppConfig.json']='Build\Profile.local'
    $paths['FFVIII_LAUNCHER.exe']='Build\Launcher.local'
    if ($prior.Count -and ($prior.Count -ne $paths.Count -or @($prior.Keys | Where-Object { !$paths.Contains($_) }).Count)) {
        throw 'The previous file list has changed. Use the original Restore.cmd before installing this version.'
    }
    if (!$restore) {
        Copy-Item -LiteralPath "$PSScriptRoot\files" -Destination $work -Recurse
        & "$work\Prepare.ps1" -gameFolder $game -modFolder $session -Standalone
    }
    $plan = foreach ($relative in $paths.Keys) {
        $dest = Local-Path $relative
        $backup = Local-Path "WhispersOfBalamb\Standalone\original\$relative"
        $before = File-Hash $dest
        $old = $prior[$relative]
        if ($old) {
            if ($before -ne $old.Hash) { throw "Modified file preserved. Check $relative before continuing." }
            if ((File-Hash $backup) -ne $old.Original) { throw "Backup mismatch for $relative" }
            $original=$old.Original
        } else { $original=$before }
        $source = if ($restore) { $backup } else { Join-Path $work $paths[$relative] }
        $after = if ($restore) { $original } else { File-Hash $source }
        if (!$restore -and !$after) { throw "Missing setup file for $relative" }
        [pscustomobject]@{Path=$relative; Original=$original; Hash=$after; Before=$before; Dest=$dest; Source=$source; Backup=$backup}
    }
    foreach ($row in $plan) {
        if (!$prior.Count -and $row.Before) {
            Write-FileAtomically $row.Dest $row.Backup
            $created.Add($row.Backup)
            if ((File-Hash $row.Backup) -ne $row.Before) { throw "Backup failed for $($row.Path)" }
        }
    }
    foreach ($row in $plan) {
        if ($row.Before -eq $row.Hash) { continue }
        if ((File-Hash $row.Dest) -ne $row.Before) { throw "Changed during setup. $($row.Path)" }
        if ($row.Before) { Write-FileAtomically $row.Dest "$session\undo\$($row.Path)" }
        if ($row.Hash) { Write-FileAtomically $row.Source $row.Dest }
        else { [IO.File]::Delete($row.Dest) }
        $changed.Add($row)
        if ((File-Hash $row.Dest) -ne $row.Hash) { throw "Could not verify $($row.Path)" }
    }
    if (!$restore) {
        $plan|Select-Object Path,Original,Hash|ConvertTo-Json|Set-Content -LiteralPath "$session\receipt.json" -Encoding UTF8
        Write-FileAtomically "$session\receipt.json" $receipt
    } else {
        [IO.File]::Delete($receipt)
    }
} catch {
    $failure=$_
    try {
        for ($i=$changed.Count-1; $i -ge 0; $i--) {
            $row=$changed[$i]
            if ($row.Before) { Write-FileAtomically "$session\undo\$($row.Path)" $row.Dest }
            else { [IO.File]::Delete($row.Dest) }
        }
        foreach ($copy in $created) { [IO.File]::Delete($copy) }
        if (!$prior.Count -and [IO.Directory]::Exists($state)) {
            foreach ($dir in ([IO.Directory]::GetDirectories($state,'*',[IO.SearchOption]::AllDirectories)|Sort-Object Length -Descending)) {
                if (![IO.Directory]::GetFileSystemEntries($dir).Length) { [IO.Directory]::Delete($dir) }
            }
            if (![IO.Directory]::GetFileSystemEntries($state).Length) { [IO.Directory]::Delete($state) }
        }
    } catch {
        $recover=$true
        throw "Setup failed and could not roll back. Keep the recovery files in $session and $state. $failure"
    }
    throw $failure
} finally {
    if (!$recover -and [IO.Path]::GetDirectoryName($session) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Path]::GetFileName($session) -match '^Whispers-[0-9a-f]{32}$') {
        [IO.Directory]::Delete($session,$true)
    }
}
if ($restore) {
    foreach ($row in $plan) {
        if ($row.Original -and (File-Hash $row.Backup) -eq $row.Original) { [IO.File]::Delete($row.Backup) }
        foreach ($path in @($row.Backup,$row.Dest)) {
            $dir = [IO.Path]::GetDirectoryName($path)
            while ($dir -ne $game -and $dir.StartsWith($game+'\',[StringComparison]::OrdinalIgnoreCase) -and
                [IO.Directory]::Exists($dir) -and ![IO.Directory]::GetFileSystemEntries($dir).Length) {
                [IO.Directory]::Delete($dir)
                $dir=[IO.Path]::GetDirectoryName($dir)
            }
        }
    }
    Write-Output 'Whispers of Balamb removed. The original files have been restored.'
} else {
    Write-Output 'Whispers of Balamb installed. Start your screen reader and launch the game from Steam.'
}
