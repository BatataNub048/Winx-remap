#Requires -Version 5.1
param([Parameter(Mandatory)][string]$ValidatedDll, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$expected = 'E19CE9366771DC6B5246E2AB997C202A5B2132B6EF5F66394F303DA3C775B06C'
if ((Get-FileHash -LiteralPath $ValidatedDll).Hash -ne $expected) { throw 'Unexpected validated 0.1.3 DLL.' }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$output = (Get-Item -LiteralPath $OutputDirectory).FullName
$stage = Join-Path ([IO.Path]::GetTempPath()) ('wco-installer-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
$files = @('Install.bat','README.md','README.pt-BR.md','compatibility.json','config/WinxControlOverhaul.json',
    'tools/WinxSteam.ps1','docs/THIRD-PARTY.md','docs/BUILD.md','docs/VALIDATION.md','docs/RELEASE-v0.1.3.md',
    'docs/licenses/BepInEx.txt','docs/licenses/HarmonyX.txt','docs/licenses/Il2CppInterop.txt')
foreach ($entry in $files) {
    $target = Join-Path $stage $entry
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    Copy-Item -LiteralPath (Join-Path $project $entry) -Destination $target
}
$payload = Join-Path $stage 'payload'
[void][IO.Directory]::CreateDirectory($payload)
$dll = Join-Path $payload 'WinxControlOverhaul.dll'
& node (Join-Path $PSScriptRoot 'SanitizeCodeView.cjs') $ValidatedDll $dll
if ($LASTEXITCODE) { throw 'CodeView sanitization failed.' }
(Get-FileHash -LiteralPath $dll).Hash | Set-Content -LiteralPath "$payload/WinxControlOverhaul.sha256" -Encoding ascii
$entries = Get-ChildItem -LiteralPath $stage -File -Recurse | Sort-Object FullName | ForEach-Object {
    [ordered]@{ path = $_.FullName.Substring($stage.Length + 1).Replace('\','/'); sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
}
[IO.File]::WriteAllText((Join-Path $stage 'manifest.json'), (@{ version = '0.1.3'; files = @($entries) } | ConvertTo-Json -Depth 5))
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $output 'Winx Control Overhaul - 0.1.3.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
"$((Get-FileHash -LiteralPath $zip).Hash)  $([IO.Path]::GetFileName($zip))" |
    Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
$zip
