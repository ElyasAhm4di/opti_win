# OptiWin

Corrige les défauts d'ergonomie de Windows 10/11 : Explorateur, menu Démarrer et barre des tâches, recherche, publicités et relances, terminal, applis préinstallées.

Principes :

- **Rien n'est modifié sans votre accord.** Lancé sans option, OptiWin fait seulement un audit.
- **Tout est réversible.** L'état d'origine de chaque réglage est sauvegardé avant la première modification ; `-Restore` remet Windows exactement comme avant, même après plusieurs passages.
- **Uniquement des réglages documentés** (options de Paramètres, stratégies de groupe, clés que Windows lui-même écrit). Pas de « tweaks » de forum sans effet mesurable, pas de désactivation de services ou de sécurité.
- **Rien n'est installé ou désinstallé par défaut** : ces actions sont toutes optionnelles.

## Démarrage rapide

Dans PowerShell, depuis le dossier d'OptiWin :

```powershell
powershell -ExecutionPolicy Bypass -File .\OptiWin.ps1
```

`-ExecutionPolicy Bypass` est nécessaire la première fois, car Windows bloque les scripts par défaut (OptiWin propose justement de corriger ça). Si vous avez téléchargé le ZIP depuis GitHub, débloquez d'abord les fichiers :

```powershell
Get-ChildItem -Recurse | Unblock-File
```

Pour les réglages marqués « admin », ouvrez PowerShell **en tant qu'administrateur**.

## Commandes

| Commande | Effet |
|---|---|
| `.\OptiWin.ps1` | Audit : état de chaque réglage et score |
| `.\OptiWin.ps1 -Detail` | Audit avec l'explication de chaque réglage |
| `.\OptiWin.ps1 -List` | Liste de tous les réglages disponibles |
| `.\OptiWin.ps1 -Apply` | Applique les réglages **recommandés** manquants (après confirmation) |
| `.\OptiWin.ps1 -Apply -All` | Applique aussi les réglages optionnels |
| `.\OptiWin.ps1 -Apply -Id explorateur.fichiers-caches` | Applique un réglage précis (jokers acceptés : `-Id 'terminal.*'`) |
| `.\OptiWin.ps1 -Apply -Module Terminal,Explorateur` | Limite à certains modules |
| `.\OptiWin.ps1 -Apply -WhatIf` | Montre ce qui serait fait, sans rien modifier |
| `.\OptiWin.ps1 -Restore` | Restaure l'état d'origine (accepte aussi `-Id` et `-Module`) |

