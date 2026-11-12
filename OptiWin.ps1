#requires -Version 5.1
<#
.SYNOPSIS
    OptiWin en ligne de commande : audite et améliore l'ergonomie de Windows.
    Pour l'interface graphique, lancez OptiWin.cmd.

.DESCRIPTION
    Sans paramètre, OptiWin ne modifie rien : il affiche l'état de chaque réglage.
    Avant toute modification, l'état d'origine est sauvegardé dans
    %LOCALAPPDATA%\OptiWin\etat-origine.json, ce qui permet de tout annuler avec -Restore.

.EXAMPLE
    .\OptiWin.ps1
    Audit complet, sans rien modifier.

.EXAMPLE
    .\OptiWin.ps1 -Apply
    Active les réglages recommandés qui ne le sont pas encore (après confirmation).

.EXAMPLE
    .\OptiWin.ps1 -Apply -Module Developpeur
    Active les réglages recommandés d'une rubrique « au choix ».

.EXAMPLE
    .\OptiWin.ps1 -Apply -Id explorateur.fichiers-caches, recherche.installer-everything
    Active des réglages précis, y compris optionnels.

.EXAMPLE
    .\OptiWin.ps1 -Restore
    Remet Windows dans l'état où il était avant OptiWin.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    # Active les réglages (recommandés par défaut).
    [switch]$Apply,
    # Annule les réglages activés par OptiWin et rétablit l'état d'origine.
    [switch]$Restore,
    # Liste tous les réglages disponibles.
    [switch]$List,
    # Limite l'action à une ou plusieurs rubriques.
    [ValidateSet('Explorateur', 'Bureau', 'Recherche', 'Tranquillite', 'Developpeur', 'Applications')]
    [string[]]$Module,
    # Limite l'action à des réglages précis (jokers acceptés : 'developpeur.*').
    [string[]]$Id,
    # Avec -Apply : inclut aussi les réglages « au choix » (jamais les installations, désinstallations ni réglages avancés).
    [switch]$All,
    # Affiche l'explication de chaque réglage.
    [switch]$Detail,
    # Ne demande pas de confirmation.
    [switch]$Force,
    # Ne redémarre pas l'Explorateur automatiquement.
    [switch]$NoRestart,
    # Usage interne (interface relancée en administrateur) : utilisateur dont « HKCU » doit être modifié.
    [Parameter(DontShow = $true)][string]$TargetSid,
    # Usage interne : dossier de la sauvegarde de l'état d'origine.
    [Parameter(DontShow = $true)][string]$StateDir
)

$ErrorActionPreference = 'Stop'

if ($env:OS -ne 'Windows_NT') { throw 'OptiWin fonctionne uniquement sous Windows.' }
if (@(@($Apply.IsPresent, $Restore.IsPresent, $List.IsPresent) | Where-Object { $_ }).Count -gt 1) {
    throw 'Choisissez une seule action parmi -Apply, -Restore et -List.'
}

. (Join-Path (Join-Path $PSScriptRoot 'src') 'OptiWin.Core.ps1')

if ($TargetSid) {
    if ($TargetSid -notmatch '^S-1-[0-9-]+$') { throw 'TargetSid invalide.' }
    $script:OWTargetSid = $TargetSid
}
if ($StateDir) { Set-OWStateDir $StateDir }

