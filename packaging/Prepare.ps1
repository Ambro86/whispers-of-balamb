# PowerShell 5.1. Amethyst runs this in the temporary extraction of the ZIP.
# Windows setup also uses a disposable copy. All writes go to staging.
param([Parameter(Mandatory)][string]$gameFolder, [Parameter(Mandatory)][string]$modFolder,
      [switch]$Standalone)
$ErrorActionPreference = 'Stop'
$game = (Get-Item -LiteralPath $gameFolder).FullName
$files = (Get-Item -LiteralPath (Join-Path $modFolder 'files')).FullName
$tools = Join-Path $files 'Build'
if ($game -eq $files -or $game.StartsWith($files + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Extract and run setup outside the game folder.'
}
function Digest([string]$path) {
    if (![IO.File]::Exists($path)) { return '' }
    $stream = [IO.File]::OpenRead($path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Safe-Relative([string]$path) {
    if ($path -match '(^|\\)\.\.?($|\\)|[:/]|^\\' -or !$path) { throw "Invalid package path $path" }
    $cursor = $game
    foreach ($part in $path.Split('\')) {
        $cursor = Join-Path $cursor $part
        if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing a linked destination at $cursor"
        }
    }
    return $cursor
}
function Test-RunningCopy {
    foreach ($proc in @(Get-Process -Name FFVIII,FFVIII_LAUNCHER -ErrorAction SilentlyContinue)) {
        if (!$proc.Path -or [IO.Path]::GetDirectoryName($proc.Path) -eq $game) { return $true }
    }
    return $false
}
if (Test-RunningCopy) {
    throw 'Close Final Fantasy VIII Remastered and its launcher, then try again.'
}
$stock = '0527A368C9CC893671FA841DC521BB399078B2F951F4D8BA94C1702B879377FD'
$patched = 'A72BD44EA198DFE45460DBD3D58298CC2D874A7950E34E0B01211B7976613051'
$gameExe = Safe-Relative 'FFVIII.exe'
$launcher = Safe-Relative 'FFVIII_LAUNCHER.exe'
$profile = Safe-Relative 'Reloaded-II\Apps\ffviii.exe\AppConfig.json'
if ((Digest $gameExe) -ne 'D91B873C7A16B1C7DB1100CFD039D8D921F4D3632E6DD94EF0BA3913E1B18C9B' -or
    (Digest (Safe-Relative 'FFVIII_EFIGS.dll')) -ne 'B0097E4EDD96FA2C32745B04328939EB8D182C2E89121D51405BC486B13F9108') {
    throw 'Choose the Steam installation with the shared English, French, German, Italian and Spanish engine of Final Fantasy VIII Remastered, build 8131267. This copy is missing or unsupported.'
}
$dotnet = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'dotnet'
$dotnetExe = Join-Path $dotnet 'dotnet.exe'
if (![IO.File]::Exists($dotnetExe) -or !(Get-ChildItem "$dotnet\host\fxr\9.*\hostfxr.dll" -ErrorAction SilentlyContinue) -or
    !(Get-ChildItem "$dotnet\shared\Microsoft.NETCore.App\9.*\coreclr.dll" -ErrorAction SilentlyContinue)) {
    throw 'Install the Windows x86 .NET 9 Runtime from https://dotnet.microsoft.com/download/dotnet/9.0 and run setup again. The game is 32-bit, even on 64-bit Windows.'
}
if ((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -Name Release).Release -lt 528040) {
    throw 'Install .NET Framework 4.8 for the Steam launcher.'
}
if (!$Standalone -and (Test-Path -LiteralPath "$game\WhispersOfBalamb\Standalone\installed.json")) {
    throw 'Remove the standalone installation with Restore.cmd before switching to Amethyst.'
}
$inventory = [IO.File]::ReadAllText("$tools\Inventory.json") | ConvertFrom-Json
$prior = @{}
if ($Standalone -and (Test-Path -LiteralPath "$game\WhispersOfBalamb\Standalone\installed.json")) {
    $receipt = [IO.File]::ReadAllText("$game\WhispersOfBalamb\Standalone\installed.json") | ConvertFrom-Json
    foreach ($row in $receipt) { $prior[$row.Path] = $row.Hash }
}
foreach ($entry in $inventory.PSObject.Properties) {
    $key = $entry.Name
    $target = Safe-Relative $key
    if ((Digest (Join-Path $files $key)) -ne $entry.Value) { throw "Damaged package file $key" }
    if ($key.StartsWith('Build\') -or !(Test-Path -LiteralPath $target)) { continue }
    $old = Digest $target
    if ($old -eq $entry.Value -or ($old -and $prior[$key] -eq $old)) { continue }
    # A development installation can predate manager receipts. Only allow
    # exact previous build hashes at their original destinations.
    $beta236 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '960BB86D5E0C3E9876D3487449B18B41A41492A4F21AEA0A4D7B22D7246C02A2'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'C0CF954BFCC96FF6386141B106C7A0272CCAF183F2719C0E2A24DB69674F78B4'
        'WhispersOfBalamb\README.md' = 'BB976E2AFDBAA2D5AFEBA1AD2774C495758F3B8850DDC96F44029953974212AE'
    }
    if ($old -and $beta236[$key] -eq $old) { continue }
    $beta235 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = 'FD0BD0D9ED2CD3E9052686F57251BA94D4B4DEC55FADBEDAE8B4A40AC76A3EFB'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'BA27E9B419044FEAB877A1BD2F360D3F6AE18C8CBBC500A068D96ABC43F775A7'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = '8908E9C13CBD7C030D64EFF6DBD221F5EF72BAB528F362204B4A4064AA0F6B8B'
        'WhispersOfBalamb\README.md' = '7F67B29CA4753C72A7825D50C4FAD42A563A021CC1CE494F53B3643CCF56A556'
    }
    if ($old -and $beta235[$key] -eq $old) { continue }
    $beta234 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '4E590904750AACDCF2709490E9898093079113311669F058EB6D078517E19195'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'F740C78BD80857789B252298546F910B218DC475A620A1FD9DD96AC912D84610'
        'WhispersOfBalamb\README.md' = '1E2F7AB5D48DDFC28EAEC6A2D88B61024A9A8398231DF8D4892F86B0125EA1A1'
    }
    if ($old -and $beta234[$key] -eq $old) { continue }
    $beta233 = @{
        'Ff8.Launcher.Accessibility.dll' = '4D30E58E6B50A4EBE37C42EDEAAE21470E1F13DAC97D226689D56D420D8197FD'
        'Reloaded-II\Loader\X86\Ff8.FieldHost.dll' = 'F47CAF6492872FE8AD8C05FFCFDF63E532C2F53D5F988A04AC8176D858241541'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '6FE489D2F831C3020F7950333BA7E0108FA41E4DF15EDAC0107AF0F3DF779D3B'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '60D7B4F0E47923426384351D06885358056BFDF6DA7CB7CB936C461FB8CF66DD'
        'WhispersOfBalamb\README.md' = '074C8828EFE9E8C8CE57811CBFA848837F29BAB5D373C35DF52658116F992C58'
        'WhispersOfBalamb\notices\README.md' = '582F9D775E155DFA5AA86E17377FE1387779272B9DF5FC5EECE7F220CE1B739D'
    }
    if ($old -and $beta233[$key] -eq $old) { continue }
    $beta232 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = 'F2BDF8D9D8087877D755CC7831DED91A51D3CB8A8E62238DBA5839908931D150'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '826722D063A239612A9BDF619B0A4ADC38756A8F163115E9AE5421E532D9926A'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = '8908E9C13CBD7C030D64EFF6DBD221F5EF72BAB528F362204B4A4064AA0F6B8B'
        'WhispersOfBalamb\README.md' = 'EE792EF6B46B2340DEEA56CE03D3B9B6774BE9E039A783D6BC28D28B842E5179'
    }
    if ($old -and $beta232[$key] -eq $old) { continue }
    $beta231 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '5BA0FC9F303E34C7BD22A627431B9B7F528103BF37D14F0AA345361977327E8D'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'B6B387287AAE16EB51A29E30AB19C2B1AE52C6C545DBD1F81174427785F9853E'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = '9939311EF1C4EA5873A1618CE6A27BDF63253EF83D7CB92FA9020A3C035865D4'
        'WhispersOfBalamb\README.md' = '13C55AD335C840F2269C2929F518A929A7DBDA041115067745ED8F485AF4426B'
    }
    if ($old -and $beta231[$key] -eq $old) { continue }
    $beta230 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '4098359F5EC45CCD061C771D27D627EE9CE3DD382768810BE2AAF8FEAF26E2C2'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '18DA8790B5242E82FD3D60A58D2AE73411ADC858D0A6FDFA87A46C611A39CA15'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = 'BBB945FBDB34BE51EE4BE4A316F85C827F44DA3688E47FE6CEDC715C569088FA'
        'WhispersOfBalamb\README.md' = '747248C66FC18BC18F0C01034D2C0B1A50EB67652740B6A03543A41801624BAD'
    }
    if ($old -and $beta230[$key] -eq $old) { continue }
    $beta229 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '711623D473A90B5824DE2C210A8CC801DE21A21B2F67DD0B5FD65E05A7BB8178'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'D610B100AB6E2F68D278BC2B800111A6EAAEAD6DBE55107B433E5CCD23788959'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = '08B73B0B6E103BF6D49F9E3A3B884DD152FEE0BC5C5A8285106CE356BEC90DA4'
        'WhispersOfBalamb\README.md' = 'E7571DB57F9E4191E6B2A2F1DA7B2A1CA0ECBDD3412827482D66BB55F5164BD2'
    }
    if ($old -and $beta229[$key] -eq $old) { continue }
    $beta228 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '7073BBAB695F2A01E66427F1068BBB3F4C749F8DA533F02C3732C0041EA2B452'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'C77AD7D545156F0C53773A28F0E29C820B910C67363905A8592EE7682D70B2AF'
        'WhispersOfBalamb\README.md' = 'BD7391D0068DA25130CDCD2D4EF0F88B51DCED8EEC6ABDC61726BEAE8392ED10'
    }
    if ($old -and $beta228[$key] -eq $old) { continue }
    $beta227 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '78D350238CA362688414CB91BEC85577D073F554E1E610BF14F3E965D70105D5'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '05CF374799DA6B3A5EDB2B2AF61C2DADC43AA580A0A797B5FD6DCED3A6E24A63'
        'WhispersOfBalamb\README.md' = '0F78713CDBFCAC9AF13930F30B4649C75C9E651B55714292C79B7DE9689EE991'
    }
    if ($old -and $beta227[$key] -eq $old) { continue }
    $beta226 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '4837833FB22F4B5008BB2D5C1A25B6A3FB72C8D856D1B066246809B0D9CD9E0A'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '55D2E84C737B85D4CF4A5FC946DDEAA0EDEEDA90C971C4B509655D201AE26B73'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '41A12EFB74574063E19075DA9262563A4197D99906DC1A33800955F227FB99F0'
        'WhispersOfBalamb\README.md' = '67775553E7E54533E77F17A1E8DA8C6EB467C426F28E3ADD729CC9ECE7392457'
    }
    if ($old -and $beta226[$key] -eq $old) { continue }
    $beta225 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = 'DE80808411EDEFC267564599FC67E172E25E0FD8C8A07AE38A1196466C9A54B6'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = 'A636C6CDCF52DC6B09D5A9A64E7836DE943268F0E299AE123C7498483FAEFD26'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'A3F4F00486B87008E8AC917040CB5A993958B64567D7C404FAFAEA684036048F'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = '141244729EA63DA6FF58B0442E3E59777FF6B2925DBBB6DB1F01288962F0D984'
        'WhispersOfBalamb\README.md' = '01C9308EE8339167579FF56C1351096588376EA2D93EA8AE6CF2FFD20A5394C3'
    }
    if ($old -and $beta225[$key] -eq $old) { continue }
    $beta224 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '7C142593B6D31B327755C192F817A39181B32215BE20D0A618D1794E8B5FAFE4'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = 'EB251E51305AE33A5723ED0CFAE679D0ED9322DAD7303F137318561E4DFCED4D'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = 'D2D2395B24E0D1F582CB0B60146C8A0B7730A326F9B3BB0EFFCD5C2DE43A571D'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '751A678382A9F371D514606C35B4664590DC22B11D325BF36E1A87B787758294'
        'WhispersOfBalamb\README.md' = '42D754402505667BFCD3A0D671BAA60B88A12AA21B422C35729A6535C1FDB511'
    }
    if ($old -and $beta224[$key] -eq $old) { continue }
    $beta223 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '0F2F3BF69BF9D601174815CD8B356FBC8F2C7D916A626EF73BEA3CFA72469EA7'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = 'F67E5F733794CEBC37A754649DC0C543B803BA827DBE19B2BE9489FBA0E8C857'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '74CB4B773E0977F551AD08BDD31D08FEDFEADA70384F7246D8FFE8880F1AD7F3'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '589E8981E4DDDF03ED9973C201EA61FE6D92078D517E28E1C32A8D25689F695D'
        'WhispersOfBalamb\README.md' = 'D0E195C8C77CAD2F285737670D526CA9FE8E94A18149C58E262EBE990FD61DE0'
    }
    if ($old -and $beta223[$key] -eq $old) { continue }
    $beta222 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '769509188BD8B0A9C5D2D73509D664AF8655A2CB0C1AC5CBCEA6CFEB394B949A'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = 'F67E5F733794CEBC37A754649DC0C543B803BA827DBE19B2BE9489FBA0E8C857'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '0B2C01B828A8366F49117F9CF231824C595F03BE66D0DED1BBB8AF0B44383236'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'D0D661AA68DEBAED27BC107A56B513F0B590ECD83944C0DAE78A6119580C7256'
        'WhispersOfBalamb\README.md' = '7228718B1E66633A579A392DF2346699F79A4AC7CAC9586ACA75D753E179C1A5'
    }
    if ($old -and $beta222[$key] -eq $old) { continue }
    $beta221 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '7551384B219B41F027CC90EDD880F946AD69FA9B5D6B99BAB1CE4378F29CCF1F'
        'Reloaded-II\Mods\ff8.accessibility.field\ff8-access-options.dll' = 'C99D11793B323EDFF0BE577EB95954E2C378586D3B03B76F61EC3F163F6ABE90'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '95D9336E244C85051104941BADAC9782487FC1362AFDD4193B038C6912AE2B57'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '07B87838084C3655ECB28010AF144133DBAD1AD29C6E8196C28953F052619C55'
        'WhispersOfBalamb\README.md' = 'F708F94A16636A647DE04B62324A11D8CFE906E530BAF408DED71FD3B10A714E'
    }
    if ($old -and $beta221[$key] -eq $old) { continue }
    $beta220 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'C3B64159F7BB1AFF100EAF963626F1D787AAA7848A5F727C009D681A2D38FD97'
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '9C7C8EECA6861253F421D70347FDB3C11CD355C27B53FD8BAF68C54803EDFCF6'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '92C0699B66D3B9C30B99A730138000D354D3CDACEB2C8D11303546CAF8E6C237'
        'WhispersOfBalamb\README.md' = '19C0B0B112ED7965F9406D07D4EAD07B38E8F31295A396CC342F8EF0280B9D6E'
    }
    if ($old -and $beta220[$key] -eq $old) { continue }
    $beta219 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = '1B319313575226BD696A29191B897DEFB666853E7EC7C0FE01200BBDF56D28EB'
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '34418A31B71B1634C9125EC051A53D9FB9E169592E53980D614D669970966F23'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = '3A6975ECEB9355389FDD997C8F73744EF75805B27C5F345B63D589E4EC69FA40'
        'WhispersOfBalamb\README.md' = '5A6F2DABBBECF6565A08F2A8975A471B1F1FF5AD9030BB1EC3553A71A3E86B89'
    }
    if ($old -and $beta219[$key] -eq $old) { continue }
    $beta218 = @{
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'E89E3193EF55A3EF24D78C16B0978CA0ED50AC6F16AD971DB83815D21FC706B5'
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = '709E933E7410FD1AFDCDEA464422158ED9EEDC07D222AE5F14A946E13770BAFE'
        'Reloaded-II\Mods\ff8.accessibility.field\Ff8.Accessibility.Reloaded.dll' = 'E444119841898B6D6AD779A7966B40A4534E7C44F46BA902E14E06A2D5653930'
        'WhispersOfBalamb\README.md' = '2EF8C50CAB8B771F6D35741805BC22E0A31E1B5E981FB00D9696E94318745C64'
    }
    if ($old -and $beta218[$key] -eq $old) { continue }
    $legacy = @{
        'Ff8.Launcher.Accessibility.dll' = '5F62971430EA7C6662566E2CED237D39A3D033B2111AC4E400BC01017E5944E4'
        'Reloaded-II\Mods\ff8.accessibility.field\ModConfig.json' = 'CD3F6D0089F6807FECB657EDF140144EC37CB1BB48517FA5332A22E622BC7C1C'
        'Reloaded-II\Mods\ff8.accessibility.field\AudioDescriptions.txt' = 'B56140BA58959CCAF49824E33187BA152449D9C249713756AF60586D37F0588C'
    }
    if (!$old -or $legacy[$key] -ne $old) { throw "Another installation owns $key. Back it up and resolve the conflict first." }
}
$original = $launcher
if ((Digest $launcher) -eq $patched) {
    $original = Safe-Relative 'FF8LauncherAccess\FFVIII_LAUNCHER.original.exe'
    if ($Standalone -and $prior['FFVIII_LAUNCHER.exe'] -eq $patched -and
        [IO.File]::Exists("$game\WhispersOfBalamb\Standalone\original\FFVIII_LAUNCHER.exe")) {
        $candidate = Safe-Relative 'WhispersOfBalamb\Standalone\original\FFVIII_LAUNCHER.exe'
        if ((Digest $candidate) -eq $stock) { $original = $candidate }
    }
}
if ((Digest $original) -ne $stock) { throw 'The original Steam launcher is missing or modified. Restore your original launcher before installing.' }
$localLauncher = Join-Path $tools 'Launcher.local'
$localProfile = Join-Path $tools 'Profile.local'
if ([IO.File]::Exists($profile)) {
    $existing = [IO.File]::ReadAllText($profile) | ConvertFrom-Json
    if ($existing.AppLocation -ne $gameExe -or 'ff8.accessibility.field' -notin $existing.EnabledMods) {
        throw 'This Reloaded II profile belongs to a different installation.'
    }
    [IO.File]::Copy($profile, $localProfile, $true)
} else {
    $app = [ordered]@{
        AppId='ffviii.exe'; AppName='Final Fantasy VIII Remastered'; AppLocation=$gameExe
        AppArguments=''; AppIcon=''; AutoInject=$false; EnabledMods=@('ff8.accessibility.field')
        WorkingDirectory=$game; PluginData=@{}; SortedMods=@('ff8.accessibility.field')
        PreserveDisabledModOrder=$true; DontInject=$false; IsMsStore=$false
    }
    [IO.File]::WriteAllText($localProfile, ($app | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
}
$runtime = Join-Path $files 'Ff8.Launcher.Accessibility.dll'
$config = Join-Path $files 'Reloaded-II\Loader\X86\Reloaded.Mod.Loader.runtimeconfig.json'
& $dotnetExe exec --runtimeconfig $config "$tools\Ff8.Launcher.Patch.dll" $original $runtime $localLauncher
if ($LASTEXITCODE -ne 0 -or (Digest $localLauncher) -ne $patched) { throw 'Launcher patch verification failed. No game files were changed.' }
if (Test-RunningCopy) { throw 'The game or launcher started during setup. Close it and try again.' }
Write-Output 'Whispers of Balamb verified the game, prepared the local Steam launcher and created the portable profile.'
