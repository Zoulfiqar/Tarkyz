<p align="center">
  <img src="docs/banniere.png" alt="Tarkyz, le calme verrouillé" width="100%">
</p>

<p align="center">
  <b>Tu voulais juste regarder une vidéo. Trois heures plus tard, tu es encore là.</b><br>
  Tarkyz verrouille les distractions et te rend ton temps. En échange, il t'offre une prairie. 🌿
</p>

<p align="center">
  <a href="https://github.com/Zoulfiqar/Tarkyz/actions/workflows/build.yml"><img src="https://github.com/Zoulfiqar/Tarkyz/actions/workflows/build.yml/badge.svg" alt="Compilation et tests"></a>
  <img src="https://img.shields.io/badge/Windows-10%20et%2011-3f6b35?style=flat-square" alt="Windows 10 et 11">
  <img src="https://img.shields.io/badge/.NET-10-5f9a4c?style=flat-square" alt=".NET 10">
  <img src="https://img.shields.io/badge/prix-gratuit-d9a03f?style=flat-square" alt="Gratuit">
  <img src="https://img.shields.io/badge/donn%C3%A9es-sur%20ton%20PC-123a47?style=flat-square" alt="Tes données restent sur ton PC">
</p>

<p align="center">
  <b>Français</b> · <a href="README.en.md">English</a>
</p>

---

## 🌱 Ce que Tarkyz fait pour toi

| | |
|---|---|
| 🚪 **Ferme les distractions** | Choisis des applis et des sites : ils ne s'ouvrent plus. Si l'appli est déjà ouverte, tu as une minute pour enregistrer ton travail. |
| ⏳ **Dose au lieu d'interdire** | « 30 minutes de Discord par jour », et pas une de plus. Les sites aussi, avec l'extension. Le compteur repart à minuit. |
| 🌿 **Une page à la place de l'erreur** | Avec l'extension pour Edge, Chrome et Firefox, un site bloqué laisse place à ton décor et au temps qu'il reste. |
| 📝 **Liste blanche** | L'inverse : tout est bloqué sauf les sites que tu choisis, comme Moodle ou Wikipédia. Pour un examen, ou en permanence avec le planning « toujours ». Il faut l'extension, et les autres navigateurs se ferment pendant ce temps. |
| 🗓️ **Suit ton rythme** | Le soir, le matin, la semaine : chaque règle a ses jours et ses heures. |
| 🍅 **Pomodoro** | Quatre rythmes, ou le tien. Les distractions se coupent pendant le focus et reviennent à la pause. En plein écran, rien que le minuteur. Et chaque focus terminé laisse un arbre, un canard, un oiseau ou une étoile dorée dans ton décor. |
| ★ **Objectif positif** | Pas seulement moins d'écran : « 1 h de lecture par jour », avec sa barre qui se remplit. |
| ◔ **Près de l'horloge** | Un petit compteur au-dessus de l'horloge de Windows, si tu le veux. |
| 📊 **Bilan de la semaine** | Ton temps d'écran jour par jour, tes focus, et ta série de jours tenus : ✿ 6 jours sans déblocage d'urgence ni limite dépassée. Le pré pousse avec elle, et fleurit dès le 7ᵉ jour. |
| 👋 **Fait connaissance** | Au premier lancement, cinq questions, et Tarkyz te propose des règles qui te ressemblent. |
| 🇬🇧 **Parle anglais aussi** | Tarkyz suit la langue de Windows. Un clic dans ⚙ paramètres, et il passe du français à l'anglais. |
| ⬆️ **Reste à jour en un clic** | Une nouvelle version ? Tarkyz la télécharge, la vérifie et l'installe. Tes règles ne bougent pas. |
| 🔒 **Tient bon quand tu craques** | Le mode strict connaît tes ruses et les a déjà déjouées. Pour une vraie urgence, une sortie existe… après 15 minutes d'attente, et une phrase à recopier à la main si tu le choisis. |

