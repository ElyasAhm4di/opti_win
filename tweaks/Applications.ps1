# Module Applications : applis préinstallées rarement utilisées.
# Toutes optionnelles : seul l'utilisateur sait ce qu'il utilise. Réinstallables depuis le Microsoft Store.

$apps = @(
    ,@('clipchamp', 'Clipchamp.Clipchamp', 'Clipchamp (montage vidéo)')
    ,@('actualites', 'Microsoft.BingNews', 'Actualités (MSN)')
    ,@('meteo', 'Microsoft.BingWeather', 'Météo (MSN)')
    ,@('obtenir-aide', 'Microsoft.GetHelp', "Obtenir de l'aide")
    ,@('astuces', 'Microsoft.Getstarted', 'Astuces')
    ,@('solitaire', 'Microsoft.MicrosoftSolitaireCollection', 'Microsoft Solitaire Collection')
    ,@('hub-commentaires', 'Microsoft.WindowsFeedbackHub', 'Hub de commentaires')
    ,@('office-hub', 'Microsoft.MicrosoftOfficeHub', 'Microsoft 365 (raccourci Office)')
    ,@('cortana', 'Microsoft.549981C3F5F10', 'Cortana')
)

foreach ($a in $apps) {
    @{
        Id          = "applications.$($a[0])"
        Title       = "Désinstaller $($a[2])"
        Why         = 'Appli préinstallée ; réinstallable à tout moment depuis le Microsoft Store.'
        Recommended = $false
        Kind        = 'Appx'
        PackageName = $a[1]
    }
}
