# Module Interruptions : publicités, relances et suggestions intégrées à Windows.

$cdm = 'HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'

@(
    @{
        Id          = 'interruptions.terminer-configuration'
        Title       = "Plus d'écran « Terminons la configuration de votre appareil »"
        Why         = "Cet écran plein écran revient après les mises à jour pour pousser OneDrive, Microsoft 365 et le compte Microsoft."
        Recommended = $true
        Registry    = @(New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement' 'ScoobeSystemSettingEnabled' DWord 0)
    }
    @{
        Id          = 'interruptions.bienvenue-apres-maj'
        Title       = 'Pas de page « Bienvenue » après les mises à jour'
        Why         = "Évite la présentation des nouveautés qui s'ouvre toute seule."
        Recommended = $true
        Registry    = @(New-OWReg $cdm 'SubscribedContent-310093Enabled' DWord 0)
    }
    @{
        Id          = 'interruptions.astuces'
        Title       = 'Pas de notifications « astuces et suggestions »'
        Why         = "Supprime les notifications de conseils pendant l'utilisation de Windows."
        Recommended = $true
        Registry    = @(
            New-OWReg $cdm 'SubscribedContent-338389Enabled' DWord 0
            New-OWReg $cdm 'SoftLandingEnabled' DWord 0
        )
    }
    @{
        Id          = 'interruptions.suggestions-parametres'
        Title       = "Pas de contenu suggéré dans l'appli Paramètres"
        Why         = "Retire les encarts promotionnels des pages de Paramètres."
        Recommended = $true
        Registry    = @(
            New-OWReg $cdm 'SubscribedContent-338393Enabled' DWord 0
            New-OWReg $cdm 'SubscribedContent-353694Enabled' DWord 0
            New-OWReg $cdm 'SubscribedContent-353696Enabled' DWord 0
        )
    }
    @{
        Id          = 'interruptions.applis-auto-installees'
        Title       = "Pas d'installation automatique d'applis « suggérées »"
        Why         = "Empêche Windows de réinstaller des jeux et applis promotionnels (y compris après leur suppression)."
        Recommended = $true
        Registry    = @(
            New-OWReg $cdm 'SilentInstalledAppsEnabled' DWord 0
            New-OWReg $cdm 'PreInstalledAppsEnabled' DWord 0
            New-OWReg $cdm 'OemPreInstalledAppsEnabled' DWord 0
            New-OWReg $cdm 'SystemPaneSuggestionsEnabled' DWord 0
            New-OWReg $cdm 'SubscribedContent-338388Enabled' DWord 0
        )
    }
    @{
        Id          = 'interruptions.ecran-verrouillage'
        Title       = "Écran de verrouillage sans « le saviez-vous » ni pub"
        Why         = "Garde l'image de fond mais retire le texte promotionnel par-dessus."
        Recommended = $true
        Registry    = @(
            New-OWReg $cdm 'RotatingLockScreenOverlayEnabled' DWord 0
            New-OWReg $cdm 'SubscribedContent-338387Enabled' DWord 0
        )
    }
    @{
        Id          = 'interruptions.pub-onedrive-explorateur'
        Title       = "Pas de bandeaux OneDrive / Microsoft 365 dans l'Explorateur"
        Why         = "Retire les notifications du fournisseur de synchronisation affichées en haut de l'Explorateur."
        Recommended = $true
        Restart     = 'Explorer'
        Registry    = @(New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowSyncProviderNotifications' DWord 0)
    }
    @{
        Id          = 'interruptions.id-publicitaire'
        Title       = "Désactiver l'identifiant publicitaire"
        Why         = "Les applis ne peuvent plus vous profiler pour la publicité ciblée."
        Recommended = $true
        Registry    = @(New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo' 'Enabled' DWord 0)
    }
    @{
        Id          = 'interruptions.experiences-personnalisees'
        Title       = "Pas d'« expériences personnalisées » basées sur les diagnostics"
        Why         = "Microsoft n'utilise plus vos données de diagnostic pour des conseils et offres ciblés."
        Recommended = $true
        Registry    = @(New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy' 'TailoredExperiencesWithDiagnosticDataEnabled' DWord 0)
    }
    @{
        Id          = 'interruptions.acces-rapide-recents'
        Title       = "Accès rapide sans fichiers récents ni dossiers fréquents"
        Why         = "Confidentialité (partage d'écran, PC partagé). Vos dossiers épinglés restent."
        Recommended = $false
        Restart     = 'Explorer'
        Registry    = @(
            New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowRecent' DWord 0
            New-OWReg 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowFrequent' DWord 0
        )
    }
)
