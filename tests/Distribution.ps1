#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$LoaderZip,
    [Parameter(Mandatory)][string]$PreviousPlugin,
    [Parameter(Mandatory)][string]$FixtureParent
)
$ErrorActionPreference = 'Stop'
if (Get-Process WCMQ -ErrorAction SilentlyContinue) { throw 'Close the game before running these tests.' }
$fixture = Join-Path $FixtureParent ('wco-tests-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$extract = Join-Path $fixture 'Pacote [edição] & teste!'
$secondary = Join-Path $fixture 'Biblioteca secundária [1]'
$game = Join-Path $secondary 'steamapps/common/Jogo [edição] & teste!'
$state = Join-Path $fixture 'State'
$steam = Join-Path $fixture 'Steam'
[void][IO.Directory]::CreateDirectory($game)
[void][IO.Directory]::CreateDirectory("$steam/steamapps")
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path -LiteralPath $Package).Path, $extract)
$files = (Get-Content -LiteralPath "$extract/manifest.json" -Raw | ConvertFrom-Json).files
function Check($result, [string]$message) { if (!$result) { throw "FAIL $message" }; "PASS $message" }
foreach ($entry in $files) {
    if ((Get-FileHash -LiteralPath (Join-Path $extract $entry.path)).Hash -ne $entry.sha256) { throw 'Manifest mismatch.' }
}
Check ((Get-ChildItem -LiteralPath $extract -File -Recurse).Count -eq $files.Count + 1) 'ZIP contents match manifest'
$compat = Get-Content -LiteralPath "$extract/compatibility.json" -Raw | ConvertFrom-Json -AsHashtable
foreach ($path in $compat.builds.'27062186'.Keys) {
    $dest = Join-Path $game $path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    Copy-Item -LiteralPath (Join-Path $GameRoot $path) -Destination $dest
}
$app = Join-Path $secondary 'steamapps/appmanifest_5189950.acf'
function WriteApp([string]$build) {
    [IO.File]::WriteAllText($app, ('"AppState" { "appid" "5189950" "buildid" "' + $build + '" "installdir" "Jogo [edição] & teste!" }'))
}
WriteApp '27062186'
[IO.File]::WriteAllText("$steam/steamapps/libraryfolders.vdf", ('"libraryfolders" { "1" { "path" "' + $secondary.Replace('\','\\') + '" } }'))
[IO.File]::WriteAllText("$fixture/canary.sav", 'synthetic save sentinel')
$saveHash = (Get-FileHash -LiteralPath "$fixture/canary.sav").Hash
$env:WCO_TEST_SCRIPT_DIR = Join-Path $extract 'tools'
$env:WCO_TEST_STEAM = $steam
$env:WCO_TEST_STATE = $state
$env:WCO_TEST_LOADER = (Resolve-Path -LiteralPath $LoaderZip).Path
$env:WCO_TEST_GAME = $game
function InvokeCase([string]$action, [string]$failure = '', [switch]$Manual) {
    $env:WCO_TEST_ACTION = $action
    if ($Manual) { $env:WCO_TEST_MANUAL = '1' } else { $env:WCO_TEST_MANUAL = '' }
    # Run the extracted script body in Windows PowerShell 5.1 without altering execution policy.
    $command = @'
$ErrorActionPreference = 'Stop'
try {
    $source = [IO.File]::ReadAllText((Join-Path $env:WCO_TEST_SCRIPT_DIR 'WinxSteam.ps1'))
    $body = [ScriptBlock]::Create($source.Replace('$PSScriptRoot', '$env:WCO_TEST_SCRIPT_DIR'))
    $arguments = @{Action=$env:WCO_TEST_ACTION; SteamRoot=$env:WCO_TEST_STEAM; StateRoot=$env:WCO_TEST_STATE; LoaderZip=$env:WCO_TEST_LOADER}
    if ($env:WCO_TEST_MANUAL) { $arguments.GameRoot = $env:WCO_TEST_GAME }
    & $body @arguments
    exit 0
} catch { Write-Output $_.ToString(); exit 1 }
'@
    $result = & "$env:SystemRoot/System32/WindowsPowerShell/v1.0/powershell.exe" -NoProfile -Command $command
    $exit = $LASTEXITCODE
    if ($failure) {
        if ($exit -eq 0 -or ($result -join ' ') -notmatch $failure) { throw "Unexpected result for ${action}: $result" }
    }
    elseif ($exit -ne 0) { throw "Failure for ${action}: $result" }
    $result
}
$plugin = Join-Path $game 'BepInEx/plugins/WinxControlOverhaul.dll'
$profile = Join-Path $game 'BepInEx/config/WinxControlOverhaul.json'
$ownedState = Join-Path $state 'install.json'
$publicHash = (Get-FileHash -LiteralPath "$extract/payload/WinxControlOverhaul.dll").Hash

WriteApp '999'
InvokeCase InstallOrUpdate 'Unsupported build'
WriteApp '27062186'
$checksum = "$extract/payload/WinxControlOverhaul.sha256"
$correct = [IO.File]::ReadAllText($checksum)
[IO.File]::WriteAllText($checksum, '0' * 64)
InvokeCase InstallOrUpdate 'não corresponde'
[IO.File]::WriteAllText($checksum, $correct)
$env:WCO_TEST_LOADER = "$fixture/missing.zip"
InvokeCase InstallOrUpdate 'missing\.zip'
[IO.File]::WriteAllText($env:WCO_TEST_LOADER, 'corrupted')
InvokeCase InstallOrUpdate 'SHA-256'
$env:WCO_TEST_LOADER = (Resolve-Path -LiteralPath $LoaderZip).Path
Check (!(Test-Path -LiteralPath $plugin)) 'Incompatible build, corrupted checksum and missing/corrupt loader refuse installation'

$pretendGame = Join-Path $fixture 'WCMQ.exe'
Copy-Item -LiteralPath "$env:SystemRoot/System32/ping.exe" -Destination $pretendGame
$busy = Start-Process -FilePath $pretendGame -ArgumentList '127.0.0.1 -n 5' -PassThru -WindowStyle Hidden
try { InvokeCase InstallOrUpdate 'Feche Moonlight Quest' }
finally { [void]$busy.WaitForExit(8000) }
Check (!(Test-Path -LiteralPath $plugin)) 'Open-game guard using a harmless surrogate process'

$pendingRel = 'BepInEx/plugins/WinxControlOverhaul.dll'
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($plugin))
Copy-Item -LiteralPath "$extract/payload/WinxControlOverhaul.dll" -Destination $plugin
[IO.File]::WriteAllText("$state/pending.json", (@{
    operation='install'; root=$game; files=@{$pendingRel=$publicHash}; newDirectories=@('BepInEx','BepInEx/plugins')
} | ConvertTo-Json -Depth 5))
InvokeCase Status
Check (!(Test-Path -LiteralPath $plugin) -and !(Test-Path -LiteralPath "$state/pending.json")) 'Recover a simulated interrupted install'

InvokeCase InstallOrUpdate
Check ((Get-FileHash -LiteralPath $plugin).Hash -eq $publicHash) 'Clean install on secondary library with spaces, accents and shell metacharacters'
Check ((Get-Content -LiteralPath $profile -Raw | ConvertFrom-Json).profile -eq 'split') 'Recommended split profile on first install'
InvokeCase Original
Check ((Get-Content -LiteralPath $profile -Raw | ConvertFrom-Json).profile -eq 'original') 'Original profile'
InvokeCase Split
Check ((Get-Content -LiteralPath $profile -Raw | ConvertFrom-Json).profile -eq 'split') 'Split profile'
InvokeCase Reset
InvokeCase Status -Manual
InvokeCase Logs
Check ((Get-ChildItem "$state/diagnostics" -Directory).Count -eq 1) 'Diagnostic collection'

$record = Get-Content -LiteralPath $ownedState -Raw | ConvertFrom-Json -AsHashtable
$oldHash = (Get-FileHash -LiteralPath $PreviousPlugin).Hash
Copy-Item -LiteralPath $PreviousPlugin -Destination $plugin -Force
$record.files['BepInEx/plugins/WinxControlOverhaul.dll'] = $oldHash
[IO.File]::WriteAllText($ownedState, ($record | ConvertTo-Json -Depth 12))
$profileHash = (Get-FileHash -LiteralPath $profile).Hash
InvokeCase InstallOrUpdate
Check ((Get-FileHash -LiteralPath $plugin).Hash -eq $publicHash -and
    (Get-FileHash -LiteralPath "$state/previous-$oldHash.dll").Hash -eq $oldHash -and
    (Get-FileHash -LiteralPath $profile).Hash -eq $profileHash) 'Update from previous DLL preserves profile and backup'

$record.files[$pendingRel] = $oldHash
[IO.File]::WriteAllText($ownedState, ($record | ConvertTo-Json -Depth 12))
[IO.File]::WriteAllText("$state/pending.json", (@{
    operation='update'; root=$game; previous=$oldHash; next=$publicHash
} | ConvertTo-Json))
InvokeCase Status
Check ((Get-FileHash -LiteralPath $plugin).Hash -eq $oldHash -and !(Test-Path -LiteralPath "$state/pending.json")) 'Recover a simulated interrupted DLL update'
InvokeCase InstallOrUpdate

InvokeCase Uninstall
Check (!(Test-Path -LiteralPath (Join-Path $game 'winhttp.dll'))) 'Clean uninstall removes owned loader'
$loaderStage = Join-Path $fixture 'OfficialLoader'
[IO.Compression.ZipFile]::ExtractToDirectory($env:WCO_TEST_LOADER, $loaderStage)
Get-ChildItem -LiteralPath $loaderStage -Force | Where-Object Name -ne 'changelog.txt' |
    Copy-Item -Destination $game -Recurse
$other = Join-Path $game 'BepInEx/plugins/OtherMod.txt'
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($other))
[IO.File]::WriteAllText($other, 'synthetic third-party marker')
InvokeCase InstallOrUpdate
InvokeCase Uninstall
Check ((Test-Path -LiteralPath $other) -and (Test-Path -LiteralPath (Join-Path $game 'winhttp.dll')) -and
    !(Test-Path -LiteralPath $plugin)) 'Reuse and preserve preexisting loader and third-party files'

foreach ($path in $compat.builds.'27062186'.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $game $path)).Hash -ne $compat.builds.'27062186'[$path]) {
        throw 'Original game file hash mismatch.'
    }
}
Check ((Get-FileHash -LiteralPath "$fixture/canary.sav").Hash -eq $saveHash) 'Original game file hashes and synthetic save sentinel preserved'
"Fixture retained outside public artifacts: $fixture"
