# OptiWin

Corrige les défauts d'ergonomie de Windows 10 et 11 : Explorateur, barre des tâches et menu Démarrer, recherche, publicités et relances, ligne de commande, applis préinstallées.

- **Rien ne change sans votre accord.** À l'ouverture, OptiWin lit vos réglages et vous montre ce qu'il propose.
- **Tout s'annule.** L'état d'origine de chaque réglage est sauvegardé avant la première modification ; l'Historique rend à Windows ce qu'il avait avant.
- **Uniquement des réglages documentés** : ceux de l'appli Paramètres, des stratégies de Windows, ou des valeurs que Windows écrit lui-même. Aucun service désactivé, aucune protection retirée.
- **Rien n'est installé ni désinstallé d'office** : ces actions sont toujours à votre initiative.

## Lancer OptiWin

Double-cliquez sur **`OptiWin.cmd`**. Une fenêtre s'ouvre : c'est tout.

Rien à installer : OptiWin utilise PowerShell et le navigateur (Edge ou Chrome) déjà présents sur votre PC.

Si Windows affiche un avertissement de sécurité au premier lancement (fichier téléchargé depuis Internet), confirmez l'ouverture : « Ouvrir », ou « Informations complémentaires » puis « Exécuter quand même ».

## L'interface

- **Accueil** : un tableau d'interrupteurs, un par réglage recommandé. Un bouton les passe en revue et les active d'un coup ; chaque interrupteur mène au réglage correspondant.
- **Rubriques** : chaque réglage est une ligne avec son bénéfice, un interrupteur à effet immédiat, et un détail dépliable (schéma avant/après, ce qui est modifié exactement).
- **Recherche** : tapez « pub », « clic droit », « clavier »… (Ctrl+K ou `/` pour y aller au clavier).
- **Historique** : tout ce qu'OptiWin a modifié, avec un bouton Annuler par ligne.

Quelques règles de conception :

- Les réglages **recommandés** n'ont pas d'inconvénient connu (sécurité, publicités, relances). Tout ce qui relève du goût est proposé, jamais compté dans le score ni activé d'office.
- Un réglage déjà actif avant OptiWin est affiché « Déjà en place » : OptiWin n'annule que ce qu'il a fait lui-même.
- Les réglages qui demandent des droits administrateur portent un bouclier ; Windows demande l'autorisation au moment voulu, une seule fois par lot.
- Le redémarrage de l'Explorateur est proposé dans une barre en bas de fenêtre, jamais imposé.
- Si une mise à jour de Windows remet un réglage à zéro, l'accueil le signale et propose de le réactiver.
- L'interface suit le thème clair ou sombre et la couleur d'accentuation de Windows, se pilote entièrement au clavier et respecte l'option « réduire les animations ».

## Réglages

✅ = recommandé. Les autres sont au choix.

### Explorateur

Retrouver et ouvrir vos fichiers plus vite, sans se faire piéger.

| Réglage | Identifiant | Rec. | Admin |
|---|---|:-:|:-:|
| Voir la vraie extension des fichiers | `explorateur.extensions` | ✅ |  |
| Menu clic droit complet | `explorateur.menu-contextuel-classique` |  |  |
| Ouvrir l'Explorateur sur vos disques | `explorateur.ouvrir-ce-pc` |  |  |
| Lignes resserrées | `explorateur.mode-compact` |  |  |
| Afficher les fichiers cachés | `explorateur.fichiers-caches` |  |  |
| Le volet de gauche suit le dossier ouvert | `explorateur.volet-suit-dossier` |  |  |
| Retirer « Galerie » du volet de gauche | `explorateur.masquer-galerie` |  |  |
| Retirer « Accueil » du volet de gauche | `explorateur.masquer-accueil` |  |  |

### Bureau et clavier

Barre des tâches, menu Démarrer, fenêtres, clavier et souris.

