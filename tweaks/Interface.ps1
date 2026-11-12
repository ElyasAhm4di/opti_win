# Module Interface : menu Démarrer, barre des tâches, fenêtres, clavier, souris.

$adv = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
$a11y = 'HKCU\Control Panel\Accessibility'

@(
    # --- Barre des tâches ---------------------------------------------------
    @{
        Id          = 'interface.barre-a-gauche'
        Title       = 'Icônes de la barre des tâches alignées à gauche'
        Why         = "Centrées, les icônes changent de position à chaque appli ouverte : la mémoire musculaire ne fonctionne plus."
        Recommended = $true
        MinBuild    = 22000
        Registry    = @(New-OWReg $adv 'TaskbarAl' DWord 0)
    }
    @{
        Id          = 'interface.fin-de-tache'
        Title       = "« Fin de tâche » dans le clic droit de la barre des tâches"
        Why         = "Tuer une appli figée sans ouvrir le Gestionnaire des tâches."
        Recommended = $true
        MinBuild    = 22631
        Registry    = @(New-OWReg "$adv\TaskbarDeveloperSettings" 'TaskbarEndTask' DWord 1)
    }
    @{
        Id          = 'interface.widgets'
        Title       = "Désactiver les Widgets (fil d'actualités MSN)"
        Why         = "Supprime le panneau d'actualités qui s'ouvre au survol, consomme de la mémoire et affiche de la pub."
        Recommended = $true
        Admin       = $true
        MinBuild    = 22000
        Restart     = 'Explorer'
        Registry    = @(New-OWReg 'HKLM\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' DWord 0)
    }
    @{
        Id          = 'interface.bouton-copilot'
        Title       = 'Masquer le bouton Copilot de la barre des tâches'
        Why         = "Libère de la place ; Copilot reste accessible depuis le menu Démarrer."
        Recommended = $true
        MinBuild    = 22621
        Registry    = @(New-OWReg $adv 'ShowCopilotButton' DWord 0)
    }
    @{
        Id          = 'interface.bouton-vue-taches'
        Title       = 'Masquer le bouton Vue des tâches'
        Why         = "Win+Tab fait la même chose."
        Recommended = $false
        Registry    = @(New-OWReg $adv 'ShowTaskViewButton' DWord 0)
    }
    @{
        Id          = 'interface.recherche-icone'
        Title       = 'Barre de recherche réduite à une icône'
        Why         = "Récupère de la place dans la barre des tâches ; il suffit d'appuyer sur Win et de taper."
        Recommended = $false
        Registry    = @(New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode' DWord 1)
    }
    @{
        Id          = 'interface.ne-jamais-combiner'
        Title       = 'Ne jamais regrouper les boutons (avec libellés)'
        Why         = "Chaque fenêtre a son bouton avec son titre : un clic au lieu de deux."
        Recommended = $false
        Registry    = @(New-OWReg $adv 'TaskbarGlomLevel' DWord 2)
    }

    # --- Menu Démarrer --------------------------------------------------------
    @{
        Id          = 'interface.demarrer-sans-promotions'
        Title       = 'Menu Démarrer : pas de conseils ni de promotions'
        Why         = "Retire les « recommandations » d'applis et les astuces publicitaires de la section Recommandé."
        Recommended = $true
        MinBuild    = 22000
        Registry    = @(New-OWReg $adv 'Start_IrisRecommendations' DWord 0)
    }
    @{
        Id          = 'interface.demarrer-sans-notif-compte'
        Title       = 'Menu Démarrer : pas de relances du compte Microsoft'
        Why         = "Supprime les pastilles « Sauvegardez vos fichiers », « Terminez la configuration de votre compte »…"
        Recommended = $true
        MinBuild    = 22621
        Registry    = @(New-OWReg $adv 'Start_AccountNotifications' DWord 0)
    }
    @{
        Id          = 'interface.demarrer-sans-recents'
        Title       = 'Menu Démarrer : ne pas afficher les fichiers récents'
        Why         = "Confidentialité (partage d'écran). Attention : vide aussi les listes de raccourcis des applis."
        Recommended = $false
        Registry    = @(New-OWReg $adv 'Start_TrackDocs' DWord 0)
    }

    # --- Fenêtres ---------------------------------------------------------------
    @{
        Id          = 'interface.alt-tab-fenetres'
        Title       = 'Alt+Tab : uniquement les fenêtres (pas les onglets Edge)'
        Why         = "Par défaut, chaque onglet d'Edge apparaît dans Alt+Tab et noie les vraies fenêtres."
        Recommended = $true
        MinBuild    = 19042
        Registry    = @(New-OWReg $adv 'MultiTaskingAltTabFilter' DWord 3)
    }
    @{
        Id          = 'interface.barres-defilement'
        Title       = 'Barres de défilement toujours visibles'
        Why         = "Les barres fines qui disparaissent sont dures à attraper et cachent la position dans la page."
        Recommended = $true
        Restart     = 'Session'
        Registry    = @(New-OWReg $a11y 'DynamicScrollbars' DWord 0)
    }
    @{
        Id          = 'interface.menus-rapides'
        Title       = "Menus qui s'ouvrent sans délai"
        Why         = "Réduit le délai d'ouverture des sous-menus de 400 ms à 100 ms."
        Recommended = $false
        Restart     = 'Session'
        Registry    = @(New-OWReg 'HKCU\Control Panel\Desktop' 'MenuShowDelay' String '100')
    }

    # --- Clavier ----------------------------------------------------------------
    @{
        Id           = 'interface.raccourcis-accessibilite'
        Title        = 'Pas de touches rémanentes avec 5× Maj (ni filtre avec Maj maintenu)'
        Why          = "Évite la fenêtre surprise en plein jeu ou en pleine saisie. Les fonctions restent activables dans Paramètres."
        Recommended  = $true
        Registry     = @(
            New-OWReg "$a11y\StickyKeys" 'Flags' String '506'
            New-OWReg "$a11y\Keyboard Response" 'Flags' String '122'
            New-OWReg "$a11y\ToggleKeys" 'Flags' String '58'
        )
        Precondition = {
            param($Tweak)
            foreach ($e in $Tweak.Registry) {
                $cur = Get-OWRegEntry $e.Path $e.Name
                if ($cur.ValueExists -and (([int]$cur.Value) -band 1)) {
                    return "une fonction d'accessibilité clavier est activée, on n'y touche pas"
                }
            }
        }
    }
    @{
        Id          = 'interface.alt-maj'
        Title       = 'Désactiver Alt+Maj (changement de clavier par erreur)'
        Why         = "Fini l'AZERTY qui devient QWERTY par accident. Win+Espace permet toujours de changer de clavier."
        Recommended = $true
        Restart     = 'Session'
        Registry    = @(
            New-OWReg 'HKCU\Keyboard Layout\Toggle' 'Hotkey' String '3'
            New-OWReg 'HKCU\Keyboard Layout\Toggle' 'Language Hotkey' String '3'
            New-OWReg 'HKCU\Keyboard Layout\Toggle' 'Layout Hotkey' String '3'
        )
    }
    @{
        Id          = 'interface.historique-presse-papier'
        Title       = 'Historique du presse-papier (Win+V)'
        Why         = "Retrouver les derniers éléments copiés : l'un des meilleurs gains de productivité de Windows, désactivé par défaut."
        Recommended = $true
        MinBuild    = 17763
        Registry    = @(New-OWReg 'HKCU\Software\Microsoft\Clipboard' 'EnableClipboardHistory' DWord 1)
    }

    # --- Souris -----------------------------------------------------------------
    @{
        Id          = 'interface.souris-sans-acceleration'
        Title       = "Souris sans accélération (précision du pointeur désactivée)"
        Why         = "Le même geste déplace toujours le pointeur de la même distance : plus précis, surtout en jeu et en graphisme."
        Recommended = $false
        Restart     = 'Session'
        Registry    = @(
            New-OWReg 'HKCU\Control Panel\Mouse' 'MouseSpeed' String '0'
            New-OWReg 'HKCU\Control Panel\Mouse' 'MouseThreshold1' String '0'
            New-OWReg 'HKCU\Control Panel\Mouse' 'MouseThreshold2' String '0'
        )
    }
)
