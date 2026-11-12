#requires -Version 5.1
# Moteur d'OptiWin : lecture des réglages (data/*.json), registre, sauvegarde de l'état d'origine,
# audit, application, annulation. Compatible Windows PowerShell 5.1 et PowerShell 7.
# Chargé par OptiWin.ps1 (ligne de commande) et OptiWin.Gui.ps1 (interface).

$script:OWRoot = Split-Path -Parent $PSScriptRoot
$script:OWModuleKeys = @('Explorateur', 'Bureau', 'Recherche', 'Tranquillite', 'Developpeur', 'Applications')

$script:OWStateDir = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA 'OptiWin' } else { Join-Path ([IO.Path]::GetTempPath()) 'OptiWin' }
$script:OWStateFile = Join-Path $script:OWStateDir 'etat-origine.json'

# Quand OptiWin est relancé en administrateur pour un réglage système, « HKCU » doit rester la ruche
# de l'utilisateur d'origine, même si l'élévation s'est faite avec un autre compte.
$script:OWTargetSid = $null

function Set-OWStateDir {
    param([string]$Path)
    $script:OWStateDir = $Path
    $script:OWStateFile = Join-Path $Path 'etat-origine.json'
}

# ---------------------------------------------------------------------------
# Définitions (data/*.json)
# ---------------------------------------------------------------------------

function ConvertTo-OWHashtable {
    param($Object)
    $table = @{}
    foreach ($p in $Object.PSObject.Properties) { $table[$p.Name] = $p.Value }
    return $table
}

function Get-OWData {
    # Renvoie @{ Modules = ...; Tweaks = ... } à partir des fichiers data/<Module>.json.
    param([string]$Root = $script:OWRoot)

    $modules = New-Object System.Collections.Generic.List[object]
    $tweaks = New-Object System.Collections.Generic.List[object]
    $seen = @{}

    foreach ($key in $script:OWModuleKeys) {
        $file = Join-Path (Join-Path $Root 'data') "$key.json"
        $doc = [IO.File]::ReadAllText($file) | ConvertFrom-Json
        $modules.Add(@{
                Key         = [string]$doc.key
                Label       = [string]$doc.label
                Description = [string]$doc.description
                OptIn       = [bool]$doc.optIn
            })

        foreach ($raw in @($doc.tweaks)) {
            $t = ConvertTo-OWHashtable $raw
            $id = [string]$t['Id']
            if (-not $id) { throw "$key.json : un réglage n'a pas d'identifiant." }
            if ($seen.ContainsKey($id)) { throw "Identifiant de réglage en double : $id" }
            $seen[$id] = $true

            $t['Module'] = [string]$doc.key
            if (-not $t.ContainsKey('Kind')) { $t['Kind'] = 'Registry' }
            foreach ($flag in 'Recommended', 'Admin', 'Advanced') { $t[$flag] = [bool]$t[$flag] }
            if ($t.ContainsKey('Reversible')) { $t['Reversible'] = [bool]$t['Reversible'] }
            else { $t['Reversible'] = ($t['Kind'] -ne 'Appx') }
            if (-not $t.ContainsKey('MinBuild')) { $t['MinBuild'] = 0 }

            switch ($t['Kind']) {
                'Registry' {
                    $t['Registry'] = @($t['Registry'])
                    if ($t['Registry'].Count -eq 0) { throw "$id : aucune valeur de registre définie." }
                }
                'Custom' {
                    if (-not $script:OWHandlers.ContainsKey([string]$t['Handler'])) { throw "$id : gestionnaire inconnu « $($t['Handler']) »." }
                }
                'Winget' { if (-not $t['PackageId']) { throw "$id : packageId manquant." } }
                'Appx' { if (-not $t['PackageName']) { throw "$id : packageName manquant." } }
                default { throw "$id : type de réglage inconnu « $($t['Kind']) »." }
            }
            if ($t['Precondition'] -and -not $script:OWPreconditions.ContainsKey([string]$t['Precondition'])) {
                throw "$id : condition inconnue « $($t['Precondition']) »."
            }
            if ($t['Satisfied'] -and -not $script:OWSatisfied.ContainsKey([string]$t['Satisfied'])) {
                throw "$id : test inconnu « $($t['Satisfied']) »."
            }
            $tweaks.Add($t)
        }
    }
    return @{ Modules = $modules.ToArray(); Tweaks = $tweaks.ToArray() }
}