# Avec « powershell -File », une liste « a,b » arrive en une seule chaîne.
if ($Id) { $Id = @($Id | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }

$data = Get-OWData
$tweaks = @($data.Tweaks)
$tweakById = @{}
foreach ($t in $tweaks) { $tweakById[[string]$t.Id] = $t }
$optIn = @{}
foreach ($m in $data.Modules) { $optIn[$m.Key] = [bool]$m.OptIn }

function Test-Named {
    param($Tweak)
    foreach ($pattern in $Id) { if ($Tweak.Id -like $pattern) { return $true } }
    return $false
}

function Test-Selected {
    param($Tweak)
    if ($Module -and ($Module -notcontains $Tweak.Module)) { return $false }
    if ($Id) { return (Test-Named $Tweak) }
    return $true
}

function Confirm-OW {
    param([string]$Question)
    if ($Force) { return $true }
    $answer = Read-Host "$Question (o/N)"
    return ($answer -match '^(o|oui|y|yes)$')
}

$selected = @($tweaks | Where-Object { Test-Selected $_ })
if ($Id -and $selected.Count -eq 0) { throw "Aucun réglage ne correspond à : $($Id -join ', '). Utilisez -List." }

$isAdmin = Test-OWAdmin
$build = Get-OWBuild

# ---------------------------------------------------------------------------
# -List
# ---------------------------------------------------------------------------
if ($List) {
    $selected | ForEach-Object {
        [pscustomobject]@{
            Id         = $_.Id
            Recommande = if ($_.Recommended) { 'oui' } else { '' }
            Admin      = if ($_.Admin) { 'oui' } else { '' }
            Annulable  = if ($_.Reversible) { 'oui' } else { 'non' }
            Titre      = (Get-OWTitle $_)
        }
    } | Format-Table -AutoSize | Out-Host
    return
}

# ---------------------------------------------------------------------------
# -Restore
# ---------------------------------------------------------------------------
if ($Restore) {
    $state = Read-OWState
    foreach ($unknown in @($state.Keys | Where-Object { -not $tweakById.ContainsKey($_) })) {
        Write-Warning "Réglage inconnu dans la sauvegarde (ignoré) : $unknown"
    }
    $ids = @($state.Keys | Where-Object { $tweakById.ContainsKey($_) -and (Test-Selected $tweakById[$_]) })
    if ($ids.Count -eq 0) {
        Write-Host "Rien à annuler : OptiWin n'a rien modifié (ou tout a déjà été annulé)." -ForegroundColor Green
        return
    }
    $ids = @($ids | Sort-Object -Property { [int]$state[$_].Order } -Descending)
    $blocked = @($ids | Where-Object { $tweakById[$_].Admin -and -not $isAdmin })
    $doable = @($ids | Where-Object { -not ($tweakById[$_].Admin -and -not $isAdmin) })

    Write-Host 'Réglages à annuler :' -ForegroundColor Cyan
    foreach ($i in $doable) { Write-Host "  - $(Get-OWTitle $tweakById[$i])  [$i]" }
    foreach ($i in $blocked) { Write-Host "  - $(Get-OWTitle $tweakById[$i])  [$i]  (ignoré : relancez en administrateur)" -ForegroundColor Yellow }
    if ($WhatIfPreference -or $doable.Count -eq 0) { return }
    if (-not (Confirm-OW 'Annuler ces réglages ?')) { Write-Host 'Abandonné.'; return }

    $restarts = @()
    foreach ($r in (Invoke-OWUndo -Ids $doable -TweakById $tweakById)) {
        $t = $tweakById[$r.Id]
        if ($r.Ok) {
            if ($t.Restart) { $restarts += [string]$t.Restart }
            Write-Host "  [annulé]  $(Get-OWTitle $t)" -ForegroundColor Green
            if (-not $t.Reversible) { Write-Host '            Ce réglage ne se rétablit pas automatiquement (voir le README).' -ForegroundColor Yellow }
        }
        else { Write-Host "  [ERREUR]  $(Get-OWTitle $t) : $($r.Error)" -ForegroundColor Red }
    }
    Write-OWRestartNotes -Restarts $restarts -NoRestart:$NoRestart
    return
}

# ---------------------------------------------------------------------------
# Audit (toujours effectué, y compris avant -Apply)
# ---------------------------------------------------------------------------
Write-Host "Analyse de $($selected.Count) réglages (Windows build $build$(if ($isAdmin) { ', administrateur' }))..." -ForegroundColor Cyan
$results = @(foreach ($t in $selected) { Get-OWTweakStatus -Tweak $t -Build $build })

if (-not $Apply) {
    Write-OWReport -Results $results -Modules $data.Modules -Detail:$Detail -CountOptIn:([bool]($Module -or $Id))
    Write-Host ''
    Write-Host 'Pour activer les réglages recommandés :  .\OptiWin.ps1 -Apply' -ForegroundColor Cyan
    Write-Host 'Pour voir les explications :             .\OptiWin.ps1 -Detail'
    Write-Host 'Pour tout annuler ensuite :              .\OptiWin.ps1 -Restore'
    Write-Host "Pour l'interface graphique :             OptiWin.cmd"
    return
}

# ---------------------------------------------------------------------------
# -Apply
# ---------------------------------------------------------------------------
function Test-Wanted {
    param($Result)
    $t = $Result.Tweak
    if ($Result.Status -ne 'AFaire' -and $Result.Status -ne 'Optionnel') { return $false }
    # Un réglage nommé avec -Id est toujours pris, quel que soit son type.
    if ($Id) { return $true }
    if ($Result.Status -eq 'AFaire') { return [bool]($All -or $Module -or -not $optIn[$t.Module]) }
    # -All ajoute les réglages « au choix », jamais les installations, désinstallations ni réglages avancés.
    return [bool]($All -and -not $t.Advanced -and $t.Kind -ne 'Winget' -and $t.Kind -ne 'Appx')
}

$candidates = @($results | Where-Object { Test-Wanted $_ })
$blocked = @($candidates | Where-Object { $_.Admin -and -not $isAdmin })
$targets = @($candidates | Where-Object { -not ($_.Admin -and -not $isAdmin) })

foreach ($e in @($results | Where-Object { $_.Status -eq 'Erreur' })) {
    Write-Host "  [ERREUR] $($e.Title) : $($e.Reason)" -ForegroundColor Red
}
if ($blocked.Count -gt 0) {
    Write-Host ''
    Write-Host 'Ces réglages demandent une console administrateur et sont ignorés :' -ForegroundColor Yellow
    foreach ($b in $blocked) { Write-Host "  - $($b.Title)  [$($b.Id)]" }
}
if ($targets.Count -eq 0) {
    Write-Host ''
    Write-Host 'Rien à activer : tout est déjà en ordre pour cette sélection.' -ForegroundColor Green
    if (-not $All -and -not $Id) { Write-Host 'Pour les réglages au choix : .\OptiWin.ps1 -Apply -All, ou -Id <identifiant>.' }
    return
}

Write-Host ''
Write-Host "Modifications prévues ($($targets.Count)) :" -ForegroundColor Cyan
foreach ($r in $targets) {
    Write-Host "  - $($r.Title)  [$($r.Id)]"
    if ($Detail -and $r.Tweak.Why) { Write-Host "      $($r.Tweak.Why)" -ForegroundColor DarkGray }
    if (-not $r.Tweak.Reversible) { Write-Host "      Ne s'annule pas automatiquement." -ForegroundColor Yellow }
    if ($r.Tweak.Warning) { Write-Host "      Attention : $($r.Tweak.Warning)" -ForegroundColor Yellow }
}
if ($WhatIfPreference) { return }
if (-not (Confirm-OW 'Activer ces réglages ?')) { Write-Host 'Abandonné.'; return }

$restarts = @()
$okCount = 0
foreach ($r in (Invoke-OWApply -Tweaks @($targets | ForEach-Object { $_.Tweak }))) {
    $t = $tweakById[$r.Id]
    if ($r.Ok) {
        $okCount++
        if ($t.Restart) { $restarts += [string]$t.Restart }
        Write-Host "  [activé]  $(Get-OWTitle $t)" -ForegroundColor Green
    }
    else { Write-Host "  [ERREUR]  $(Get-OWTitle $t) : $($r.Error)" -ForegroundColor Red }
}

Write-Host ''
Write-Host "$okCount / $($targets.Count) réglages activés. Sauvegarde : $script:OWStateFile" -ForegroundColor Cyan
Write-OWRestartNotes -Restarts $restarts -NoRestart:$NoRestart