| Réglage | Identifiant | Rec. | Admin |
|---|---|:-:|:-:|
| Fermer une appli bloquée depuis la barre des tâches | `bureau.fin-de-tache` | ✅ |  |
| Icônes de la barre des tâches à gauche | `bureau.barre-a-gauche` |  |  |
| Un bouton par fenêtre, avec son titre | `bureau.ne-jamais-combiner` |  |  |
| Retirer les Widgets | `bureau.widgets` |  | oui |
| Retirer le bouton Copilot | `bureau.bouton-copilot` |  |  |
| Retirer le bouton Vue des tâches | `bureau.bouton-vue-taches` |  |  |
| Réduire la recherche à une icône | `bureau.recherche-icone` |  |  |
| Menu Démarrer sans promotions | `bureau.demarrer-sans-promotions` | ✅ |  |
| Menu Démarrer sans relances du compte Microsoft | `bureau.demarrer-sans-notif-compte` | ✅ |  |
| Ne pas montrer les fichiers récents | `bureau.demarrer-sans-recents` |  |  |
| Barres de défilement toujours visibles | `bureau.barres-defilement` | ✅ |  |
| Alt+Tab sans les onglets d'Edge | `bureau.alt-tab-fenetres` |  |  |
| Menus sans temps d'attente | `bureau.menus-rapides` |  |  |
| Plus de fenêtre surprise après 5 appuis sur Maj | `bureau.raccourcis-accessibilite` | ✅ |  |
| Retrouver vos derniers copier-coller | `bureau.historique-presse-papier` | ✅ |  |
| Empêcher le clavier de changer de langue tout seul | `bureau.alt-maj` |  |  |
| Souris à vitesse constante | `bureau.souris-sans-acceleration` |  |  |

### Recherche

Trouver ce que vous cherchez, sans détour par Internet.

| Réglage | Identifiant | Rec. | Admin |
|---|---|:-:|:-:|
| Recherche sans résultats Internet | `recherche.sans-web` | ✅ | oui |
| Recherche sans illustrations du jour | `recherche.sans-points-forts` | ✅ |  |
| Chercher uniquement sur ce PC | `recherche.sans-cloud` |  |  |
| Ne pas garder l'historique des recherches | `recherche.sans-historique` |  |  |
| Installer Everything : trouver un fichier instantanément | `recherche.installer-everything` |  |  |
| Installer PowerToys : tout lancer au clavier | `recherche.installer-powertoys` |  |  |

### Tranquillité

Moins de publicités, de relances et de suggestions.

| Réglage | Identifiant | Rec. | Admin |
|---|---|:-:|:-:|
| Plus d'écran « Terminons la configuration » | `tranquillite.terminer-configuration` | ✅ |  |
| Pas de présentation après les mises à jour | `tranquillite.bienvenue-apres-maj` | ✅ |  |
| Pas de notifications d'astuces | `tranquillite.astuces` | ✅ |  |
| Aucune appli installée sans votre accord | `tranquillite.applis-auto-installees` | ✅ |  |
| Paramètres sans encarts promotionnels | `tranquillite.suggestions-parametres` | ✅ |  |
| Écran de verrouillage sans messages | `tranquillite.ecran-verrouillage` | ✅ |  |
| Explorateur sans bandeaux OneDrive | `tranquillite.pub-onedrive-explorateur` | ✅ |  |
| Pas de publicité ciblée dans les applis | `tranquillite.id-publicitaire` | ✅ |  |
| Pas d'offres basées sur vos données d'utilisation | `tranquillite.experiences-personnalisees` | ✅ |  |
| Accès rapide sans fichiers récents | `tranquillite.acces-rapide-recents` |  |  |

### Développeur (au choix)

Pour celles et ceux qui utilisent la ligne de commande. Sinon, rien ici n'est nécessaire.