function Get-OWTitle {
    # Titre complet pour la ligne de commande (l'interface affiche un bouton à la place du verbe).
    param($Tweak)
    switch ($Tweak.Kind) {
        'Appx' { return "Désinstaller $($Tweak.Title)" }
        'Winget' { return "Installer $($Tweak.Title)" }
        default { return [string]$Tweak.Title }
    }
}

function Get-OWTechLines {
    # Ce que le réglage fait concrètement, affiché dans le détail de l'interface.
    param($Tweak)
    switch ($Tweak.Kind) {
        'Registry' {
            return @($Tweak.Registry | ForEach-Object {
                    $name = if ($_.Name -eq '') { '(par défaut)' } else { $_.Name }
                    $value = if ([string]$_.Value -eq '') { '""' } else { $_.Value }
                    "$($_.Path)\$name = $value"
                })
        }
        'Winget' { return @("Installe le paquet « $($Tweak.PackageId) » avec winget, le gestionnaire de paquets de Windows.") }
        'Appx' { return @("Désinstalle le paquet « $($Tweak.PackageName) » pour votre compte uniquement.") }
        default { return @([string]$Tweak.Detail) }
    }
}

# ---------------------------------------------------------------------------
# Registre (accès bas niveau via .NET, vue 64 bits, gère la valeur par défaut)
# ---------------------------------------------------------------------------

function Split-OWRegPath {
    param([string]$Path)
    $parts = $Path -split '\\', 2
    switch ($parts[0]) {
        'HKCU' {
            if ($script:OWTargetSid) {
                return [pscustomobject]@{ Hive = [Microsoft.Win32.RegistryHive]::Users; SubKey = "$($script:OWTargetSid)\$($parts[1])" }
            }
            return [pscustomobject]@{ Hive = [Microsoft.Win32.RegistryHive]::CurrentUser; SubKey = $parts[1] }
        }
        'HKLM' { return [pscustomobject]@{ Hive = [Microsoft.Win32.RegistryHive]::LocalMachine; SubKey = $parts[1] } }
        default { throw "Ruche de registre non supportée : $($parts[0])" }
    }
}

function Open-OWBaseKey {
    param($Hive)
    [Microsoft.Win32.RegistryKey]::OpenBaseKey($Hive, [Microsoft.Win32.RegistryView]::Registry64)
}