## 🎨 Quatre décors, vivants

Pas de photo ni de vidéo : tout est dessiné en direct avec des lettres et des signes. Passe la souris, le décor réagit. Les couleurs de l'appli suivent, en clair comme en sombre. Et si tu choisis « selon l'heure », le décor change avec la journée : nuages le matin, prairie l'après-midi, eau le soir, étoiles la nuit.

<p align="center">
  <img src="docs/decors.svg" alt="Les quatre décors : prairie, eau, nuages, étoiles" width="100%">
</p>

## 🌿 Un site bloqué ? Une page, pas une erreur

Avec l'extension pour Edge, Chrome et Firefox, fini le message d'erreur du navigateur : tu vois quel site est bloqué, par quelle règle, combien de temps il reste, et ton objectif. Le tout dans ton décor.

<table>
  <tr>
    <td><img src="docs/extension-grass-dark.png" alt="Instagram bloqué, dans la prairie de nuit"></td>
    <td><img src="docs/extension-clouds-light.png" alt="YouTube bloqué, dans les nuages"></td>
  </tr>
  <tr>
    <td><img src="docs/extension-water-light.png" alt="YouTube bloqué, sur l'eau"></td>
    <td><img src="docs/extension-stars-dark.png" alt="YouTube bloqué, sous les étoiles"></td>
  </tr>
</table>
## 🚀 L'installer

1. Télécharge `Tarkyz-installation.exe` depuis la page [**Releases**](../../releases).
2. Double-clique dessus et accepte la demande de Windows.
3. Lis ce que Tarkyz va faire, puis **Suivant**.

Pour la 0.4 et avant, c'est `Tarkyz-installation.zip` : clic droit, **Extraire tout**, puis double-clic sur **Installer Tarkyz**.

Tarkyz s'ouvre, et tu le retrouves ensuite dans le menu Démarrer.

<details>
<summary><b>🌿 Ajouter l'extension à ton navigateur (facultatif)</b></summary>
<br>

Elle est installée avec Tarkyz, dans `C:\Program Files\Tarkyz\Extension`. Elle n'est pas encore dans les boutiques : on l'ajoute à la main, une seule fois.

**Edge ou Chrome**
1. Ouvre `edge://extensions` (ou `chrome://extensions`).
2. Active le **Mode développeur**.
3. Clique sur **Charger l'extension décompressée** et choisis le dossier `C:\Program Files\Tarkyz\Extension`.

Elle se met à jour toute seule avec Tarkyz. Le navigateur peut te rappeler qu'une extension en mode développeur est active : c'est normal.

**Firefox**
1. Ouvre `about:debugging#/runtime/this-firefox`.
2. Clique sur **Charger un module complémentaire temporaire** et choisis `manifest.json` dans le même dossier.

Firefox la retire à chaque fermeture : il faut la recharger au prochain lancement.
</details>

> [!IMPORTANT]
> Tarkyz n'est pas encore signé. Si **Contrôle intelligent des applications** (*Smart App Control*) est activé sur ton PC, Windows l'empêchera de démarrer. Le désactiver réduit la protection de ton PC : essaie plutôt Tarkyz dans une machine virtuelle en attendant.

> [!NOTE]
> Tarkyz sort tout juste de terre et pousse vite 🌱 Une idée, un bug ? Passe par les [Issues](../../issues), chaque retour le rend meilleur.

## 🔐 Et mes données ?

Elles ne quittent jamais ton PC. Zéro compte, zéro serveur, zéro publicité : ton prénom, tes réponses et ton temps d'écran restent chez toi, point final. Seule sortie sur Internet : si tu le demandes, Tarkyz regarde sur GitHub si une nouvelle version existe. Et sous la prairie, il y a un coffre-fort : [découvre comment Tarkyz te protège](SECURITY.md).

## ✍️ Code signing policy

