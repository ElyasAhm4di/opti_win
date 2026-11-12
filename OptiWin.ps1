#requires -Version 5.1
<#
.SYNOPSIS
    OptiWin : audite et améliore l'ergonomie de Windows (Explorateur, menu Démarrer, recherche,
    interruptions publicitaires, terminal, applis préinstallées).

.DESCRIPTION
    Sans paramètre, OptiWin ne modifie rien : il affiche l'état de chaque réglage.
    Avant toute modification, l'état d'origine est sauvegardé dans
    %LOCALAPPDATA%\OptiWin\etat-origine.json, ce qui permet de tout restaurer avec -Restore.

.EXAMPLE
    .\OptiWin.ps1
    Audit complet, sans rien modifier.

.EXAMPLE
    .\OptiWin.ps1 -Apply
    Applique les réglages recommandés qui ne le sont pas encore (après confirmation).

.EXAMPLE
    .\OptiWin.ps1 -Apply -Id explorateur.fichiers-caches, recherche.installer-everything
    Applique des réglages précis, y compris optionnels.

.EXAMPLE
    .\OptiWin.ps1 -Restore
    Remet Windows dans l'état où il était avant OptiWin.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    # Applique les réglages (recommandés par défaut).
    [switch]$Apply,
    # Annule les réglages appliqués par OptiWin et restaure l'état d'origine.
    [switch]$Restore,
    # Liste tous les réglages disponibles.
    [switch]$List,
    # Limite l'action à un ou plusieurs modules.
    [ValidateSet('Explorateur', 'Interface', 'Recherche', 'Interruptions', 'Terminal', 'Applications')]
    [string[]]$Module,
    # Limite l'action à des réglages précis (jokers acceptés : 'terminal.*').
    [string[]]$Id,
    # Avec -Apply : inclut aussi les réglages optionnels.
    [switch]$All,
    # Affiche l'explication de chaque réglage.
    [switch]$Detail,
    # Ne demande pas de confirmation.
    [switch]$Force,
    # Ne redémarre pas l'Explorateur automatiquement.
    [switch]$NoRestart
)

$ErrorActionPreference = 'Stop'

if ($env:OS -ne 'Windows_NT') { throw 'OptiWin fonctionne uniquement sous Windows.' }
if (@(@($Apply.IsPresent, $Restore.IsPresent, $List.IsPresent) | Where-Object { $_ }).Count -gt 1) {
    throw 'Choisissez une seule action parmi -Apply, -Restore et -List.'
}

. (Join-Path $PSScriptRoot 'src\OptiWin.Core.ps1')

$tweaks = @(Get-OWTweakDefinitions -Root $PSScriptRoot)
$tweakById = @{}
foreach ($t in $tweaks) { $tweakById[$t.Id] = $t }

function Test-Selected {
    param($Tweak)
    if ($Module -and ($Module -notcontains $Tweak.Module)) { return $false }
    if ($Id) {
        foreach ($pattern in $Id) { if ($Tweak.Id -like $pattern) { return $true } }
        return $false
    }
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
            Reversible = if ($_.Reversible) { 'oui' } else { 'non' }
            Titre      = $_.Title
        }
    } | Format-Table -AutoSize | Out-Host
    return
}

