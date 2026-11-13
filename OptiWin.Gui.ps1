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

# Première trace, écrite avant tout le reste : si ce fichier n'existe pas après un double-clic,
# PowerShell n'a même pas pu lancer ce script (antivirus ou stratégie de sécurité).
try {
    $__logDir = Join-Path $env:LOCALAPPDATA 'OptiWin'
    if (-not (Test-Path -LiteralPath $__logDir)) { New-Item -ItemType Directory -Path $__logDir -Force | Out-Null }
    $__line = '{0}  Lancement (PowerShell {1}, dossier {2})' -f (Get-Date).ToString('s'), $PSVersionTable.PSVersion, $PSScriptRoot
    [IO.File]::AppendAllText((Join-Path $__logDir 'optiwin.log'), $__line + "`r`n")
}
catch { }

Write-Host 'OptiWin : démarrage...' -ForegroundColor Cyan

try {
    if ($env:OS -ne 'Windows_NT') { throw 'OptiWin fonctionne uniquement sous Windows.' }
    . (Join-Path (Join-Path $PSScriptRoot 'src') 'OptiWin.Core.ps1')
    . (Join-Path (Join-Path $PSScriptRoot 'src') 'OptiWin.Server.ps1')
    Start-OWServer -PreferredPort $Port -NoWindow:$NoWindow
}
catch {
    $message = $_.Exception.Message
    $trace = $_.ScriptStackTrace
    $detail = ($_ | Out-String).Trim()
    try { Write-OWLog "Arrêt sur erreur : $message`r`n$detail" } catch { }
    Write-Host ''
    Write-Host "OptiWin n'a pas pu démarrer : $message" -ForegroundColor Red
    Write-Host $detail -ForegroundColor DarkGray
    try {
        Add-Type -AssemblyName PresentationFramework
        [void][System.Windows.MessageBox]::Show("OptiWin n'a pas pu démarrer.`n`n$message", 'OptiWin')
    }
    catch { }
    exit 1
}
