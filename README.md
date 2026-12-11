# Tarkyz

Bloqueur d'applications et de sites pour Windows, avec Mode Strict et déblocage d'urgence.

## Ce que fait Tarkyz

- **Bloque des applications** : toute app de la liste est fermée dès son lancement.
- **Bloque des sites web** sur tous les navigateurs (via le fichier hosts de Windows).
- **Règles programmées** : jours + plage horaire (ex. lun–ven, 9h–18h ; les plages de nuit type 22h–6h marchent aussi).
- **Limite par jour** : par exemple 30 min de Discord, puis l'appli se ferme jusqu'à minuit.
- **Pomodoro** : plusieurs rythmes, et une règle de blocage pendant le focus.
- **Temps d'écran** : total du jour et applis les plus utilisées, gardés sur le PC.
- **Décor vivant en ASCII** : prairie, eau, nuages ou étoiles.
- **Sessions focus** : bouton pour activer une règle tout de suite pendant 1 h.
- **Mode Strict** : tant que la règle est active, impossible de la supprimer, de la désactiver ou de retirer des apps/sites (on peut seulement en ajouter).
- **Déblocage d'urgence** : demande → 15 min d'attente → un code s'affiche → il faut le retaper. Limité à 1 fois par 24 h et par règle.
- **Masquage d'exécutable** (option) : si une app résiste à la fermeture, Tarkyz renomme temporairement son .exe et le remet en place à la fin.
- **Watchdog** : si quelqu'un arrête le service de blocage, un second service le relance dans les 5 secondes.

## Architecture

| Projet | Rôle |
|---|---|
| `Tarkyz.Core` | Toute la logique : règles, planning, Mode Strict, urgence, hosts, surveillance des processus |
| `Tarkyz.Service` | Service Windows (compte SYSTEM) qui applique réellement les blocages toutes les 2 s |
| `Tarkyz.Watchdog` | Second service qui relance `TarkyzService` s'il est arrêté |
| `Tarkyz.UI` | L'appli que tu utilises (WPF), sans droits admin ; elle ne fait que *demander* au service |

L'interface n'a aucun pouvoir : c'est le service qui décide et qui refuse de lever une règle verrouillée. C'est ce qui rend le Mode Strict efficace.

## Installer

Prérequis : Windows 10/11 et le [SDK .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) (ou Visual Studio 2022 avec la charge de travail « Développement .NET Desktop »).

1. Ouvre PowerShell **en tant qu'administrateur** dans le dossier `Tarkyz`.
2. Lance : `powershell -ExecutionPolicy Bypass -File .\installer\install.ps1`
3. Ouvre Tarkyz (raccourci créé au démarrage de session, ou `C:\Program Files\Tarkyz\App\Tarkyz.exe`).

Désinstaller : `installer\uninstall.ps1` (admin). C'est la porte de sortie ultime, il nettoie toujours le fichier hosts et restaure les .exe masqués.

Pour développer : ouvre `Tarkyz.sln` dans Visual Studio. Pour tester le service sans l'installer, lance `Tarkyz.Service` depuis Visual Studio **lancé en administrateur**.

## Antivirus / SmartScreen

Tarkyz n'utilise que des API Windows officielles, sans injection ni obfuscation. Malgré ça :
- **SmartScreen** affichera « Windows a protégé votre ordinateur » tant que l'exe n'est pas signé → « Informations complémentaires » → « Exécuter quand même ». Pour le supprimer en distribution publique, il faut un certificat de signature de code.
- **Defender** surveille les modifications du fichier hosts. Tarkyz n'y écrit que quand la liste change, et ne bloque jamais de domaine Microsoft. En cas de faux positif : [soumettre le fichier à Microsoft](https://www.microsoft.com/wdsi/filesubmission).

## Limites connues (à savoir)

- **Ce n'est pas un verrou absolu.** Un administrateur qui arrête les deux services ou lance le script de désinstallation lève tout. C'est voulu (c'est ton PC) ; le but est la friction, comme Jomo.
- **Blocage de sites via hosts** : contournable par un VPN, un proxy, ou le DNS sécurisé de Firefox (DoH). Une V2 pourrait utiliser le pare-feu Windows (WFP) pour aller plus loin.
- **Stub de masquage** : le .exe de remplacement est pour l'instant un simple fichier texte (Windows affichera « application non valide »). À remplacer par un petit exe qui affiche « Bloqué par Tarkyz ».
- **Projet jeune** : encore peu testé, et sans tests automatiques. Essaie-le d'abord dans une machine virtuelle.
- **Limites par jour** : elles comptent les applis, pas les sites.

## Idées pour la V2

Bilan de la semaine, limite par site, blocage par mot-clé dans les URL, extension navigateur, installeur .msi signé.