# ---------------------------------------------------------------------------
# -Restore
# ---------------------------------------------------------------------------
if ($Restore) {
    $state = Read-OWState
    $ids = @($state.Keys | Where-Object { $tweakById.ContainsKey($_) -and (Test-Selected $tweakById[$_]) })
    $unknown = @($state.Keys | Where-Object { -not $tweakById.ContainsKey($_) })
    foreach ($u in $unknown) { Write-Warning "Réglage inconnu dans la sauvegarde (ignoré) : $u" }

    if ($ids.Count -eq 0) {
        Write-Host "Rien à restaurer : OptiWin n'a rien modifié (ou tout a déjà été restauré)." -ForegroundColor Green
        return
    }

    # Ordre inverse de l'application.
    $ids = @($ids | Sort-Object -Property { [int]$state[$_].Order } -Descending)

    Write-Host 'Réglages à restaurer :' -ForegroundColor Cyan
    foreach ($i in $ids) {
        $note = ''
        if ($tweakById[$i].Admin -and -not $isAdmin) { $note = '  (ignoré : relancez en administrateur)' }
        Write-Host "  - $($tweakById[$i].Title)  [$i]$note"
    }
    if ($WhatIfPreference) { return }
    if (-not (Confirm-OW 'Restaurer ces réglages ?')) { Write-Host 'Annulé.'; return }

    $restarts = @()
    foreach ($i in $ids) {
        $t = $tweakById[$i]
        if ($t.Admin -and -not $isAdmin) { continue }
        try {
            Invoke-OWTweakUndo $t $state[$i].Backup
            $state.Remove($i)
            Save-OWState $state
            if ($t.Restart) { $restarts += $t.Restart }
            Write-Host "  [restauré] $($t.Title)" -ForegroundColor Green
        }
        catch {
            Write-Host "  [ERREUR]   $($t.Title) : $($_.Exception.Message)" -ForegroundColor Red
        }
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
    Write-OWReport -Results $results -Detail:$Detail
    Write-Host ''
    Write-Host 'Pour appliquer les recommandations :  .\OptiWin.ps1 -Apply' -ForegroundColor Cyan
    Write-Host 'Pour voir les explications :          .\OptiWin.ps1 -Detail'
    Write-Host 'Pour tout annuler ensuite :           .\OptiWin.ps1 -Restore'
    return
}

# ---------------------------------------------------------------------------
# -Apply
# ---------------------------------------------------------------------------
$candidates = @($results | Where-Object {
        if ($_.Status -eq 'AFaire') { return $true }
        if ($_.Status -eq 'Optionnel') { return [bool]($Id -or $All) }
        return $false
    })
$blocked = @($candidates | Where-Object { $_.Admin -and -not $isAdmin })
$targets = @($candidates | Where-Object { -not ($_.Admin -and -not $isAdmin) })

$errors = @($results | Where-Object { $_.Status -eq 'Erreur' })
foreach ($e in $errors) { Write-Host "  [ERREUR] $($e.Title) : $($e.Reason)" -ForegroundColor Red }

if ($blocked.Count -gt 0) {
    Write-Host ''
    Write-Host 'Ces réglages nécessitent une console administrateur et seront ignorés :' -ForegroundColor Yellow
    foreach ($b in $blocked) { Write-Host "  - $($b.Title)  [$($b.Id)]" }
}

if ($targets.Count -eq 0) {
    Write-Host ''
    Write-Host 'Rien à appliquer : tout est déjà en ordre pour cette sélection.' -ForegroundColor Green
    if (-not $All -and -not $Id) { Write-Host 'Les réglages optionnels : .\OptiWin.ps1 -Apply -All, ou -Id <identifiant>.' }
    return
}

Write-Host ''
Write-Host "Modifications prévues ($($targets.Count)) :" -ForegroundColor Cyan
foreach ($r in $targets) {
    Write-Host "  - $($r.Title)  [$($r.Id)]"
    if ($Detail -and $r.Tweak.Why) { Write-Host "      $($r.Tweak.Why)" -ForegroundColor DarkGray }
    if (-not $r.Tweak.Reversible) { Write-Host '      Non restaurable automatiquement.' -ForegroundColor Yellow }
    if ($r.Tweak.Warning) { Write-Host "      Attention : $($r.Tweak.Warning)" -ForegroundColor Yellow }
}
if ($WhatIfPreference) { return }
if (-not (Confirm-OW 'Appliquer ces modifications ?')) { Write-Host 'Annulé.'; return }

$state = Read-OWState
$order = 0
foreach ($v in $state.Values) { if ([int]$v.Order -gt $order) { $order = [int]$v.Order } }

$restarts = @()
$okCount = 0
foreach ($r in $targets) {
    $t = $r.Tweak
    try {
        # L'état d'origine n'est enregistré qu'une fois : une nouvelle application ne l'écrase pas.
        if (-not $state.ContainsKey($t.Id)) {
            $order++
            $state[$t.Id] = @{
                AppliedAt = (Get-Date).ToString('s')
                Order     = $order
                Backup    = (Get-OWTweakBackup $t)
            }
            Save-OWState $state
        }
        Invoke-OWTweakApply $t
        if ($t.Restart) { $restarts += $t.Restart }
        $okCount++
        Write-Host "  [appliqué] $($t.Title)" -ForegroundColor Green
    }
    catch {
        Write-Host "  [ERREUR]   $($t.Title) : $($_.Exception.Message)" -ForegroundColor Red
    }
}

Write-Host ''
Write-Host "$okCount / $($targets.Count) réglages appliqués. Sauvegarde : $script:OWStateFile" -ForegroundColor Cyan
Write-OWRestartNotes -Restarts $restarts -NoRestart:$NoRestart
