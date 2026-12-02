#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position=0)]
    [ValidateSet('Menu','InstallOrUpdate','Install','Update','Split','Original','Uninstall','Logs','Status','Reset')]
    [string]$Action,
    [string]$GameRoot,
    [string]$SteamRoot,
    [string]$StateRoot = (Join-Path $env:LOCALAPPDATA 'WinxControlOverhaulSteam'),
    [string]$LoaderZip,
    [ValidateSet('split','original')][string]$InitialProfile = 'split'
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.Web.Extensions
$jsonReader = New-Object System.Web.Script.Serialization.JavaScriptSerializer
function ReadJson([string]$path) {
    Write-Output -NoEnumerate ($jsonReader.DeserializeObject([IO.File]::ReadAllText($path)))
}
$compat = ReadJson (Join-Path $project 'compatibility.json')

function FindSteamGame {
    $steam = if ($SteamRoot) { @($SteamRoot) } else { @(
        (Get-ItemProperty -LiteralPath 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
        (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
        (Join-Path ${env:ProgramFiles(x86)} 'Steam')
    ) | Where-Object { $_ } | Select-Object -Unique }
    foreach ($client in $steam) {
        $libraries = @($client)
        $vdf = Join-Path $client 'steamapps\libraryfolders.vdf'
        if ([IO.File]::Exists($vdf)) {
            $libraries += [regex]::Matches([IO.File]::ReadAllText($vdf), '(?m)"path"\s+"([^"]+)"') |
                ForEach-Object { $_.Groups[1].Value.Replace('\\','\') }
        }
        foreach ($library in ($libraries | Select-Object -Unique)) {
            $apps = Join-Path $library 'steamapps'
            $manifest = Join-Path $apps "appmanifest_$($compat.appId).acf"
            if (![IO.File]::Exists($manifest)) { continue }
            $entry = [regex]::Match([IO.File]::ReadAllText($manifest), '"installdir"\s+"([^"\\/:]+)"')
            if (!$entry.Success -or $entry.Groups[1].Value -in '.', '..') { continue }
            $candidate = Join-Path (Join-Path $apps 'common') $entry.Groups[1].Value
            if ([IO.File]::Exists((Join-Path $candidate 'WCMQ.exe'))) { return $candidate }
        }
    }
}

if (!$GameRoot) { $GameRoot = FindSteamGame }
if ($Action -eq 'Menu') {
    if ($GameRoot) {
        Write-Host "Jogo encontrado / Game found: $GameRoot"
        if ((Read-Host 'Enter = usar / use, M = pasta manual / manual folder') -eq 'M') { $GameRoot = $null }
    }
    if (!$GameRoot) { $GameRoot = (Read-Host 'Pasta do jogo / Game folder (steamapps\common\...)').Trim('"') }
}
if (!$GameRoot) { throw 'Jogo Steam não localizado. Informe -GameRoot / Steam game not found. Specify -GameRoot.' }
$root = (Get-Item -LiteralPath $GameRoot).FullName
$stateRoot = [IO.Path]::GetFullPath($StateRoot)
if ($stateRoot -eq $root -or $stateRoot.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use uma pasta de estado fora da instalação do jogo.'
}
$statePath = Join-Path $stateRoot 'install.json'
$journalPath = Join-Path $stateRoot 'pending.json'
$configRel = 'BepInEx/config/WinxControlOverhaul.json'
$pluginRel = 'BepInEx/plugins/WinxControlOverhaul.dll'
$loaderHash = '5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4'
$loaderUrl = 'https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip'
$managedPaths = '^(BepInEx/|dotnet/|winhttp\.dll$|\.doorstop_version$|doorstop_config\.ini$)'
$steamManifest = Join-Path (Split-Path -Parent (Split-Path -Parent $root)) "appmanifest_$($compat.appId).acf"

function RelativePath([string]$parent, [string]$child) {
    $child.Substring($parent.Length + 1).Replace('\','/')
}

function ReplaceFile([string]$source, [string]$destination) {
    if ([IO.File]::Exists($destination)) { [IO.File]::Replace($source, $destination, [NullString]::Value) }
    else { [IO.File]::Move($source, $destination) }
}

function SafeGamePath([string]$relative) {
    $path = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $relative))
    if (!$path.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Caminho fora da instalação: $relative"
    }
    for ($part = $path; $part -and $part.Length -ge $root.Length; $part = [IO.Path]::GetDirectoryName($part)) {
        $item = Get-Item -Force -LiteralPath $part -ErrorAction SilentlyContinue
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Link ou ponto de junção encontrado: $part"
        }
    }
    $path
}

function HashFile([string]$path) {
    (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}

function ReadBuild {
    $manifest = Get-Content -Raw -LiteralPath $steamManifest
    if ($manifest -notmatch ('"appid"\s+"' + $compat.appId + '"') -or
        $manifest -notmatch '"buildid"\s+"(\d+)"') {
        throw 'Manifesto Steam inválido para o jogo.'
    }
    $Matches[1]
}

function VerifyGame {
    $build = ReadBuild
    if ($build -ne $compat.publicSteamBuild -or !$compat.builds.ContainsKey($build)) {
        throw "Build Steam $build sem validação para esta distribuição / Unsupported build."
    }
    foreach ($file in $compat.builds[$build].Keys) {
        if ((HashFile (SafeGamePath $file)) -ne $compat.builds[$build][$file]) {
            throw "Hash divergente na build ${build}: $file"
        }
    }
    $build
}

function RequireClosed {
    if (Get-Process -Name WCMQ -ErrorAction SilentlyContinue) {
        throw 'Feche Moonlight Quest antes de fazer esta alteração.'
    }
}

function WriteJson([string]$path, $value) {
    $temporary = "$path.$([Guid]::NewGuid().ToString('N')).tmp"
    try {
        [IO.File]::WriteAllText($temporary, ($value | ConvertTo-Json -Depth 15) + [Environment]::NewLine)
        ReplaceFile $temporary $path
    }
    finally {
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}

function ReadState {
    if (!(Test-Path -LiteralPath $statePath)) { return $null }
    $state = ReadJson $statePath
    if ($state.root -ne $root -or $state.appId -ne $compat.appId) {
        throw 'O registro de instalação pertence a outro caminho.'
    }
    foreach ($relative in $state.files.Keys) {
        if ($relative -notmatch $managedPaths -or $relative -match '(^|/)\.\.(/|$)|[:\\]') {
            throw "Caminho inesperado no registro: $relative"
        }
    }
    $state
}

function RecoverPending {
    if (![IO.File]::Exists($journalPath)) { return }
    RequireClosed
    $pending = ReadJson $journalPath
    if ($pending.root -ne $root) { throw 'Recuperação pendente em outra biblioteca / Recovery belongs to another library.' }
    $state = ReadState
    if ($pending.operation -eq 'install') {
        if (!$state) {
            foreach ($relative in $pending.files.Keys) {
                if ($relative -notmatch $managedPaths -or $relative -match '(^|/)\.\.(/|$)|[:\\]') {
                    throw "Caminho inesperado na recuperação: $relative"
                }
                $path = SafeGamePath $relative
                if ([IO.File]::Exists($path) -and (HashFile $path) -ne $pending.files[$relative]) {
                    throw "Arquivo alterado após interrupção / Changed file: $relative"
                }
            }
            foreach ($relative in $pending.files.Keys) {
                foreach ($entry in @($relative, "$relative.wco-installing")) {
                    $target = SafeGamePath $entry
                    if ([IO.File]::Exists($target)) { [IO.File]::Delete($target) }
                }
            }
            foreach ($relative in $pending.newDirectories | Sort-Object Length -Descending) {
                $dir = SafeGamePath $relative
                if ([IO.Directory]::Exists($dir) -and ![IO.Directory]::EnumerateFileSystemEntries($dir).GetEnumerator().MoveNext()) {
                    [IO.Directory]::Delete($dir)
                }
            }
        }
    }
    elseif ($pending.operation -eq 'update') {
        if (!$state -or $pending.previous -notmatch '^[A-F0-9]{64}$' -or $pending.next -notmatch '^[A-F0-9]{64}$') {
            throw 'Registro de recuperação inválido / Invalid recovery journal.'
        }
        $path = SafeGamePath $pluginRel
        $current = HashFile $path
        if ($current -ne $state.files[$pluginRel]) {
            $backup = Join-Path $stateRoot "previous-$($pending.previous).dll"
            if ($current -ne $pending.next -or $state.files[$pluginRel] -ne $pending.previous -or
                (HashFile $backup) -ne $pending.previous) {
                throw 'DLL inesperado durante recuperação / Unexpected DLL during recovery.'
            }
            $rollback = SafeGamePath "$pluginRel.wco-updating"
            [IO.File]::Copy($backup, $rollback, $false)
            ReplaceFile $rollback $path
        }
        [IO.File]::Delete((SafeGamePath "$pluginRel.wco-updating"))
    }
    else { throw 'Operação de recuperação desconhecida / Unknown recovery operation.' }
    [IO.File]::Delete($journalPath)
    Write-Host 'Recuperação concluída / Recovery completed.'
}

function FindConflicts {
    $markers = 'BepInEx','dotnet','winhttp.dll','doorstop_config.ini','.doorstop_version',
        'version.dll','dxgi.dll','dinput8.dll','winmm.dll','d3d11.dll','d3d12.dll',
        'xinput1_3.dll','xinput1_4.dll','dsound.dll','MelonLoader','Mods','Plugins','UserData',
        'ReShade.ini','reshade-shaders','steam_appid.txt'
    Get-ChildItem -Force -LiteralPath $root | Where-Object {
        $_.Name -in $markers -or $_.Extension -in '.asi', '.addon', '.addon64'
    } | Select-Object -ExpandProperty Name
}

function NewProfile {
    $profile = ReadJson (Join-Path $project 'config\WinxControlOverhaul.json')
    $profile.profile = $InitialProfile
    $profile
}

function VerifiedPackage {
    $package = Join-Path $project 'payload\WinxControlOverhaul.dll'
    $checksum = (Get-Content -Raw -LiteralPath (Join-Path $project 'payload\WinxControlOverhaul.sha256')).Trim()
    if ($checksum -notmatch '^[A-F0-9]{64}$' -or (HashFile $package) -ne $checksum) {
        throw 'O plugin não corresponde ao pacote local validado.'
    }
    $package
}

function InstallMod {
    RequireClosed
    if ($null -ne (ReadState)) { throw 'A instalação já está registrada. Use Status, Split ou Original.' }
    $build = VerifyGame
    $conflicts = @(FindConflicts)
    $sharedLoader = $conflicts -contains 'BepInEx'
    $unexpected = @($conflicts | Where-Object {
        !$sharedLoader -or $_ -notin 'BepInEx','dotnet','winhttp.dll','doorstop_config.ini','.doorstop_version'
    })
    if ($unexpected.Count) { throw "Componentes conflitantes / conflicting components: $($unexpected -join ', ')." }

    $package = VerifiedPackage
    if (!$LoaderZip) {
        $LoaderZip = Join-Path $stateRoot 'BepInEx-be.793-x64.zip'
        if (!(Test-Path -LiteralPath $LoaderZip -PathType Leaf)) {
            $download = "$LoaderZip.download"
            try {
                Invoke-WebRequest -UseBasicParsing -Uri $loaderUrl -OutFile $download
                if ((HashFile $download) -ne $loaderHash) { throw 'SHA-256 do download do BepInEx divergente.' }
                [IO.File]::Move($download, $LoaderZip)
            }
            finally { [IO.File]::Delete($download) }
        }
    }
    if ((HashFile $LoaderZip) -ne $loaderHash) { throw 'SHA-256 do pacote BepInEx divergente.' }

    $stage = Join-Path $stateRoot ('stage-' + [Guid]::NewGuid().ToString('N'))
    $owned = [ordered]@{}
    [void][IO.Directory]::CreateDirectory($stage)
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($LoaderZip, $stage)
        $plan = [ordered]@{}
        foreach ($file in Get-ChildItem -LiteralPath $stage -File -Recurse -Force) {
            $relative = RelativePath $stage $file.FullName
            if ($relative -eq 'changelog.txt') { continue }
            if ($relative -notmatch $managedPaths) {
                throw "Arquivo não esperado no carregador: $relative"
            }
            if ($sharedLoader) {
                $existing = SafeGamePath $relative
                if (![IO.File]::Exists($existing) -or (HashFile $existing) -ne (HashFile $file.FullName)) {
                    throw "BepInEx existente difere da versão fixada / Existing loader differs from pinned build: $relative"
                }
            }
            else { $plan[$relative] = $file.FullName }
        }
        $profileFile = Join-Path $stage 'profile.json'
        WriteJson $profileFile (NewProfile)
        $plan[$configRel] = $profileFile
        $plan[$pluginRel] = $package
        $newDirectories = @{}
        foreach ($relative in $plan.Keys) {
            $target = SafeGamePath $relative
            if ((Test-Path -LiteralPath $target) -or (Test-Path -LiteralPath (SafeGamePath "$relative.wco-installing"))) {
                throw "Destino já existe: $relative"
            }
            for ($dir = [IO.Path]::GetDirectoryName($target); ![IO.Directory]::Exists($dir); $dir = [IO.Path]::GetDirectoryName($dir)) {
                $newDirectories[(RelativePath $root $dir)] = $true
            }
            $owned[$relative] = HashFile $plan[$relative]
        }
        WriteJson $journalPath @{ root = $root; files = $owned; operation = 'install'; newDirectories = @($newDirectories.Keys) }
        try {
            RequireClosed
            foreach ($relative in $plan.Keys) {
                $destination = SafeGamePath $relative
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
                $partial = SafeGamePath "$relative.wco-installing"
                if ([IO.File]::Exists($partial)) { throw "Arquivo temporário já existe: $partial" }
                [IO.File]::Copy($plan[$relative], $partial, $false)
                [IO.File]::Move($partial, $destination)
            }
            WriteJson $statePath @{ appId = $compat.appId; root = $root; build = $build; files = $owned; sharedLoader = $sharedLoader }
            [IO.File]::Delete($journalPath)
        }
        catch {
            RecoverPending
            throw
        }
        "Instalado / installed. Build $build. Perfil / profile: $InitialProfile"
    }
    finally {
        if ($stage.StartsWith($stateRoot + '\', [StringComparison]::OrdinalIgnoreCase) -and
            [IO.Directory]::Exists($stage)) { [IO.Directory]::Delete($stage, $true) }
    }
}

function UpdateMod {
    RequireClosed
    $state = ReadState
    if (!$state) { throw 'Instale o mod primeiro.' }
    $build = VerifyGame
    $package = VerifiedPackage
    $destination = SafeGamePath $pluginRel
    $existing = HashFile $destination
    if ($existing -ne $state.files[$pluginRel]) { throw 'O DLL instalado mudou fora da ferramenta.' }
    $updated = HashFile $package
    if ($existing -eq $updated) { 'O DLL validado já está instalado.'; return }

    $backup = Join-Path $stateRoot ("previous-$existing.dll")
    if (![IO.File]::Exists($backup)) { [IO.File]::Copy($destination, $backup, $false) }
    if ((HashFile $backup) -ne $existing) { throw 'O backup não corresponde ao DLL instalado.' }

    $staged = SafeGamePath "$pluginRel.wco-updating"
    if ([IO.File]::Exists($staged)) { throw "Arquivo temporário já existe: $staged" }
    WriteJson $journalPath @{ root = $root; operation = 'update'; previous = $existing; next = $updated }
    try {
        [IO.File]::Copy($package, $staged, $false)
        if ((HashFile $staged) -ne $updated) { throw 'O DLL temporário está divergente.' }
        RequireClosed
        ReplaceFile $staged $destination
        $state.files[$pluginRel] = $updated
        $state.build = $build
        WriteJson $statePath $state
        [IO.File]::Delete($journalPath)
    }
    catch {
        RecoverPending
        throw
    }
    'DLL do mod atualizado. O perfil instalado foi preservado.'
}

function SetProfile([string]$mode) {
    RequireClosed
    $state = ReadState
    if (!$state) { throw 'Instale o mod primeiro.' }
    if ($mode -eq 'split') {
        $build = VerifyGame
        if ((HashFile (SafeGamePath $pluginRel)) -ne $state.files[$pluginRel]) {
            throw 'O DLL instalado mudou. O perfil split não foi ativado.'
        }
    }
    $path = SafeGamePath $configRel
    try {
        $profile = if (Test-Path -LiteralPath $path) {
            ReadJson $path
        } else { NewProfile }
        if ($profile -isnot [System.Collections.IDictionary]) { throw 'O perfil deve ser um objeto JSON.' }
    }
    catch {
        if ($mode -ne 'original') { throw }
        $backup = Join-Path $stateRoot ('invalid-profile-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.json')
        [IO.File]::Copy($path, $backup, $false)
        $profile = NewProfile
        Write-Warning "Perfil ilegível arquivado em $backup."
    }
    $profile.profile = $mode
    WriteJson $path $profile
    $saved = ReadJson $path
    if ($saved.profile -ne $mode) { throw 'Não foi possível confirmar o perfil salvo.' }
    "Perfil gravado: $mode"
}

function ResetProfile {
    RequireClosed
    if (!(ReadState)) { throw 'Instale o mod primeiro / Install the mod first.' }
    [void](VerifyGame)
    $path = SafeGamePath $configRel
    if ([IO.File]::Exists($path)) {
        $backup = Join-Path $stateRoot ("profile-" + [Guid]::NewGuid().ToString('N') + ".json")
        [IO.File]::Copy($path, $backup, $false)
    }
    WriteJson $path (NewProfile)
    'Configuração padrão restaurada / Default configuration restored.'
}

function ReadTree([string]$relative) {
    $path = SafeGamePath $relative
    if (!(Test-Path -LiteralPath $path -PathType Container)) { return }
    foreach ($item in Get-ChildItem -LiteralPath $path -Force) {
        $child = "$relative/$($item.Name)"
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link encontrado: $child" }
        if ($item.PSIsContainer) { ReadTree $child }
        $item
    }
}

function IsLoaderOutput([string]$relative) {
    $relative -match '^BepInEx/(?:interop/|unity-libs/|cache/|config/BepInEx\.cfg$|(?:ErrorLog|LogOutput)\.log$)'
}

function UninstallMod {
    RequireClosed
    $state = ReadState
    if (!$state) { 'Sem instalação registrada para remover.'; return }
    $trees = @(ReadTree 'BepInEx') + @(ReadTree 'dotnet')
    $unknown = @($trees | Where-Object { !$_.PSIsContainer } | ForEach-Object {
        $relative = RelativePath $root $_.FullName
        if (!$state.files.ContainsKey($relative) -and !(IsLoaderOutput $relative)) { $relative }
    })
    $external = @(FindConflicts | Where-Object { $_ -notin 'BepInEx','dotnet','winhttp.dll','doorstop_config.ini','.doorstop_version' })
    $hasOtherMods = $state.sharedLoader -or $unknown.Count -ne 0 -or $external.Count -ne 0
    $unknown += $external
    foreach ($relative in @($state.files.Keys)) {
        $path = SafeGamePath $relative
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { continue }
        if ($relative -ne $configRel -and (HashFile $path) -ne $state.files[$relative]) {
            if ($relative -eq $pluginRel) { throw "O plugin foi substituído. Confirme sua origem antes de removê-lo: $path" }
            $hasOtherMods = $true
            $unknown += "$relative (alterado)"
        }
    }
    foreach ($relative in @($pluginRel, $configRel)) { [IO.File]::Delete((SafeGamePath $relative)) }
    if ($hasOtherMods) {
        Write-Warning "Mod removido. Carregador e arquivos adicionais foram preservados: $($unknown -join ', ')"
    }
    else {
        foreach ($relative in $state.files.Keys) { [IO.File]::Delete((SafeGamePath $relative)) }
        foreach ($item in $trees) {
            $relative = RelativePath $root $item.FullName
            $path = SafeGamePath $relative
            if (!$item.PSIsContainer -and (IsLoaderOutput $relative)) { [IO.File]::Delete($path) }
            if ($item.PSIsContainer -and ![IO.Directory]::EnumerateFileSystemEntries($path).GetEnumerator().MoveNext()) {
                [IO.Directory]::Delete($path)
            }
        }
        foreach ($relative in @('BepInEx','dotnet')) {
            $path = SafeGamePath $relative
            if ([IO.Directory]::Exists($path) -and ![IO.Directory]::EnumerateFileSystemEntries($path).GetEnumerator().MoveNext()) {
                [IO.Directory]::Delete($path)
            }
        }
        'Mod e componentes exclusivos removidos.'
    }
    [IO.File]::Delete($statePath)
}

function Status {
    $state = ReadState
    "Steam app $($compat.appId), build $(ReadBuild)"
    "Instalação registrada: $($null -ne $state)"
    if (!$state) { FindConflicts; return }
    $dll = SafeGamePath $pluginRel
    if (![IO.File]::Exists($dll)) { Write-Warning 'DLL ausente / DLL missing.' }
    elseif ((HashFile $dll) -ne $state.files[$pluginRel]) { Write-Warning 'SHA-256 do DLL divergente / DLL hash mismatch.' }
    else { "SHA-256 do DLL / DLL SHA-256: $($state.files[$pluginRel])" }
    $path = SafeGamePath $configRel
    if (Test-Path -LiteralPath $path) {
        Get-Content -Raw -LiteralPath $path
    }
}

function CopyDiagnostic([string]$source, [string]$target) {
    if (![IO.File]::Exists($source)) { return }
    $inputStream = [IO.File]::Open($source, 'Open', 'Read', 'ReadWrite,Delete')
    try {
        if ([IO.Path]::GetExtension($source) -eq '.log') {
            $reader = [IO.StreamReader]::new($inputStream)
            $writer = [IO.StreamWriter]::new($target)
            try {
                while ($null -ne ($line = $reader.ReadLine())) {
                    $privatePaths = @($root, $env:USERPROFILE) | ForEach-Object { [regex]::Escape($_) }
                    $writer.WriteLine(($line -replace ($privatePaths -join '|'), '[LocalPath]' -replace '\b7656119\d{10}\b', '[SteamID]'))
                }
            }
            finally { $writer.Dispose(); $reader.Dispose() }
        } else {
            $outputStream = [IO.File]::Create($target)
            try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
        }
    }
    finally { $inputStream.Dispose() }
}

function CollectLogs {
    $folder = Join-Path $stateRoot ('diagnostics\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    [void][IO.Directory]::CreateDirectory($folder)
    Status | Set-Content -LiteralPath (Join-Path $folder 'status.txt') -Encoding utf8
    foreach ($relative in @('BepInEx/LogOutput.log','BepInEx/ErrorLog.log',$configRel)) {
        CopyDiagnostic (SafeGamePath $relative) (Join-Path $folder ([IO.Path]::GetFileName($relative)))
    }
    $unity = Join-Path $env:USERPROFILE 'AppData\LocalLow\Balio Studio SRL\Winx Club - Moonlight Quest'
    foreach ($file in @('Player.log','Player-prev.log')) {
        $path = Join-Path $unity $file
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $item = Get-Item -LiteralPath $path
            if ($item.LastWriteTimeUtc -ge (Get-Date).ToUniversalTime().AddDays(-2)) {
                CopyDiagnostic $path (Join-Path $folder $file)
            }
        }
    }
    'Anote a cena, o dispositivo, a ação e o resultado observado. Revise os logs antes de compartilhá-los. / Record scene, device, input and result. Review logs before sharing.' |
        Set-Content -LiteralPath (Join-Path $folder 'repro.txt') -Encoding utf8
    $folder
}

function Invoke-Installer([string]$operation) {
    [void][IO.Directory]::CreateDirectory($stateRoot)
    $lock = [IO.File]::Open((Join-Path $stateRoot 'manager.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
    try {
        RecoverPending
        switch ($operation) {
        InstallOrUpdate { if (ReadState) { UpdateMod } else { InstallMod } }
        Install   { InstallMod }
        Update    { UpdateMod }
        Split     { SetProfile 'split' }
        Original  { SetProfile 'original' }
        Uninstall { UninstallMod }
        Logs      { CollectLogs }
        Status    { Status }
        Reset     { ResetProfile }
        }
    }
    finally { $lock.Dispose() }
}

if ($Action -ne 'Menu') { Invoke-Installer $Action; return }
$choices = @{ '1' = 'InstallOrUpdate'; '2' = 'Split'; '3' = 'Original'; '4' = 'Status'; '5' = 'Logs'; '6' = 'Uninstall'; '8' = 'Reset' }
do {
    Write-Host @'
1  Instalar ou atualizar / Install or update
2  Ativar controles separados / Activate split controls
3  Restaurar controles originais / Use original controls
4  Verificar instalação / Check installation
5  Coletar logs / Collect logs
6  Desinstalar / Uninstall
7  Sair / Exit
8  Restaurar configuração padrão / Reset default configuration
'@
    $option = Read-Host 'Opção / Choice'
    if (!$choices.ContainsKey($option)) { continue }
    if ($option -in '1','8') {
        $profileChoice = Read-Host 'Enter = split (recomendado / recommended), O = original'
        $InitialProfile = if ($profileChoice -eq 'O') { 'original' } else { 'split' }
    }
    if ($option -eq '6' -and (Read-Host 'Remover / Remove? [S/Y]') -notin 'S','Y') { continue }
    try { Invoke-Installer $choices[$option] }
    catch { Write-Warning $_.Exception.Message }
} until ($option -eq '7')
