#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Package, [Parameter(Mandatory)][string]$GameRoot, [Parameter(Mandatory)][string]$FixtureParent)
$ErrorActionPreference = 'Stop'
if (Get-Process WCMQ -ErrorAction SilentlyContinue) { throw 'Close the game first.' }
$fixture = Join-Path $FixtureParent ('wco-public-' + [Guid]::NewGuid().ToString('N'))
$extract = Join-Path $fixture 'Pacote [edição] & teste!'
$apps = Join-Path $fixture 'Biblioteca secundária/steamapps'
$state = Join-Path $fixture 'State'
$game = Join-Path $apps 'common/Winx [edição]'
[void][IO.Directory]::CreateDirectory($game)
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path -LiteralPath $Package).Path, $extract)
$map = (Get-Content -LiteralPath "$extract/compatibility.json" -Raw | ConvertFrom-Json -AsHashtable).builds.'27062186'
foreach ($item in $map.GetEnumerator()) {
    $file = Join-Path $game $item.Key
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
    Copy-Item -LiteralPath (Join-Path $GameRoot $item.Key) -Destination $file
}
[IO.File]::WriteAllText("$apps/appmanifest_5189950.acf", '"AppState" { "appid" "5189950" "buildid" "27062186" "installdir" "Winx [edição]" }')
$save = Join-Path $fixture 'canary.sav'
[IO.File]::WriteAllText($save, 'synthetic save')
$saveSha = (Get-FileHash -LiteralPath $save).Hash
$env:WCO_TEST_GAME = $game
$env:WCO_TEST_STATE = $state
try {
    Push-Location -LiteralPath $extract
    try {
        @('', '1', '', '2', '4', '7') | cmd.exe /d /c 'Install.bat menu --game "%WCO_TEST_GAME%" --state "%WCO_TEST_STATE%"'
        if ($LASTEXITCODE) { throw 'BAT returned an error.' }
        $dll = Join-Path $game 'BepInEx/plugins/WinxControlOverhaul.dll'
        $loader = Join-Path $state 'BepInEx-be.793-x64.zip'
        if ((Get-FileHash -LiteralPath $dll).Hash -ne (Get-Content -LiteralPath "$extract/payload/WinxControlOverhaul.sha256" -Raw).Trim() -or
            (Get-FileHash -LiteralPath $loader).Hash -ne '5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4' -or
            (Get-Content -LiteralPath "$game/BepInEx/config/WinxControlOverhaul.json" -Raw | ConvertFrom-Json).profile -ne 'split') {
            throw 'Install validation failed.'
        }
        cmd.exe /d /c 'Install.bat uninstall --game "%WCO_TEST_GAME%" --state "%WCO_TEST_STATE%"'
        if ($LASTEXITCODE -or (Test-Path -LiteralPath "$game/winhttp.dll") -or (Test-Path -LiteralPath $dll) -or
            (Test-Path -LiteralPath "$state/install.json")) { throw 'Uninstall validation failed.' }
    }
    finally { Pop-Location }
    foreach ($item in $map.GetEnumerator()) {
        if ((Get-FileHash -LiteralPath (Join-Path $game $item.Key)).Hash -ne $item.Value) { throw 'Original game file mismatch.' }
    }
    if ((Get-FileHash -LiteralPath $save).Hash -ne $saveSha) { throw 'Save sentinel mismatch.' }
    'PASS cold download, install, split, uninstall and file preservation'
}
finally { Remove-Item Env:WCO_TEST_GAME, Env:WCO_TEST_STATE -ErrorAction SilentlyContinue }