| Réglage | Identifiant | Rec. | Admin |
|---|---|:-:|:-:|
| Windows Terminal par défaut | `developpeur.windows-terminal-par-defaut` | ✅ |  |
| PowerShell plus agréable | `developpeur.profil-powershell` | ✅ |  |
| Autoriser vos scripts PowerShell | `developpeur.execution-scripts` | ✅ |  |
| « python » n'ouvre plus le Microsoft Store | `developpeur.alias-python-store` | ✅ |  |
| Chemins de plus de 260 caractères | `developpeur.chemins-longs` | ✅ | oui |
| Git accepte les chemins longs | `developpeur.git-chemins-longs` | ✅ |  |
| Installer PowerShell 7 | `developpeur.installer-powershell7` |  |  |
| Installer Windows Terminal | `developpeur.installer-windows-terminal` |  |  |
| Mode développeur de Windows *(avancé)* | `developpeur.mode-developpeur` |  | oui |
| Ancienne console : un clic ne fige plus le programme *(avancé)* | `developpeur.quickedit-off` |  |  |
| UTF-8 pour tout le système *(avancé)* | `developpeur.utf8-systeme` |  | oui |

### Applications (au choix)

Désinstaller les applis préinstallées dont vous ne vous servez pas. Elles restent disponibles dans le Microsoft Store.

Désinstallation pour votre compte, après confirmation : Clipchamp, Actualités, Météo, Solitaire Collection, Microsoft 365 (Office), Astuces, Obtenir de l'aide, Hub de commentaires, Cortana.


Le réglage « PowerShell plus agréable » ajoute à votre profil un bloc délimité par `# >>> OptiWin >>>` et `# <<< OptiWin <<<` ; le reste du profil n'est pas touché et l'annulation retire uniquement ce bloc. Il apporte l'UTF-8 pour les programmes externes, des fichiers écrits en UTF-8 sous PowerShell 5.1, le vrai `curl`, un menu de complétion sur Tab, la recherche dans l'historique avec les flèches, et les commandes `Update-SessionPath` et `which`.

## Ce qu'OptiWin ne fait pas (volontairement)

Ces améliorations restent manuelles, parce qu'elles dépendent trop du matériel ou de l'usage, ou sont trop risquées pour être automatisées :

- **Exclusions Windows Defender et Dev Drive** pour accélérer les compilations : on ne touche pas à l'antivirus par script. Créez plutôt un Dev Drive (Paramètres > Système > Stockage > Disques et volumes).
- **`sudo`** (Windows 11 24H2) : Paramètres > Système > Pour les développeurs.
- **Regroupement par date dans « Téléchargements »** : clic droit dans le dossier > Regrouper par > (Aucun).
- **Navigateur et applis par défaut** : Paramètres > Applications > Applications par défaut.
- **Heures d'activité de Windows Update** : Paramètres > Windows Update > Options avancées.

## En ligne de commande

La même chose sans interface, dans PowerShell :

```powershell
powershell -ExecutionPolicy Bypass -File .\OptiWin.ps1
```

| Commande | Effet |
|---|---|
| `.\OptiWin.ps1` | Audit : état de chaque réglage, sans rien modifier |
| `.\OptiWin.ps1 -Detail` | Audit avec l'explication de chaque réglage |
| `.\OptiWin.ps1 -List` | Liste de tous les réglages |
| `.\OptiWin.ps1 -Apply` | Active les réglages recommandés manquants, après confirmation |
| `.\OptiWin.ps1 -Apply -Module Developpeur` | Active les recommandés d'une rubrique au choix |
| `.\OptiWin.ps1 -Apply -Id explorateur.fichiers-caches` | Active un réglage précis (jokers acceptés : `-Id 'bureau.*'`) |
| `.\OptiWin.ps1 -Apply -All` | Ajoute les réglages au choix (jamais les installations, désinstallations ni réglages avancés) |
| `.\OptiWin.ps1 -Apply -WhatIf` | Montre ce qui serait fait, sans rien modifier |
| `.\OptiWin.ps1 -Restore` | Annule tout ce qu'OptiWin a fait (accepte `-Id` et `-Module`) |