Options : `-Force` (pas de confirmation), `-NoRestart` (ne redémarre pas l'Explorateur).

La sauvegarde se trouve dans `%LOCALAPPDATA%\OptiWin\etat-origine.json`.

## Réglages

✅ = recommandé (appliqué par `-Apply`). Les autres s'activent avec `-All` ou `-Id`.

### Explorateur

| Identifiant | Réglage | Rec. | Admin |
|---|---|:-:|:-:|
| `explorateur.extensions` | Afficher les extensions de fichiers | ✅ |  |
| `explorateur.ouvrir-ce-pc` | Ouvrir l'Explorateur sur « Ce PC » | ✅ |  |
| `explorateur.menu-contextuel-classique` | Menu clic droit complet (classique) | ✅ |  |
| `explorateur.volet-suit-dossier` | Le volet de navigation suit le dossier ouvert | ✅ |  |
| `explorateur.fichiers-caches` | Afficher les fichiers cachés |  |  |
| `explorateur.mode-compact` | Mode compact (plus de fichiers visibles) |  |  |
| `explorateur.masquer-galerie` | Masquer « Galerie » dans le volet de navigation |  |  |
| `explorateur.masquer-accueil` | Masquer « Accueil » dans le volet de navigation |  |  |

### Interface (Démarrer, barre des tâches, fenêtres, clavier, souris)

| Identifiant | Réglage | Rec. | Admin |
|---|---|:-:|:-:|
| `interface.barre-a-gauche` | Icônes de la barre des tâches alignées à gauche | ✅ |  |
| `interface.fin-de-tache` | « Fin de tâche » dans le clic droit de la barre des tâches | ✅ |  |
| `interface.widgets` | Désactiver les Widgets (fil d'actualités MSN) | ✅ | oui |
| `interface.bouton-copilot` | Masquer le bouton Copilot de la barre des tâches | ✅ |  |
| `interface.bouton-vue-taches` | Masquer le bouton Vue des tâches |  |  |
| `interface.recherche-icone` | Barre de recherche réduite à une icône |  |  |
| `interface.ne-jamais-combiner` | Ne jamais regrouper les boutons (avec libellés) |  |  |
| `interface.demarrer-sans-promotions` | Menu Démarrer : pas de conseils ni de promotions | ✅ |  |
| `interface.demarrer-sans-notif-compte` | Menu Démarrer : pas de relances du compte Microsoft | ✅ |  |
| `interface.demarrer-sans-recents` | Menu Démarrer : ne pas afficher les fichiers récents |  |  |
| `interface.alt-tab-fenetres` | Alt+Tab : uniquement les fenêtres (pas les onglets Edge) | ✅ |  |
| `interface.barres-defilement` | Barres de défilement toujours visibles | ✅ |  |
| `interface.menus-rapides` | Menus qui s'ouvrent sans délai |  |  |
| `interface.raccourcis-accessibilite` | Pas de touches rémanentes avec 5× Maj (ni filtre avec Maj maintenu) | ✅ |  |
| `interface.alt-maj` | Désactiver Alt+Maj (changement de clavier par erreur) | ✅ |  |
| `interface.historique-presse-papier` | Historique du presse-papier (Win+V) | ✅ |  |
| `interface.souris-sans-acceleration` | Souris sans accélération |  |  |

### Recherche

| Identifiant | Réglage | Rec. | Admin |
|---|---|:-:|:-:|
| `recherche.sans-web` | Recherche Windows sans résultats Bing | ✅ | oui |
| `recherche.sans-points-forts` | Pas de « points forts de la recherche » | ✅ |  |
| `recherche.sans-cloud` | Ne pas chercher dans OneDrive / Outlook en ligne |  |  |
| `recherche.sans-historique` | Ne pas conserver l'historique de recherche |  |  |
| `recherche.installer-everything` | Installer Everything (recherche de fichiers instantanée) |  |  |
| `recherche.installer-powertoys` | Installer PowerToys (lanceur Alt+Espace, FancyZones…) |  |  |

### Interruptions (publicités, relances, suggestions)

| Identifiant | Réglage | Rec. | Admin |
|---|---|:-:|:-:|
| `interruptions.terminer-configuration` | Plus d'écran « Terminons la configuration de votre appareil » | ✅ |  |
| `interruptions.bienvenue-apres-maj` | Pas de page « Bienvenue » après les mises à jour | ✅ |  |
| `interruptions.astuces` | Pas de notifications « astuces et suggestions » | ✅ |  |
| `interruptions.suggestions-parametres` | Pas de contenu suggéré dans l'appli Paramètres | ✅ |  |
| `interruptions.applis-auto-installees` | Pas d'installation automatique d'applis « suggérées » | ✅ |  |
| `interruptions.ecran-verrouillage` | Écran de verrouillage sans « le saviez-vous » ni pub | ✅ |  |
| `interruptions.pub-onedrive-explorateur` | Pas de bandeaux OneDrive / Microsoft 365 dans l'Explorateur | ✅ |  |
| `interruptions.id-publicitaire` | Désactiver l'identifiant publicitaire | ✅ |  |
| `interruptions.experiences-personnalisees` | Pas d'« expériences personnalisées » basées sur les diagnostics | ✅ |  |
| `interruptions.acces-rapide-recents` | Accès rapide sans fichiers récents ni dossiers fréquents |  |  |

### Terminal

| Identifiant | Réglage | Rec. | Admin |
|---|---|:-:|:-:|
| `terminal.windows-terminal-par-defaut` | Windows Terminal comme terminal par défaut | ✅ |  |
| `terminal.profil-powershell` | Profil PowerShell : UTF-8, complétion par menu, historique intelligent | ✅ |  |
| `terminal.execution-scripts` | Autoriser les scripts PowerShell locaux (RemoteSigned) | ✅ |  |
| `terminal.alias-python-store` | Empêcher « python » d'ouvrir le Microsoft Store | ✅ |  |
| `terminal.chemins-longs` | Autoriser les chemins de plus de 260 caractères | ✅ | oui |
| `terminal.git-chemins-longs` | Git : autoriser les chemins longs | ✅ |  |
| `terminal.mode-developpeur` | Mode développeur (liens symboliques sans droits admin) |  | oui |
| `terminal.quickedit-off` | Ancienne console : un clic ne met plus le script en pause |  |  |
| `terminal.utf8-systeme` | UTF-8 pour tout le système (option bêta de Windows) |  | oui |
| `terminal.installer-powershell7` | Installer PowerShell 7 |  |  |
| `terminal.installer-windows-terminal` | Installer Windows Terminal |  |  |

Le profil PowerShell ajouté par `terminal.profil-powershell` est un bloc délimité par `# >>> OptiWin >>>` et `# <<< OptiWin <<<`. Le reste de votre profil n'est pas touché, et `-Restore` retire uniquement ce bloc. Il apporte :

- l'UTF-8 pour les programmes externes (accents corrects dans git, python, node…) ;
- sous PowerShell 5.1, des fichiers écrits en UTF-8 par `>`, `Out-File` et `Set-Content` au lieu d'UTF-16/ANSI, et le vrai `curl`/`wget` au lieu de leurs alias ;
- Tab qui ouvre un menu de complétion, les flèches ↑/↓ qui cherchent dans l'historique, des suggestions grisées basées sur l'historique ;
- `Update-SessionPath` pour recharger le PATH après une installation, et `which`.

### Applications (toutes optionnelles)

Désinstallation pour l'utilisateur courant (réinstallables depuis le Microsoft Store) : Clipchamp, Actualités, Météo, Obtenir de l'aide, Astuces, Solitaire, Hub de commentaires, Microsoft 365 (raccourci Office), Cortana. Identifiants : `applications.clipchamp`, `applications.actualites`, etc. (voir `-List`).

Ce module nécessite Windows PowerShell 5.1 (`powershell.exe`), pas PowerShell 7.

## Ce qu'OptiWin ne fait pas (volontairement)

Ces améliorations restent manuelles, parce qu'elles sont trop dépendantes du matériel ou de l'usage, ou trop risquées pour être automatisées :

- **Exclusions Windows Defender / Dev Drive** pour accélérer `npm install` et les compilations : on ne désactive pas l'antivirus par script. Créez plutôt un Dev Drive (Paramètres > Système > Stockage > Disques et volumes).
- **`sudo`** (Windows 11 24H2) : Paramètres > Système > Pour les développeurs.
- **Regroupement par date dans « Téléchargements »** : clic droit dans le dossier > Regrouper par > (Aucun).
- **Navigateur et applis par défaut** : Paramètres > Applications > Applications par défaut.
- **Heures d'activité de Windows Update** : Paramètres > Windows Update > Options avancées.

## Bon à savoir

- Si vous lancez OptiWin en administrateur **avec un autre compte** que le vôtre (compte standard + identifiants admin), les réglages « utilisateur » s'appliquent au compte administrateur. Dans ce cas, lancez OptiWin deux fois : une fois en normal, une fois en admin avec `-Module` ou `-Id` pour les réglages admin.
- Une mise à jour majeure de Windows peut remettre certains réglages à zéro. Relancez simplement l'audit après.
- Les réglages qui ne concernent pas votre version de Windows apparaissent en `[N/A]` avec la raison.

## Tests

Avec [Pester 5](https://pester.dev) :

```powershell
Invoke-Pester -Path .\tests
```

Les tests vérifient la syntaxe, la cohérence des définitions et la gestion du bloc de profil, sans toucher au registre.

## Structure

```
OptiWin.ps1            Point d'entrée (audit, -Apply, -Restore, -List)
src/OptiWin.Core.ps1   Moteur : registre, sauvegarde, audit, application, restauration
tweaks/<Module>.ps1    Définitions des réglages (données) : ajouter un réglage = ajouter un bloc
tests/                 Tests Pester
```

Ajouter un réglage de registre :

```powershell
@{
    Id          = 'explorateur.mon-reglage'
    Title       = 'Ce que voit l''utilisateur'
    Why         = 'Pourquoi c''est une amélioration.'
    Recommended = $false
    Admin       = $false          # $true si HKLM ou HKCU\Software\Policies
    MinBuild    = 22000           # facultatif : 22000 = Windows 11
    Restart     = 'Explorer'      # facultatif : Explorer, Session ou Redemarrage
    Registry    = @(New-OWReg 'HKCU\Software\...' 'NomValeur' DWord 1)
}
```
