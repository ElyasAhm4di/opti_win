@echo off
chcp 65001 >nul
title OptiWin
echo.
echo  OptiWin demarre... Gardez cette fenetre ouverte tant que vous utilisez OptiWin.
echo  (elle se ferme toute seule quand vous fermez la fenetre OptiWin)
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0OptiWin.Gui.ps1"
if errorlevel 1 goto echec
exit /b 0

:echec
echo.
echo  OptiWin n'a pas pu demarrer. Faites une capture de cette fenetre et envoyez-la.
echo  Dossier : "%~dp0"
pause
exit /b 1