Options : `-Force` (pas de confirmation), `-NoRestart` (ne redémarre pas l'Explorateur). Les réglages marqués « admin » demandent une console PowerShell ouverte en administrateur.

## Où sont rangées les choses

| Quoi | Où |
|---|---|
| Sauvegarde de l'état d'origine | `%LOCALAPPDATA%\OptiWin\etat-origine.json` |
| Journal de l'interface (utile en cas de souci) | `%LOCALAPPDATA%\OptiWin\optiwin.log` |

L'interface est une page servie par OptiWin **uniquement sur votre PC** (adresse `127.0.0.1`). Elle n'est pas joignable depuis le réseau, et un jeton aléatoire créé à chaque lancement empêche tout autre programme ou site web de lui donner des ordres. Le serveur s'arrête quand vous fermez la fenêtre.

## En cas de souci

- **Rien ne s'ouvre après le double-clic** : ouvrez PowerShell dans le dossier d'OptiWin et lancez la commande ci-dessous. Elle affiche l'erreur et l'adresse de l'interface, à ouvrir dans votre navigateur.

```powershell
powershell -ExecutionPolicy Bypass -File .\OptiWin.Gui.ps1 -NoWindow
```

- **« OptiWin s'est arrêté »** dans la fenêtre : le moteur s'éteint quand la fenêtre reste fermée ou endormie trop longtemps. Relancez `OptiWin.cmd` ; vos réglages et l'Historique sont conservés.
- **Un réglage ne produit aucun effet visible** : certains demandent de redémarrer l'Explorateur, de rouvrir la session ou de redémarrer le PC ; le détail de chaque ligne l'indique.
- Le journal `%LOCALAPPDATA%\OptiWin\optiwin.log` garde la trace des erreurs.

## État du projet

L'interface est testée dans un vrai navigateur (15 parcours, audit d'accessibilité en thème clair et sombre) contre un faux moteur, et les définitions de réglages sont vérifiées automatiquement. Le moteur PowerShell, lui, n'a pas encore été validé sur une machine Windows réelle : commencez par un audit, activez quelques réglages, puis vérifiez que l'Historique les annule bien.

## Développement

```
OptiWin.cmd              Lanceur de l'interface (double-clic)
OptiWin.Gui.ps1          Démarre le serveur local et ouvre la fenêtre
OptiWin.ps1              Ligne de commande
data/<Rubrique>.json     Définitions des réglages : la source unique
src/OptiWin.Core.ps1     Moteur : registre, sauvegarde, audit, activation, annulation
src/OptiWin.Server.ps1   Serveur local : sert ui/ et expose le moteur en JSON
ui/                      Interface (HTML, CSS, JavaScript, sans dépendance)
tests/                   Tests
```

| Test | Commande | Ce qu'il vérifie |
|---|---|---|
| Données | `node --test tests/data.test.mjs` | Cohérence de `data/*.json` avec le moteur et l'interface |
| Interface | `node tests/ui.test.cjs` | 15 parcours dans un navigateur (demande [Playwright](https://playwright.dev)) |
| Moteur | `Invoke-Pester -Path .\tests` | Syntaxe, définitions, bloc de profil (demande [Pester 5](https://pester.dev), sous Windows) |

Pour voir l'interface sans Windows, avec des données simulées : `node tests/mock-server.mjs`, puis ouvrez l'adresse affichée.

Ajouter un réglage de registre revient à ajouter un bloc dans `data/<Rubrique>.json` :

```json
{
  "id": "explorateur.mon-reglage",
  "section": "Navigation",
  "title": "Le bénéfice, en quelques mots",
  "why": "Une phrase qui explique ce que ça change pour l'utilisateur.",
  "recommended": false,
  "admin": false,
  "minBuild": 22000,
  "restart": "Explorer",
  "registry": [
    { "path": "HKCU\\Software\\...", "name": "NomDeLaValeur", "type": "DWord", "value": 1 }
  ]
}
```

`admin` vaut `true` pour `HKLM` et `HKCU\Software\Policies` ; `minBuild` 22000 désigne Windows 11 ; `restart` vaut `Explorer`, `Session` ou `Redemarrage`. Les tests de données signalent les oublis.
