# Module Recherche : une recherche locale rapide, sans Bing ni contenu promotionnel.

$search = 'HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings'

@(
    @{
        Id          = 'recherche.sans-web'
        Title       = 'Recherche Windows sans résultats Bing'
        Why         = "Résultats plus rapides et uniquement locaux ; vos frappes ne partent plus vers Bing et les liens ne s'ouvrent plus dans Edge."
        Recommended = $true
        Admin       = $true
        Restart     = 'Explorer'
        Registry    = @(
            New-OWReg 'HKCU\Software\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions' DWord 1
            New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\Search' 'BingSearchEnabled' DWord 0
        )
    }
    @{
        Id          = 'recherche.sans-points-forts'
        Title       = 'Pas de « points forts de la recherche »'
        Why         = "Retire les illustrations et actualités du jour dans la zone de recherche."
        Recommended = $true
        Registry    = @(New-OWReg $search 'IsDynamicSearchBoxEnabled' DWord 0)
    }
    @{
        Id          = 'recherche.sans-cloud'
        Title       = 'Ne pas chercher dans OneDrive / Outlook en ligne'
        Why         = "Recherche limitée au PC : plus rapide, et pas de mélange avec le contenu du compte Microsoft ou professionnel."
        Recommended = $false
        Registry    = @(
            New-OWReg $search 'IsMSACloudSearchEnabled' DWord 0
            New-OWReg $search 'IsAADCloudSearchEnabled' DWord 0
        )
    }
    @{
        Id          = 'recherche.sans-historique'
        Title       = "Ne pas conserver l'historique de recherche sur l'appareil"
        Why         = "Confidentialité."
        Recommended = $false
        Registry    = @(New-OWReg $search 'IsDeviceSearchHistoryEnabled' DWord 0)
    }
    @{
        Id          = 'recherche.installer-everything'
        Title       = 'Installer Everything (recherche de fichiers instantanée)'
        Why         = "Trouve n'importe quel fichier du disque en quelques millisecondes, là où la recherche Windows échoue souvent."
        Recommended = $false
        Kind        = 'Winget'
        PackageId   = 'voidtools.Everything'
    }
    @{
        Id          = 'recherche.installer-powertoys'
        Title       = 'Installer PowerToys (lanceur Alt+Espace, FancyZones…)'
        Why         = "Lanceur clavier rapide qui remplace la recherche du menu Démarrer, plus des dizaines d'outils d'ergonomie."
        Recommended = $false
        Kind        = 'Winget'
        PackageId   = 'Microsoft.PowerToys'
    }
)
