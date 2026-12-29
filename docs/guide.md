# Le guide de Tarkyz

[← Retour à l'accueil](../README.md) · [English](guide.en.md)

Tout ce que le README ne dit pas, rangé ici pour qui veut aller au fond des choses.

## Ce que Tarkyz sait faire

**Bloquer des applis et des sites.** Tu choisis, ils ne s'ouvrent plus. Si une appli est déjà ouverte au moment où la règle commence, tu as une minute pour enregistrer ton travail avant qu'elle se ferme.

**Fermer la porte aux sites pour adultes.** Une case à cocher dans la règle, et plus de 800 000 sites se ferment dans le navigateur qui a l'extension. Sans elle, la centaine des plus connus reste fermée partout. La liste vit sur ton PC, dans l'extension : aucune adresse n'est envoyée ailleurs pour être vérifiée. Un site tout neuf peut encore passer, et les images d'un moteur de recherche ou d'un réseau social ne sont pas filtrées.

**Bloquer sans le crier sur les toits.** Coche « ajouter discrètement » et le site se ferme comme les autres, mais son nom ne s'affiche plus : la règle montre « ••• », et la page de blocage dit simplement « Ce site est bloqué ». Pour les sites pour adultes, c'est toujours le cas. Dans la règle, passe la souris sur « ••• » pour retrouver le nom.

**Doser au lieu d'interdire.** « 30 minutes de Discord par jour », et pas une de plus. Les sites comptent aussi, si l'extension est installée. Le compteur repart à minuit.

**Partir d'une règle toute prête.** « Révisions », « Matin sans réseaux », « Nuit calme », « Une heure de jeux »… Quand tu crées une règle, un clic remplit tout. Tu changes ce que tu veux, puis tu enregistres.

**Suivre ton rythme.** Chaque règle a ses jours et ses heures : le soir, le matin, la semaine. Une plage comme 22:00 à 06:00 passe minuit, et le bouton « toujours » la garde active jour et nuit.

**La liste blanche.** L'inverse du blocage : tout est fermé sauf les sites que tu choisis, comme Moodle ou Wikipédia. Pratique pour un examen, ou pour toujours. Elle a besoin de l'extension, et les navigateurs qui ne l'ont pas se ferment pendant ce temps. Pour garder la navigation privée, coche « Autoriser en navigation privée » dans les réglages de l'extension : sinon, le navigateur se ferme lui aussi, pour qu'une fenêtre privée n'y échappe pas.

**Le Pomodoro.** Quatre rythmes, ou le tien. Les distractions se coupent pendant le focus et reviennent à la pause. Le bouton plein écran ne laisse que le minuteur, en grand, sur ton décor. Dans les options, tu peux te fixer un objectif du jour, par exemple 6 h de focus : la barre avance minute après minute, pendant que tu travailles. Le clavier suffit : espace pour lancer ou mettre en pause, F pour le plein écran, Échap pour refermer.

**Un objectif positif.** Pas seulement moins d'écran, mais plus de ce qui compte : « une heure de lecture par jour ». Tu choisis les applis qui comptent, ou tes focus, et une barre se remplit dans la colonne de gauche.

**Le bilan de la semaine.** Ton temps d'écran jour par jour, tes heures de concentration, les tentatives évitées si tu as l'extension, et ta série de jours tenus. La série s'affiche aussi sur la page de blocage, au moment où elle sert le plus. Un jour est tenu quand tu as utilisé le PC sans déblocage d'urgence et sans dépasser ta limite de temps d'écran. Un jour sans PC ne casse rien.

**Voir quand l'envie revient.** Clique sur l'icône de l'extension : elle te dit combien de fois tu as voulu ouvrir un site bloqué ces 7 derniers jours, lesquels, et vers quelle heure. Ce détail reste dans ton navigateur, et les sites discrets n'y ont pas de nom. Tarkyz n'en reçoit que le nombre de tentatives, pour le bilan de la semaine.

**Le mode strict.** Une règle stricte et active ne se supprime pas sur un coup de tête. Elle se verrouille même une heure avant de commencer. Pour une vraie urgence, il y a une sortie, mais elle demande quinze minutes d'attente, puis un code, ou, si tu préfères, une phrase peu flatteuse à recopier à la main. La règle revient ensuite toute seule, à la fin du blocage en cours et au plus tard 24 heures après. Tu peux aussi la rallumer avant, avec le bouton « réactiver ».

**Des sons, si tu veux.** Un fond sonore doux qui suit ton décor (le vent, l'eau, la pluie, une nuit au bord de l'étang), pendant les focus ou quand Tarkyz est à l'écran, et une clochette à la fin d'un focus. Tout se règle dans ⚙ paramètres, et rien ne joue tant que tu ne l'as pas demandé.

**Un petit compteur près de l'horloge.** Pendant un Pomodoro ou un blocage, si tu l'allumes dans les paramètres.

**Deux langues.** Tarkyz suit la langue de Windows, et passe du français à l'anglais d'un clic dans les paramètres.

**Les mises à jour.** Une nouvelle version ? Tarkyz la télécharge, vérifie son empreinte et l'installe. Tes règles restent où elles sont.

## Le décor qui vit avec toi

Prairie, eau, nuages ou étoiles : tout est dessiné en direct avec des lettres et des signes, sans photo ni vidéo. Le décor réagit à la souris. En mode « selon l'heure », il suit la journée : nuages le matin, prairie l'après-midi, eau le soir, étoiles la nuit.

Il garde aussi la trace de tes efforts :

- l'herbe pousse avec ta série de jours tenus, et des fleurs apparaissent dès le septième jour ;
- chaque focus terminé laisse, pour la semaine, une grande fleur dans le pré, un canard jaune sur l'eau, un oiseau dans les nuages ou une étoile dorée dans la nuit ;
- quand un blocage commence, une rafale de vent traverse le pré.

## Ajouter l'extension à ton navigateur

Elle est installée avec Tarkyz, dans `C:\Program Files\Tarkyz\Extension`. Elle n'est pas dans les boutiques : on l'ajoute à la main, une seule fois.

**Edge ou Chrome**

1. Ouvre `edge://extensions` (ou `chrome://extensions`).
2. Active le **Mode développeur**.
3. Clique sur **Charger l'extension décompressée** et choisis le dossier `C:\Program Files\Tarkyz\Extension`.

Elle se met à jour toute seule avec Tarkyz. Le navigateur te rappellera parfois qu'une extension en mode développeur est active : c'est normal.

**Firefox**

1. Ouvre `about:debugging#/runtime/this-firefox`.
2. Clique sur **Charger un module complémentaire temporaire** et choisis `manifest.json` dans le même dossier.

Firefox l'oublie à chaque fermeture : il faudra la recharger au prochain lancement.

## Questions fréquentes

### Est-ce que je peux tricher ?

Tu peux essayer. En mode strict :

- changer l'heure de Windows ne raccourcit pas le blocage ;
- renommer une appli ne la cache pas ;
- supprimer la règle juste avant qu'elle commence ne marche pas, puisqu'elle se verrouille une heure avant ;
- quitter Tarkyz ou arrêter son service ne suffit pas, le gardien le relance ;
- le code d'urgence ne se demande pas « au cas où » pour plus tard : il ne sert qu'une heure.

Mais il reste une porte, et c'est voulu. C'est ton PC : un administrateur peut toujours désinstaller Tarkyz, en recopiant une phrase un peu gênante. Un proxy peut aussi contourner le blocage des sites. Tarkyz ne t'enferme pas. Il change une envie de deux secondes en vraie décision, et c'est souvent assez.

### La limite par jour marche-t-elle pour les sites ?

Oui, avec l'extension. Elle compte le temps passé sur les sites de la règle quand tu les as devant toi, ou quand ils jouent du son. Applis et sites partagent le même compteur, et quand la limite est atteinte, tout se bloque jusqu'à minuit. Sans l'extension, seules les applis sont comptées.

### Comment le désinstaller ?

Dans **Paramètres → Applications**, cherche **Tarkyz**, puis **Désinstaller**. Tous les blocages sont levés proprement, et tu choisis de garder ou non tes données.

## Comment ça marche

```mermaid
flowchart LR
    A["Tarkyz<br>l'appli que tu vois"] -- demande --> B["Le service<br>décide et bloque"]
    C["Le gardien"] -- "relance s'il s'arrête" --> B
    B --> D["Applis"]
    B --> E["Sites"]
```

L'appli n'a aucun pouvoir : elle demande, le service décide. Face à une règle stricte, il ne négocie pas. Tout le verrou tient là.

| Projet | Rôle |
|---|---|
| `Tarkyz.Core` | Les règles, les horaires, le mode strict, le blocage |
| `Tarkyz.Service` | Le service Windows qui applique les blocages |
| `Tarkyz.Watchdog` | Le gardien qui relance le service |
| `Tarkyz.UI` | L'appli et ses décors (WPF) |
| `Tarkyz.Tests` | Les tests, lancés par GitHub à chaque changement |

À chaque changement, GitHub compile Tarkyz, lance les tests, puis l'installe, l'essaie et le désinstalle sur une machine Windows neuve. Les versions sortent tout droit de ce circuit, avec leur empreinte SHA-256.

Pour la sécurité dans le détail, voir [SECURITY.md](../SECURITY.md).

## Le compiler soi-même

Il faut Windows et le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). Dans PowerShell ouvert en administrateur :

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\install.ps1
```
