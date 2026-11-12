@echo off
rem Ouvre l'interface d'OptiWin. Double-cliquez sur ce fichier.
start "" /min powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0OptiWin.Gui.ps1"
