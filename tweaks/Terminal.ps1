# Module Terminal : les pièges classiques de la ligne de commande sous Windows.

@(
    @{
        Id           = 'terminal.windows-terminal-par-defaut'
        Title        = 'Windows Terminal comme terminal par défaut'
        Why          = "Onglets, copier-coller normal, Unicode complet, et plus de pause surprise quand on clique dans la fenêtre (QuickEdit de l'ancienne console)."
        Recommended  = $true
        MinBuild     = 22000
        Registry     = @(
            New-OWReg 'HKCU\Console\%%Startup' 'DelegationConsole' String '{2EACA947-7F5F-4CFA-BA87-8F7FBEEFBE69}'
            New-OWReg 'HKCU\Console\%%Startup' 'DelegationTerminal' String '{E12CFF52-A866-4C77-9A90-F570A7AA2C6B}'
        )
        Precondition = {
            param($Tweak)
            if (-not (Get-Command wt.exe -ErrorAction SilentlyContinue)) {
                'Windows Terminal non installé (voir terminal.installer-windows-terminal)'
            }
        }
    }
    @{
        Id          = 'terminal.profil-powershell'
        Title       = 'Profil PowerShell : UTF-8, complétion par menu, historique intelligent'
        Why         = "Accents corrects, fichiers écrits en UTF-8 (et plus en UTF-16), vrai curl, Tab qui propose un menu, flèches qui cherchent dans l'historique, commande Update-SessionPath."
        Recommended = $true
        Kind        = 'Custom'
        Test        = { param($Tweak) Test-OWProfileBlock }
        Backup      = { param($Tweak) Get-OWProfileBackup }
        Apply       = { param($Tweak) Set-OWProfileBlock }
        Undo        = { param($Tweak, $State) Remove-OWProfileBlock -State $State }
    }
    @{
        Id          = 'terminal.execution-scripts'
        Title       = 'Autoriser les scripts PowerShell locaux (RemoteSigned)'
        Why         = "Par défaut, Windows bloque tout script .ps1 (même votre profil). RemoteSigned autorise vos scripts et exige une signature pour ceux téléchargés."
        Recommended = $true
        Registry    = @(New-OWReg 'HKCU\Software\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell' 'ExecutionPolicy' String 'RemoteSigned')
    }
    @{
        Id           = 'terminal.alias-python-store'
        Title        = "Empêcher « python » d'ouvrir le Microsoft Store"
        Why          = "Sans Python, taper python ouvre le Store au lieu d'une erreur claire. Avec Python installé depuis python.org, l'alias peut même passer devant le vrai Python dans le PATH."
        Recommended  = $true
        Kind         = 'Custom'
        Reversible   = $false
        Precondition = {
            param($Tweak)
            if (-not $env:LOCALAPPDATA) { return 'dossier LOCALAPPDATA introuvable' }
            $dir = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps'
            if (Get-ChildItem -LiteralPath $dir -Directory -Filter 'PythonSoftwareFoundation.Python*' -ErrorAction SilentlyContinue) {
                'Python du Microsoft Store installé : ces alias sont légitimes'
            }
        }
        Test         = { param($Tweak) @(Get-OWPythonStoreStubs).Count -eq 0 }
        Backup       = { param($Tweak) @{ Removed = @(Get-OWPythonStoreStubs) } }
        Apply        = { param($Tweak) foreach ($p in @(Get-OWPythonStoreStubs)) { [IO.File]::Delete($p) } }
        Undo         = {
            param($Tweak, $State)
            Write-Warning "Pour rétablir les alias python : Paramètres > Applications > Paramètres avancés > Alias d'exécution d'application."
        }
    }
    @{
        Id          = 'terminal.chemins-longs'
        Title       = 'Autoriser les chemins de plus de 260 caractères'
        Why         = "Évite les erreurs « chemin trop long » avec node_modules, les dépôts Git profonds et les archives."
        Recommended = $true
        Admin       = $true
        MinBuild    = 14393
        Restart     = 'Redemarrage'
        Registry    = @(New-OWReg 'HKLM\SYSTEM\CurrentControlSet\Control\FileSystem' 'LongPathsEnabled' DWord 1)
    }
    @{
        Id           = 'terminal.git-chemins-longs'
        Title        = 'Git : autoriser les chemins longs'
        Why          = "Git pour Windows refuse les chemins de plus de 260 caractères tant que core.longpaths n'est pas activé."
        Recommended  = $true
        Kind         = 'Custom'
        Precondition = {
            param($Tweak)
            if (-not (Get-Command git.exe -ErrorAction SilentlyContinue)) { 'Git non installé' }
        }
        Test         = { param($Tweak) [string](& git.exe config --global --get core.longpaths) -eq 'true' }
        Backup       = { param($Tweak) @{ Previous = [string](& git.exe config --global --get core.longpaths) } }
        Apply        = {
            param($Tweak)
            & git.exe config --global core.longpaths true
            if ($LASTEXITCODE -ne 0) { throw 'git config a échoué.' }
        }
        Undo         = {
            param($Tweak, $State)
            if ($State.Previous) { & git.exe config --global core.longpaths $State.Previous }
            else { & git.exe config --global --unset core.longpaths }
        }
    }
    @{
        Id          = 'terminal.mode-developpeur'
        Title       = 'Mode développeur (liens symboliques sans droits admin)'
        Why         = "Permet mklink / ln -s sans élévation, nécessaire à certains outils (pnpm, Git avec symlinks…)."
        Recommended = $false
        Admin       = $true
        Registry    = @(New-OWReg 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' 'AllowDevelopmentWithoutDevLicense' DWord 1)
    }
    @{
        Id          = 'terminal.quickedit-off'
        Title       = "Ancienne console : un clic ne met plus le script en pause"
        Why         = "Dans conhost, un clic sélectionne du texte et fige le programme jusqu'à Échap. Contrepartie : la sélection à la souris passe par le menu de la fenêtre."
        Recommended = $false
        Registry    = @(New-OWReg 'HKCU\Console' 'QuickEdit' DWord 0)
    }
    @{
        Id          = 'terminal.utf8-systeme'
        Title       = 'UTF-8 pour tout le système (option bêta de Windows)'
        Why         = "Règle les accents dans toutes les consoles et vieux programmes. Peut casser d'anciens logiciels qui supposent Windows-1252 : à tester."
        Recommended = $false
        Admin       = $true
        Restart     = 'Redemarrage'
        Warning     = "Option bêta : certains anciens logiciels peuvent afficher du texte illisible. Restaurable avec -Restore."
        Registry    = @(
            New-OWReg 'HKLM\SYSTEM\CurrentControlSet\Control\Nls\CodePage' 'ACP' String '65001'
            New-OWReg 'HKLM\SYSTEM\CurrentControlSet\Control\Nls\CodePage' 'OEMCP' String '65001'
            New-OWReg 'HKLM\SYSTEM\CurrentControlSet\Control\Nls\CodePage' 'MACCP' String '65001'
        )
    }
    @{
        Id          = 'terminal.installer-powershell7'
        Title       = 'Installer PowerShell 7'
        Why         = "Version moderne : UTF-8 par défaut, opérateurs && / ||, plus rapide. Windows fournit encore la 5.1 de 2016."
        Recommended = $false
        Kind        = 'Winget'
        PackageId   = 'Microsoft.PowerShell'
    }
    @{
        Id          = 'terminal.installer-windows-terminal'
        Title       = 'Installer Windows Terminal'
        Why         = "Déjà présent sur Windows 11 ; à installer sur Windows 10."
        Recommended = $false
        Kind        = 'Winget'
        PackageId   = 'Microsoft.WindowsTerminal'
    }
)
