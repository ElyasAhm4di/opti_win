#requires -Version 5.1
# Moteur d'OptiWin : registre, sauvegarde de l'état d'origine, audit, application, restauration.
# Compatible Windows PowerShell 5.1 et PowerShell 7. Ce fichier est chargé par OptiWin.ps1 (dot-source).

$script:OWModules = @('Explorateur', 'Interface', 'Recherche', 'Interruptions', 'Terminal', 'Applications')

$script:OWStateDir = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA 'OptiWin' } else { Join-Path ([IO.Path]::GetTempPath()) 'OptiWin' }
$script:OWStateFile = Join-Path $script:OWStateDir 'etat-origine.json'

# ---------------------------------------------------------------------------
# Définitions
# ---------------------------------------------------------------------------

function New-OWReg {
    # Décrit une valeur de registre à imposer. Path au format 'HKCU\...' ou 'HKLM\...'.
    # Name '' désigne la valeur « (par défaut) » de la clé.
    param(
        [string]$Path,
        [string]$Name,
        [ValidateSet('DWord', 'QWord', 'String', 'ExpandString')][string]$Type,
        $Value
    )
    @{ Path = $Path; Name = $Name; Type = $Type; Value = $Value }
}

function Get-OWTweakDefinitions {
    param([Parameter(Mandatory = $true)][string]$Root)

    $all = New-Object System.Collections.Generic.List[object]
    foreach ($module in $script:OWModules) {
        $file = Join-Path $Root "tweaks\$module.ps1"
        if (-not (Test-Path -LiteralPath $file)) { continue }
        foreach ($t in @(& $file)) {
            if ($null -eq $t) { continue }
            $t.Module = $module
            if (-not $t.ContainsKey('Kind')) {
                $t.Kind = if ($t.ContainsKey('Registry')) { 'Registry' } else { 'Custom' }
            }
            foreach ($flag in 'Recommended', 'Admin') {
                if (-not $t.ContainsKey($flag)) { $t[$flag] = $false }
            }
            if (-not $t.ContainsKey('Reversible')) { $t.Reversible = ($t.Kind -ne 'Appx') }
            if (-not $t.ContainsKey('MinBuild')) { $t.MinBuild = 0 }
            $all.Add($t)
        }
    }

    $dupes = @($all | Group-Object -Property { $_.Id } | Where-Object { $_.Count -gt 1 })
    if ($dupes.Count -gt 0) {
        throw "Identifiants de réglage en double : $(($dupes | ForEach-Object { $_.Name }) -join ', ')"
    }
    return $all.ToArray()
}

# ---------------------------------------------------------------------------
# Registre (accès bas niveau via .NET, vue 64 bits, gère la valeur par défaut)
# ---------------------------------------------------------------------------

function Split-OWRegPath {
    param([string]$Path)
    $parts = $Path -split '\\', 2
    $hive = switch ($parts[0]) {
        'HKCU' { [Microsoft.Win32.RegistryHive]::CurrentUser }
        'HKLM' { [Microsoft.Win32.RegistryHive]::LocalMachine }
        default { throw "Ruche de registre non supportée : $($parts[0])" }
    }
    [pscustomobject]@{ Hive = $hive; SubKey = $parts[1] }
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
    Write-Host "Redémarrage de l'Explorateur Windows..." -ForegroundColor Cyan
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
        & winget.exe install --id $PackageId --exact --silent --accept-package-agreements --accept-source-agreements | Out-Host
    }
    else {
        & winget.exe uninstall --id $PackageId --exact --silent | Out-Host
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
# Bloc gere par OptiWin. Pour le retirer : .\OptiWin.ps1 -Restore -Id terminal.profil-powershell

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
        (Join-Path $docs 'WindowsPowerShell\profile.ps1'),
        (Join-Path $docs 'PowerShell\profile.ps1')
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
    $dir = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps'
    foreach ($name in 'python.exe', 'python3.exe') {
        $p = Join-Path $dir $name
        # File.Exists ne suit pas le point d'analyse (alias d'exécution d'application).
        if ([IO.File]::Exists($p)) { $p }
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
        default { return [bool](& $Tweak.Test $Tweak | Select-Object -Last 1) }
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
            if ($Tweak.Backup) { return (& $Tweak.Backup $Tweak | Select-Object -Last 1) }
            return @{}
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
        default { $null = & $Tweak.Apply $Tweak }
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
        'Appx' {
            if ($State.Installed) {
                Write-Warning "« $($Tweak.Title) » : réinstallez l'application depuis le Microsoft Store si vous en avez besoin."
            }
        }
        default { if ($Tweak.Undo) { $null = & $Tweak.Undo $Tweak $State } }
    }
}

