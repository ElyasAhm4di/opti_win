#requires -Version 5.1
<#
.SYNOPSIS
    Ouvre l'interface d'OptiWin. Lancez plutôt OptiWin.cmd (double-clic).

.DESCRIPTION
    Démarre un petit serveur accessible uniquement depuis ce PC, puis ouvre l'interface dans une
    fenêtre. Le serveur s'arrête tout seul quand la fenêtre est fermée.
#>
param(
    # Port local préféré ; un autre est choisi automatiquement s'il est occupé.
    [int]$Port = 47815,
    # N'ouvre pas de fenêtre : affiche seulement l'adresse (utile pour le dépannage).
    [switch]$NoWindow
)

$ErrorActionPreference = 'Stop'

try {
    if ($env:OS -ne 'Windows_NT') { throw 'OptiWin fonctionne uniquement sous Windows.' }
    . (Join-Path (Join-Path $PSScriptRoot 'src') 'OptiWin.Core.ps1')
    . (Join-Path (Join-Path $PSScriptRoot 'src') 'OptiWin.Server.ps1')
    Start-OWServer -PreferredPort $Port -NoWindow:$NoWindow
}
catch {
    $message = $_.Exception.Message
    $trace = $_.ScriptStackTrace
    try { Write-OWLog "Arrêt sur erreur : $message`r`n$trace" } catch { }
    try {
        Add-Type -AssemblyName PresentationFramework
        [void][System.Windows.MessageBox]::Show("OptiWin n'a pas pu démarrer.`n`n$message", 'OptiWin')
    }
    catch { Write-Host "OptiWin n'a pas pu démarrer : $message" -ForegroundColor Red }
    exit 1
}