function Get-OWRegEntry {
    param([string]$Path, [string]$Name)
    $p = Split-OWRegPath $Path
    $base = Open-OWBaseKey $p.Hive
    try {
        $key = $base.OpenSubKey($p.SubKey, $false)
        if ($null -eq $key) {
            return [pscustomobject]@{ KeyExists = $false; ValueExists = $false; Kind = $null; Value = $null }
        }
        try {
            if (@($key.GetValueNames()) -notcontains $Name) {
                return [pscustomobject]@{ KeyExists = $true; ValueExists = $false; Kind = $null; Value = $null }
            }
            $kind = [string]$key.GetValueKind($Name)
            $value = $key.GetValue($Name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            return [pscustomobject]@{ KeyExists = $true; ValueExists = $true; Kind = $kind; Value = $value }
        }
        finally { $key.Close() }
    }
    finally { $base.Close() }
}

function Set-OWRegEntry {
    param([string]$Path, [string]$Name, [string]$Kind, $Value)
    $p = Split-OWRegPath $Path
    $base = Open-OWBaseKey $p.Hive
    try {
        $key = $base.CreateSubKey($p.SubKey)
        try {
            $valueKind = [Microsoft.Win32.RegistryValueKind]$Kind
            switch ($Kind) {
                'DWord' { $typed = [int]$Value }
                'QWord' { $typed = [long]$Value }
                'MultiString' { $typed = [string[]]@($Value) }
                'Binary' { $typed = [byte[]]@($Value) }
                default { $typed = [string]$Value }
            }
            $key.SetValue($Name, $typed, $valueKind)
        }
        finally { $key.Close() }
    }
    finally { $base.Close() }
}

function Remove-OWRegValue {
    param([string]$Path, [string]$Name)
    $p = Split-OWRegPath $Path
    $base = Open-OWBaseKey $p.Hive
    try {
        $key = $base.OpenSubKey($p.SubKey, $true)
        if ($null -ne $key) {
            try { $key.DeleteValue($Name, $false) } finally { $key.Close() }
        }
    }
    finally { $base.Close() }
}

function Test-OWRegKey {
    param([string]$Path)
    $p = Split-OWRegPath $Path
    $base = Open-OWBaseKey $p.Hive
    try {
        $key = $base.OpenSubKey($p.SubKey, $false)
        if ($null -eq $key) { return $false }
        $key.Close()
        return $true
    }
    finally { $base.Close() }
}

function Test-OWRegKeyEmpty {
    param([string]$Path)
    $p = Split-OWRegPath $Path
    $base = Open-OWBaseKey $p.Hive
    try {
        $key = $base.OpenSubKey($p.SubKey, $false)
        if ($null -eq $key) { return $true }
        try { return ($key.SubKeyCount -eq 0 -and $key.ValueCount -eq 0) } finally { $key.Close() }
    }
    finally { $base.Close() }
}

function Remove-OWRegKey {
    param([string]$Path)
    $p = Split-OWRegPath $Path
    $base = Open-OWBaseKey $p.Hive
    try { $base.DeleteSubKeyTree($p.SubKey, $false) } finally { $base.Close() }
}

function Get-OWMissingRoot {
    # Renvoie la première clé du chemin qui n'existe pas encore (celle que l'on va créer), ou $null.
    param([string]$Path)
    $parts = $Path -split '\\'
    for ($i = 2; $i -le $parts.Count; $i++) {
        $candidate = ($parts[0..($i - 1)]) -join '\'
        if (-not (Test-OWRegKey $candidate)) { return $candidate }
    }
    return $null
}

function Remove-OWEmptyRegKeys {
    # Supprime les clés vides créées par OptiWin, de $Path en remontant jusqu'à $StopAt inclus.
    param([string]$Path, [string]$StopAt)
    if (-not $StopAt -or -not $Path.StartsWith($StopAt, [StringComparison]::OrdinalIgnoreCase)) { return }
    $current = $Path
    while ($current.Length -ge $StopAt.Length) {
        if (Test-OWRegKey $current) {
            if (-not (Test-OWRegKeyEmpty $current)) { break }
            Remove-OWRegKey $current
        }
        if ($current.Length -eq $StopAt.Length) { break }
        $i = $current.LastIndexOf('\')
        if ($i -lt 0) { break }
        $current = $current.Substring(0, $i)
    }
}

function Test-OWRegMatch {
    param($Entry)
    $cur = Get-OWRegEntry $Entry.Path $Entry.Name
    if (-not $cur.ValueExists) { return $false }
    if ($cur.Kind -ne $Entry.Type) { return $false }
    if ($Entry.Type -eq 'DWord' -or $Entry.Type -eq 'QWord') {
        return ([long]$cur.Value -eq [long]$Entry.Value)
    }
    return ([string]$cur.Value -ceq [string]$Entry.Value)
}

# ---------------------------------------------------------------------------
# Système
# ---------------------------------------------------------------------------

function Test-OWAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal $identity
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-OWBuild {
    $e = Get-OWRegEntry 'HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'CurrentBuildNumber'
    if ($e.ValueExists) { return [int]$e.Value }
    return [Environment]::OSVersion.Version.Build
}

function Restart-OWExplorer {
    Get-Process -Name explorer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 3
    if (-not (Get-Process -Name explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }
}

# ---------------------------------------------------------------------------
# winget et applications du Store
# ---------------------------------------------------------------------------

function Test-OWWingetAvailable {
    return [bool](Get-Command winget.exe -ErrorAction SilentlyContinue)
}

function Test-OWWingetInstalled {
    param([string]$PackageId)
    if (-not (Test-OWWingetAvailable)) { return $false }
    # En 5.1, la sortie d'erreur d'un exécutable devient une erreur PowerShell : ne pas l'arrêter.
    $ErrorActionPreference = 'Continue'
    $null = & winget.exe list --id $PackageId --exact --accept-source-agreements 2>&1
    return ($LASTEXITCODE -eq 0)
}

function Invoke-OWWinget {
    param([ValidateSet('install', 'uninstall')][string]$Verb, [string]$PackageId)
    $ErrorActionPreference = 'Continue'
    if ($Verb -eq 'install') {
        $null = & winget.exe install --id $PackageId --exact --silent --accept-package-agreements --accept-source-agreements 2>&1
    }
    else {
        $null = & winget.exe uninstall --id $PackageId --exact --silent 2>&1
    }
    if ($LASTEXITCODE -ne 0) { throw "winget $Verb $PackageId a échoué (code $LASTEXITCODE)." }
}

function Test-OWAppxInstalled {
    param([string]$PackageName)
    return [bool](Get-AppxPackage -Name $PackageName -ErrorAction SilentlyContinue)
}

function Remove-OWAppx {
    param([string]$PackageName)
    Get-AppxPackage -Name $PackageName | Remove-AppxPackage -ErrorAction Stop
}

# ---------------------------------------------------------------------------
# Profil PowerShell (bloc délimité, ajouté/retiré sans toucher au reste du fichier)
# ---------------------------------------------------------------------------

$script:OWProfileBegin = '# >>> OptiWin >>>'
$script:OWProfileEnd = '# <<< OptiWin <<<'

# Contenu volontairement en ASCII : le profil doit se lire correctement quel que soit l'encodage.
$script:OWProfileBody = @'
# Bloc gere par OptiWin. Pour le retirer : Historique d'OptiWin, ou
#   .\OptiWin.ps1 -Restore -Id developpeur.profil-powershell

# UTF-8 pour les programmes externes (accents corrects dans git, python, node...).
try {
    $__owUtf8 = New-Object System.Text.UTF8Encoding $false
    [Console]::OutputEncoding = $__owUtf8
    $OutputEncoding = $__owUtf8
} catch { }
Remove-Variable -Name __owUtf8 -ErrorAction SilentlyContinue

# Windows PowerShell 5.1 : fichiers en UTF-8 au lieu d'UTF-16/ANSI, et vrai curl/wget.
if ($PSVersionTable.PSVersion.Major -lt 6) {
    $PSDefaultParameterValues['Out-File:Encoding'] = 'utf8'
    $PSDefaultParameterValues['Set-Content:Encoding'] = 'utf8'
    $PSDefaultParameterValues['Add-Content:Encoding'] = 'utf8'
    Remove-Item -Path Alias:curl, Alias:wget -Force -ErrorAction SilentlyContinue
}

# Saisie : menu de completion sur Tab, recherche dans l'historique avec les fleches,
# suggestions grisees basees sur l'historique (PSReadLine 2.1+).
$__owPsrl = Get-Module -Name PSReadLine | Select-Object -First 1
if ($__owPsrl) {
    Set-PSReadLineKeyHandler -Key Tab -Function MenuComplete
    Set-PSReadLineKeyHandler -Key UpArrow -Function HistorySearchBackward
    Set-PSReadLineKeyHandler -Key DownArrow -Function HistorySearchForward
    if ($__owPsrl.Version -ge [version]'2.1.0') {
        try { Set-PSReadLineOption -PredictionSource History -ErrorAction Stop } catch { }
    }
}
Remove-Variable -Name __owPsrl -ErrorAction SilentlyContinue

# Recharge le PATH apres une installation, sans rouvrir le terminal.
function Update-SessionPath {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = (@($machine, $user) | Where-Object { $_ }) -join ';'
    Write-Host 'PATH recharge.'
}

# Equivalent de "which".
if (-not (Get-Command -Name which -ErrorAction SilentlyContinue)) {
    function which([string]$Name) { (Get-Command -Name $Name -ErrorAction Stop).Source }
}
'@

function Get-OWProfilePaths {
    $docs = [Environment]::GetFolderPath('MyDocuments')
    return @(
        (Join-Path (Join-Path $docs 'WindowsPowerShell') 'profile.ps1'),
        (Join-Path (Join-Path $docs 'PowerShell') 'profile.ps1')
    )
}

function Get-OWProfileBlock {
    $body = ($script:OWProfileBody.Trim()) -replace "`r?`n", "`r`n"
    return "$($script:OWProfileBegin)`r`n$body`r`n$($script:OWProfileEnd)"
}

function Set-OWBlockInText {
    param([string]$Text, [string]$Block)
    if ($null -eq $Text) { $Text = '' }
    $ord = [StringComparison]::Ordinal
    $b = $Text.IndexOf($script:OWProfileBegin, $ord)
    if ($b -ge 0) {
        $e = $Text.IndexOf($script:OWProfileEnd, $b, $ord)
        if ($e -ge 0) {
            $e += $script:OWProfileEnd.Length
            return $Text.Substring(0, $b) + $Block + $Text.Substring($e)
        }
    }
    if ($Text.Length -eq 0) { return $Block + "`r`n" }
    $sep = if ($Text.EndsWith("`n", $ord)) { "`r`n" } else { "`r`n`r`n" }
    return $Text + $sep + $Block + "`r`n"
}

function Remove-OWBlockFromText {
    param([string]$Text)
    if ($null -eq $Text) { return '' }
    $ord = [StringComparison]::Ordinal
    $b = $Text.IndexOf($script:OWProfileBegin, $ord)
    if ($b -lt 0) { return $Text }
    $e = $Text.IndexOf($script:OWProfileEnd, $b, $ord)
    if ($e -lt 0) { return $Text }
    $e += $script:OWProfileEnd.Length
    $rest = $Text.Substring($e)
    if ($rest.StartsWith("`r`n", $ord)) { $e += 2 }
    elseif ($rest.StartsWith("`n", $ord)) { $e += 1 }
    return $Text.Substring(0, $b) + $Text.Substring($e)
}

function Read-OWTextFile {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return [IO.File]::ReadAllText($Path)
}

function Write-OWTextFile {
    param([string]$Path, [string]$Text)
    $dir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding $true))
}

function Test-OWProfileBlock {
    $block = Get-OWProfileBlock
    foreach ($path in Get-OWProfilePaths) {
        $text = Read-OWTextFile $path
        if ($null -eq $text -or $text.IndexOf($block, [StringComparison]::Ordinal) -lt 0) { return $false }
    }
    return $true
}

function Get-OWProfileBackup {
    $files = foreach ($path in Get-OWProfilePaths) {
        [pscustomobject]@{ Path = $path; Existed = (Test-Path -LiteralPath $path) }
    }
    return @{ Files = @($files) }
}

function Set-OWProfileBlock {
    $block = Get-OWProfileBlock
    foreach ($path in Get-OWProfilePaths) {
        Write-OWTextFile $path (Set-OWBlockInText (Read-OWTextFile $path) $block)
    }
}

function Remove-OWProfileBlock {
    param($State)
    foreach ($f in @($State.Files)) {
        $text = Read-OWTextFile $f.Path
        if ($null -eq $text) { continue }
        $new = Remove-OWBlockFromText $text
        if (-not $f.Existed -and $new.Trim().Length -eq 0) { Remove-Item -LiteralPath $f.Path -Force }
        else { Write-OWTextFile $f.Path $new }
    }
}

# ---------------------------------------------------------------------------
# Python : alias du Store qui interceptent « python »
# ---------------------------------------------------------------------------

function Get-OWPythonStoreStubs {
    if (-not $env:LOCALAPPDATA) { return }
    $dir = Join-Path (Join-Path $env:LOCALAPPDATA 'Microsoft') 'WindowsApps'
    foreach ($name in 'python.exe', 'python3.exe') {
        $p = Join-Path $dir $name
        # File.Exists ne suit pas le point d'analyse (alias d'exécution d'application).
        if ([IO.File]::Exists($p)) { $p }
    }
}

# ---------------------------------------------------------------------------
# Comportements nommés dans data/*.json : "handler", "precondition", "satisfied"
# ---------------------------------------------------------------------------

# Réglages qui ne sont pas de simples valeurs de registre.
$script:OWHandlers = @{
    'profil-powershell' = @{
        Test   = { param($Tweak) Test-OWProfileBlock }
        Backup = { param($Tweak) Get-OWProfileBackup }
        Apply  = { param($Tweak) Set-OWProfileBlock }
        Undo   = { param($Tweak, $State) Remove-OWProfileBlock -State $State }
    }
    'alias-python'      = @{
        Test   = { param($Tweak) @(Get-OWPythonStoreStubs).Count -eq 0 }
        Backup = { param($Tweak) @{ Removed = @(Get-OWPythonStoreStubs) } }
        Apply  = { param($Tweak) foreach ($p in @(Get-OWPythonStoreStubs)) { [IO.File]::Delete($p) } }
        Undo   = { param($Tweak, $State) }
    }
    'git-longpaths'     = @{
        Test   = { param($Tweak) [string](& git.exe config --global --get core.longpaths) -eq 'true' }
        Backup = { param($Tweak) @{ Previous = [string](& git.exe config --global --get core.longpaths) } }
        Apply  = {
            param($Tweak)
            & git.exe config --global core.longpaths true
            if ($LASTEXITCODE -ne 0) { throw 'git config a échoué.' }
        }
        Undo   = {
            param($Tweak, $State)
            if ($State.Previous) { & git.exe config --global core.longpaths $State.Previous }
            else { & git.exe config --global --unset core.longpaths }
        }
    }
}

# Conditions : renvoient la raison pour laquelle le réglage ne concerne pas ce PC, ou rien.
$script:OWPreconditions = @{
    'windows-terminal'       = {
        param($Tweak)
        if (-not (Get-Command wt.exe -ErrorAction SilentlyContinue)) { "Windows Terminal n'est pas installé" }
    }
    'git'                    = {
        param($Tweak)
        if (-not (Get-Command git.exe -ErrorAction SilentlyContinue)) { "Git n'est pas installé" }
    }
    'python-store-absent'    = {
        param($Tweak)
        if (-not $env:LOCALAPPDATA) { return 'dossier LOCALAPPDATA introuvable' }
        $dir = Join-Path (Join-Path $env:LOCALAPPDATA 'Microsoft') 'WindowsApps'
        if (Get-ChildItem -LiteralPath $dir -Directory -Filter 'PythonSoftwareFoundation.Python*' -ErrorAction SilentlyContinue) {
            'Python vient du Microsoft Store : ces raccourcis sont les bons'
        }
    }
    'accessibilite-inactive' = {
        param($Tweak)
        foreach ($e in $Tweak.Registry) {
            $cur = Get-OWRegEntry $e.Path $e.Name
            if ($cur.ValueExists -and (([int]$cur.Value) -band 1)) {
                return "une aide à la saisie au clavier est activée sur ce PC, OptiWin n'y touche pas"
            }
        }
    }
}

# Autres états qui valent « déjà en place ».
$script:OWSatisfied = @{
    # Depuis Windows 11 22H2, « Laisser Windows décider » choisit déjà Windows Terminal.
    'terminal-auto' = {
        param($Tweak)
        if ((Get-OWBuild) -lt 22621) { return $false }
        $e = Get-OWRegEntry 'HKCU\Console\%%Startup' 'DelegationTerminal'
        return ((-not $e.ValueExists) -or ([string]$e.Value -eq '{00000000-0000-0000-0000-000000000000}'))
    }
}

# ---------------------------------------------------------------------------
# Opérations génériques sur un réglage
# ---------------------------------------------------------------------------

function Test-OWTweak {
    param($Tweak)
    switch ($Tweak.Kind) {
        'Registry' {
            foreach ($e in $Tweak.Registry) { if (-not (Test-OWRegMatch $e)) { return $false } }
            return $true
        }
        'Winget' { return (Test-OWWingetInstalled $Tweak.PackageId) }
        'Appx' { return (-not (Test-OWAppxInstalled $Tweak.PackageName)) }
        default {
            $handler = $script:OWHandlers[[string]$Tweak.Handler]
            return [bool](& $handler.Test $Tweak | Select-Object -Last 1)
        }
    }
}

function Get-OWTweakBackup {
    param($Tweak)
    switch ($Tweak.Kind) {
        'Registry' {
            $entries = foreach ($e in $Tweak.Registry) {
                $cur = Get-OWRegEntry $e.Path $e.Name
                [pscustomobject]@{
                    Path        = $e.Path
                    Name        = $e.Name
                    ValueExists = $cur.ValueExists
                    Kind        = $cur.Kind
                    Value       = $cur.Value
                    CreatedRoot = (Get-OWMissingRoot $e.Path)
                }
            }
            return @{ Entries = @($entries) }
        }
        'Winget' { return @{ Installed = (Test-OWWingetInstalled $Tweak.PackageId) } }
        'Appx' { return @{ Installed = (Test-OWAppxInstalled $Tweak.PackageName) } }
        default {
            $handler = $script:OWHandlers[[string]$Tweak.Handler]
            return (& $handler.Backup $Tweak | Select-Object -Last 1)
        }
    }
}

function Invoke-OWTweakApply {
    param($Tweak)
    switch ($Tweak.Kind) {
        'Registry' {
            foreach ($e in $Tweak.Registry) { Set-OWRegEntry -Path $e.Path -Name $e.Name -Kind $e.Type -Value $e.Value }
        }
        'Winget' { Invoke-OWWinget -Verb install -PackageId $Tweak.PackageId }
        'Appx' { Remove-OWAppx $Tweak.PackageName }
        default {
            $handler = $script:OWHandlers[[string]$Tweak.Handler]
            $null = & $handler.Apply $Tweak
        }
    }
}

function Invoke-OWTweakUndo {
    param($Tweak, $State)
    switch ($Tweak.Kind) {
        'Registry' {
            $entries = @($State.Entries)
            [array]::Reverse($entries)
            foreach ($s in $entries) {
                if ($s.ValueExists) { Set-OWRegEntry -Path $s.Path -Name $s.Name -Kind $s.Kind -Value $s.Value }
                else { Remove-OWRegValue -Path $s.Path -Name $s.Name }
                if ($s.CreatedRoot) { Remove-OWEmptyRegKeys -Path $s.Path -StopAt $s.CreatedRoot }
            }
        }
        'Winget' { if (-not $State.Installed) { Invoke-OWWinget -Verb uninstall -PackageId $Tweak.PackageId } }
        'Appx' { }
        default {
            $handler = $script:OWHandlers[[string]$Tweak.Handler]
            $null = & $handler.Undo $Tweak $State
        }
    }
}

function Get-OWTweakStatus {
    # Status : Applique, AFaire, Optionnel, NonApplicable, Erreur, ou Verification (avec -SkipSlow,
    # pour les vérifications lentes que l'interface demande ensuite une par une).
    param($Tweak, [int]$Build, [switch]$SkipSlow)

    $result = [pscustomobject]@{
        Id          = $Tweak.Id
        Module      = $Tweak.Module
        Title       = (Get-OWTitle $Tweak)
        Status      = $null
        Reason      = $null
        Recommended = [bool]$Tweak.Recommended
        Admin       = [bool]$Tweak.Admin
        Tweak       = $Tweak
    }

    if ($Tweak.MinBuild -and $Build -lt $Tweak.MinBuild) {
        $result.Status = 'NonApplicable'
        $result.Reason = if ($Build -lt 22000 -and $Tweak.MinBuild -ge 22000) { 'réservé à Windows 11' } else { 'nécessite une version plus récente de Windows' }
        return $result
    }
    if ($Tweak.Kind -eq 'Winget' -and -not (Test-OWWingetAvailable)) {
        $result.Status = 'NonApplicable'
        $result.Reason = "winget est introuvable : installez « Programme d'installation d'application » depuis le Microsoft Store"
        return $result
    }
    if ($Tweak.Kind -eq 'Appx' -and $PSVersionTable.PSEdition -eq 'Core') {
        $result.Status = 'NonApplicable'
        $result.Reason = 'la gestion des applications demande Windows PowerShell 5.1 (powershell.exe)'
        return $result
    }
    if ($Tweak.Precondition) {
        try { $reason = & $script:OWPreconditions[[string]$Tweak.Precondition] $Tweak | Select-Object -Last 1 }
        catch { $reason = "vérification impossible : $($_.Exception.Message)" }
        if ($reason) {
            $result.Status = 'NonApplicable'
            $result.Reason = [string]$reason
            return $result
        }
    }
    if ($SkipSlow -and ($Tweak.Kind -eq 'Winget' -or $Tweak.Kind -eq 'Appx')) {
        $result.Status = 'Verification'
        return $result
    }

    try {
        $applied = Test-OWTweak $Tweak
        if (-not $applied -and $Tweak.Satisfied) {
            $applied = [bool](& $script:OWSatisfied[[string]$Tweak.Satisfied] $Tweak | Select-Object -Last 1)
        }
    }
    catch {
        $result.Status = 'Erreur'
        $result.Reason = $_.Exception.Message
        return $result
    }

    if ($applied) { $result.Status = 'Applique' }
    elseif ($Tweak.Recommended) { $result.Status = 'AFaire' }
    else { $result.Status = 'Optionnel' }
    return $result
}

# ---------------------------------------------------------------------------
# État d'origine (permet de tout annuler, même après plusieurs passages)
# ---------------------------------------------------------------------------

function Read-OWState {
    $state = @{}
    if (Test-Path -LiteralPath $script:OWStateFile) {
        $raw = [IO.File]::ReadAllText($script:OWStateFile)
        if ($raw.Trim()) {
            $obj = $raw | ConvertFrom-Json
            foreach ($p in $obj.PSObject.Properties) { $state[$p.Name] = $p.Value }
        }
    }
    return $state
}

function Save-OWState {
    param([hashtable]$State)
    if (-not (Test-Path -LiteralPath $script:OWStateDir)) {
        New-Item -ItemType Directory -Path $script:OWStateDir -Force | Out-Null
    }
    $json = ConvertTo-Json -InputObject $State -Depth 10
    [IO.File]::WriteAllText($script:OWStateFile, $json, (New-Object System.Text.UTF8Encoding $false))
}

function Invoke-OWApply {
    # Applique des réglages. L'état d'origine de chacun est enregistré avant sa première modification
    # et n'est jamais écrasé ensuite. Renvoie un objet { Id, Ok, Error } par réglage.
    param([object[]]$Tweaks)

    $state = Read-OWState
    $order = 0
    foreach ($v in $state.Values) { if ([int]$v.Order -gt $order) { $order = [int]$v.Order } }

    $results = foreach ($t in $Tweaks) {
        $created = $false
        try {
            if (-not $state.ContainsKey($t.Id)) {
                $order++
                $state[$t.Id] = @{
                    AppliedAt = (Get-Date).ToString('s')
                    Order     = $order
                    Backup    = (Get-OWTweakBackup $t)
                }
                Save-OWState $state
                $created = $true
            }
            Invoke-OWTweakApply $t
            [pscustomobject]@{ Id = $t.Id; Ok = $true; Error = $null }
        }
        catch {
            $message = $_.Exception.Message
            if ($created) {
                # Rien ne doit rester à moitié fait : on revient en arrière et on oublie la sauvegarde.
                if ($t.Kind -eq 'Registry') { try { Invoke-OWTweakUndo $t $state[$t.Id].Backup } catch { } }
                $state.Remove($t.Id)
                try { Save-OWState $state } catch { }
            }
            [pscustomobject]@{ Id = $t.Id; Ok = $false; Error = $message }
        }
    }
    return @($results)
}

function Invoke-OWUndo {
    # Annule des réglages appliqués par OptiWin, du plus récent au plus ancien.
    param([string[]]$Ids, [hashtable]$TweakById)

    $state = Read-OWState
    $known = @($Ids | Where-Object { $state.ContainsKey($_) -and $TweakById.ContainsKey($_) })
    $ordered = @($known | Sort-Object -Property { [int]$state[$_].Order } -Descending)

    $results = foreach ($id in $ordered) {
        try {
            Invoke-OWTweakUndo $TweakById[$id] $state[$id].Backup
            $state.Remove($id)
            Save-OWState $state
            [pscustomobject]@{ Id = $id; Ok = $true; Error = $null }
        }
        catch {
            [pscustomobject]@{ Id = $id; Ok = $false; Error = $_.Exception.Message }
        }
    }
    return @($results)
}

# ---------------------------------------------------------------------------
# Affichage en ligne de commande
# ---------------------------------------------------------------------------

function Write-OWReport {
    param($Results, $Modules, [switch]$Detail, [switch]$CountOptIn)

    $labels = @{
        Applique      = @('[OK]     ', 'Green')
        AFaire        = @('[A FAIRE]', 'Yellow')
        Optionnel     = @('[option] ', 'Gray')
        NonApplicable = @('[N/A]    ', 'DarkGray')
        Erreur        = @('[ERREUR] ', 'Red')
    }

    foreach ($module in $Modules) {
        $items = @($Results | Where-Object { $_.Module -eq $module.Key })
        if ($items.Count -eq 0) { continue }
        Write-Host ''
        $note = if ($module.OptIn) { '  (au choix)' } else { '' }
        Write-Host "== $($module.Label)$note ==" -ForegroundColor Cyan
        foreach ($r in $items) {
            $label = $labels[$r.Status]
            Write-Host "  $($label[0]) " -ForegroundColor $label[1] -NoNewline
            Write-Host $r.Title -NoNewline
            $suffix = "  [$($r.Id)]"
            if ($r.Admin -and ($r.Status -eq 'AFaire' -or $r.Status -eq 'Optionnel')) { $suffix += ' (admin)' }
            if ($r.Reason) { $suffix += " - $($r.Reason)" }
            Write-Host $suffix -ForegroundColor DarkGray
            if ($Detail -and $r.Tweak.Why) {
                Write-Host "              $($r.Tweak.Why)" -ForegroundColor DarkGray
            }
        }
    }

    $optIn = @{}
    foreach ($module in $Modules) { $optIn[$module.Key] = $module.OptIn }
    $counted = @($Results | Where-Object { $_.Recommended -and $_.Status -ne 'NonApplicable' -and ($CountOptIn -or -not $optIn[$_.Module]) })
    $done = @($counted | Where-Object { $_.Status -eq 'Applique' })
    Write-Host ''
    Write-Host "Score : $($done.Count) / $($counted.Count) réglages recommandés actifs." -ForegroundColor Cyan
}

function Write-OWRestartNotes {
    param([string[]]$Restarts, [switch]$NoRestart)
    if ($Restarts -contains 'Explorer') {
        if ($NoRestart) { Write-Host "Redémarrez l'Explorateur (ou fermez la session) pour voir certains changements." -ForegroundColor Yellow }
        else {
            Write-Host "Redémarrage de l'Explorateur Windows..." -ForegroundColor Cyan
            Restart-OWExplorer
        }
    }
    if ($Restarts -contains 'Session') {
        Write-Host 'Certains changements prendront effet à la prochaine ouverture de session.' -ForegroundColor Yellow
    }
    if ($Restarts -contains 'Redemarrage') {
        Write-Host "Certains changements nécessitent un redémarrage de l'ordinateur." -ForegroundColor Yellow
    }
}