function Get-OWTweakStatus {
    param($Tweak, [int]$Build)

    $result = [pscustomobject]@{
        Id          = $Tweak.Id
        Module      = $Tweak.Module
        Title       = $Tweak.Title
        Status      = $null
        Reason      = $null
        Recommended = [bool]$Tweak.Recommended
        Admin       = [bool]$Tweak.Admin
        Tweak       = $Tweak
    }

    if ($Tweak.MinBuild -and $Build -lt $Tweak.MinBuild) {
        $result.Status = 'NonApplicable'
        $result.Reason = "nécessite Windows build $($Tweak.MinBuild) ou plus récent"
        return $result
    }
    if ($Tweak.Kind -eq 'Winget' -and -not (Test-OWWingetAvailable)) {
        $result.Status = 'NonApplicable'
        $result.Reason = "winget introuvable (installez « Programme d'installation d'application » depuis le Store)"
        return $result
    }
    if ($Tweak.Kind -eq 'Appx' -and $PSVersionTable.PSEdition -eq 'Core') {
        $result.Status = 'NonApplicable'
        $result.Reason = 'lancez OptiWin avec Windows PowerShell 5.1 (powershell.exe) pour gérer les applications'
        return $result
    }
    if ($Tweak.Precondition) {
        try { $reason = & $Tweak.Precondition $Tweak | Select-Object -Last 1 }
        catch { $reason = "vérification impossible : $($_.Exception.Message)" }
        if ($reason) {
            $result.Status = 'NonApplicable'
            $result.Reason = [string]$reason
            return $result
        }
    }

    try { $applied = Test-OWTweak $Tweak }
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
# État d'origine (permet de tout restaurer, même après plusieurs applications)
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

# ---------------------------------------------------------------------------
# Affichage
# ---------------------------------------------------------------------------

function Write-OWReport {
    param($Results, [switch]$Detail)

    $labels = @{
        Applique      = @('[OK]     ', 'Green')
        AFaire        = @('[A FAIRE]', 'Yellow')
        Optionnel     = @('[option] ', 'Gray')
        NonApplicable = @('[N/A]    ', 'DarkGray')
        Erreur        = @('[ERREUR] ', 'Red')
    }

    foreach ($module in $script:OWModules) {
        $items = @($Results | Where-Object { $_.Module -eq $module })
        if ($items.Count -eq 0) { continue }
        Write-Host ''
        Write-Host "== $module ==" -ForegroundColor Cyan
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

    $recommended = @($Results | Where-Object { $_.Recommended -and $_.Status -ne 'NonApplicable' })
    $done = @($recommended | Where-Object { $_.Status -eq 'Applique' })
    Write-Host ''
    Write-Host "Score : $($done.Count) / $($recommended.Count) recommandations appliquées." -ForegroundColor Cyan
}

function Write-OWRestartNotes {
    param([string[]]$Restarts, [switch]$NoRestart)
    if ($Restarts -contains 'Explorer') {
        if ($NoRestart) { Write-Host "Redémarrez l'Explorateur (ou fermez la session) pour voir certains changements." -ForegroundColor Yellow }
        else { Restart-OWExplorer }
    }
    if ($Restarts -contains 'Session') {
        Write-Host 'Certains changements prendront effet à la prochaine ouverture de session.' -ForegroundColor Yellow
    }
    if ($Restarts -contains 'Redemarrage') {
        Write-Host "Certains changements nécessitent un redémarrage de l'ordinateur." -ForegroundColor Yellow
    }
}
