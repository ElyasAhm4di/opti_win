# Module Explorateur : sécurité et rapidité de navigation dans les fichiers.
# Chaque élément décrit un réglage ; le moteur (src/OptiWin.Core.ps1) s'occupe de l'audit,
# de l'application et de la restauration.

$adv = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'

@(
    @{
        Id          = 'explorateur.extensions'
        Title       = 'Afficher les extensions de fichiers'
        Why         = "Sécurité : « facture.pdf.exe » ne peut plus se faire passer pour « facture.pdf »."
        Recommended = $true
        Restart     = 'Explorer'
        Registry    = @(New-OWReg $adv 'HideFileExt' DWord 0)
    }
    @{
        Id          = 'explorateur.ouvrir-ce-pc'
        Title       = "Ouvrir l'Explorateur sur « Ce PC »"
        Why         = "Accès direct aux disques et dossiers au lieu de la page Accueil (fichiers récents, suggestions)."
        Recommended = $true
        Registry    = @(New-OWReg $adv 'LaunchTo' DWord 1)
    }
    @{
        Id          = 'explorateur.menu-contextuel-classique'
        Title       = 'Menu clic droit complet (classique)'
        Why         = "Supprime le détour par « Afficher plus d'options » : toutes les actions (7-Zip, Git, etc.) en un clic."
        Recommended = $true
        Restart     = 'Explorer'
        MinBuild    = 22000
        Registry    = @(New-OWReg 'HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32' '' String '')
    }
    @{
        Id          = 'explorateur.volet-suit-dossier'
        Title       = 'Le volet de navigation suit le dossier ouvert'
        Why         = "Le volet de gauche se déplie jusqu'au dossier courant : on voit toujours où l'on se trouve."
        Recommended = $true
        Restart     = 'Explorer'
        Registry    = @(New-OWReg $adv 'NavPaneExpandToCurrentFolder' DWord 1)
    }
    @{
        Id          = 'explorateur.fichiers-caches'
        Title       = 'Afficher les fichiers cachés'
        Why         = "Utile pour AppData, .git, .env… Les fichiers système protégés restent masqués."
        Recommended = $false
        Registry    = @(New-OWReg $adv 'Hidden' DWord 1)
    }
    @{
        Id          = 'explorateur.mode-compact'
        Title       = 'Mode compact (plus de fichiers visibles)'
        Why         = "Windows 11 espace les lignes pour le tactile ; le mode compact affiche environ 30 % d'éléments en plus."
        Recommended = $false
        MinBuild    = 22000
        Restart     = 'Explorer'
        Registry    = @(New-OWReg $adv 'UseCompactMode' DWord 1)
    }
    @{
        Id          = 'explorateur.masquer-galerie'
        Title       = 'Masquer « Galerie » dans le volet de navigation'
        Why         = "Désencombre le volet de gauche si vous ne l'utilisez pas."
        Recommended = $false
        MinBuild    = 22621
        Restart     = 'Explorer'
        Registry    = @(New-OWReg 'HKCU\Software\Classes\CLSID\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}' 'System.IsPinnedToNameSpaceTree' DWord 0)
    }
    @{
        Id          = 'explorateur.masquer-accueil'
        Title       = 'Masquer « Accueil » dans le volet de navigation'
        Why         = "À combiner avec l'ouverture sur « Ce PC »."
        Recommended = $false
        MinBuild    = 22621
        Restart     = 'Explorer'
        Registry    = @(New-OWReg 'HKCU\Software\Classes\CLSID\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}' 'System.IsPinnedToNameSpaceTree' DWord 0)
    }
)