Tarkyz n'est pas encore signé. Une demande est en préparation : signature gratuite par [SignPath.io](https://about.signpath.io), avec un certificat de la [SignPath Foundation](https://signpath.org).

- **Committers and reviewers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Approvers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Privacy policy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.
- **System changes:** Tarkyz installs two Windows services, edits the hosts file to block websites, closes the apps chosen by the user, starts with the Windows session, and lets the optional Tarkyz extension for Edge, Chrome and Firefox ask it which websites are blocked. The installer says so before it starts, and uninstalling from Windows Settings removes everything.

## 🤔 Questions fréquentes

<details>
<summary><b>Est-ce que je peux tricher ?</b></summary>
<br>

Tu peux essayer, on a pris de l'avance 😏 En mode strict :

- changer l'heure de Windows ne raccourcit pas le blocage ;
- renommer une appli ne la cache pas ;
- supprimer la règle juste avant qu'elle commence ne marche plus : elle se verrouille une heure avant ;
- quitter Tarkyz ou arrêter son service ne suffit pas : le gardien le relance ;
- le code d'urgence demande 15 minutes d'attente, et ne se met pas de côté pour plus tard.

Et la sortie ? Elle existe, et on y tient : c'est **ton** PC, un administrateur peut toujours désinstaller Tarkyz (en recopiant une phrase un peu gênante). Un proxy peut aussi contourner le blocage des sites. Tarkyz ne t'enferme pas : il transforme une envie de deux secondes en vraie décision, et ça change tout.
</details>

<details>
<summary><b>La limite par jour marche-t-elle pour les sites ?</b></summary>
<br>

Oui, avec l'extension pour ton navigateur : elle compte le temps passé sur les sites de la règle, quand tu les as devant toi ou qu'ils jouent du son. Applis et sites partagent le même compteur, et dès que la limite est atteinte, tout se bloque jusqu'à minuit. Sans l'extension, seules les applis sont comptées.
</details>

<details>
<summary><b>Comment le désinstaller ?</b></summary>
<br>

Dans **Paramètres → Applications**, cherche **Tarkyz**, puis **Désinstaller**. Tous les blocages sont levés proprement, et tu choisis de garder ou non tes données.
</details>

## 🛠️ Pour les curieux

<details>
<summary><b>Comment ça marche</b></summary>
<br>

```mermaid
flowchart LR
    A["🌿 Tarkyz<br>l'appli que tu vois"] -- demande --> B["🔒 Le service<br>décide et bloque"]
    C["👀 Le gardien"] -- "relance s'il s'arrête" --> B
    B --> D["Applis"]
    B --> E["Sites"]
```

L'appli n'a aucun pouvoir : elle *demande*, le service *décide*. Et face à une règle stricte, il ne négocie pas. C'est tout le secret du verrou.

| Projet | Rôle |
|---|---|
| `Tarkyz.Core` | Les règles, les horaires, le mode strict, le blocage |
| `Tarkyz.Service` | Le service Windows qui applique les blocages |
| `Tarkyz.Watchdog` | Le gardien qui relance le service |
| `Tarkyz.UI` | L'appli et ses décors (WPF) |
| `Tarkyz.Tests` | Les tests, lancés par GitHub à chaque changement |
</details>

<details>
<summary><b>Le compiler soi-même</b></summary>
<br>

Il faut Windows et le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). Dans PowerShell ouvert en administrateur :

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\install.ps1
```
</details>

## 🌻 Ce qui pousse

- [ ] Écran de respiration à la place d'une fermeture sèche
- [ ] Jardin qui grandit à chaque focus
- [ ] Application signée

Ce qui a déjà fleuri est dans le [journal des versions](CHANGELOG.md), et toutes les graines sont les bienvenues : [voici comment participer](CONTRIBUTING.md).

---

<p align="center">
  <sub>Fait avec des <code>/</code>, des <code>|</code> et des <code>\</code> 🌾 · Licence dans <a href="LICENSE">LICENSE</a></sub>
</p>
