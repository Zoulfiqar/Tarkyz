<p align="center">
  <img src="docs/banniere.svg" alt="Tarkyz, le calme verrouillé" width="100%">
</p>

<p align="center">
  <b>Tu voulais juste regarder une vidéo. Trois heures plus tard, tu es encore là.</b><br>
  Tarkyz ferme la porte aux distractions et te laisse avec un peu d'herbe qui ondule. 🌿
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20et%2011-3f6b35?style=flat-square" alt="Windows 10 et 11">
  <img src="https://img.shields.io/badge/.NET-10-5f9a4c?style=flat-square" alt=".NET 10">
  <img src="https://img.shields.io/badge/prix-gratuit-d9a03f?style=flat-square" alt="Gratuit">
  <img src="https://img.shields.io/badge/donn%C3%A9es-sur%20ton%20PC-123a47?style=flat-square" alt="Tes données restent sur ton PC">
</p>

---

## 🌱 Ce que Tarkyz fait pour toi

| | |
|---|---|
| 🚪 **Ferme les distractions** | Choisis des applis et des sites : ils ne s'ouvrent plus. Si l'appli est déjà ouverte, tu as une minute pour enregistrer ton travail. |
| ⏳ **Dose au lieu d'interdire** | « 30 minutes de Discord par jour », et pas une de plus. Le compteur repart à minuit. |
| 🗓️ **Suit ton rythme** | Le soir, le matin, la semaine : chaque règle a ses jours et ses heures. |
| 🍅 **Pomodoro** | Quatre rythmes, ou le tien. Les distractions se coupent pendant le focus et reviennent à la pause. |
| 📊 **Bilan de la semaine** | Ton temps d'écran jour par jour, tes focus, et ta série de jours sous ta limite. |
| 👋 **Fait connaissance** | Au premier lancement, cinq questions, et Tarkyz te propose des règles qui te ressemblent. |
| 🔒 **Tient bon quand tu craques** | En mode strict, impossible de tricher. En cas de vrai besoin, il reste le déblocage d'urgence… après 15 minutes d'attente. |

## 🎨 Quatre décors, vivants

Pas de photo ni de vidéo : tout est dessiné en direct avec des lettres et des signes. Passe la souris, le décor réagit. Les couleurs de l'appli suivent, en clair comme en sombre.

<p align="center">
  <img src="docs/decors.svg" alt="Les quatre décors : prairie, eau, nuages, étoiles" width="100%">
</p>

## 🚀 L'installer

1. Télécharge `Tarkyz-installation.zip` depuis la page [**Releases**](../../releases).
2. Clic droit sur le fichier, puis **Extraire tout**.
3. Double-clique sur **Installer Tarkyz** et accepte la demande de Windows.

Tarkyz s'ouvre, et tu le retrouves ensuite dans le menu Démarrer.

> [!IMPORTANT]
> Tarkyz n'est pas encore signé. Si **Contrôle intelligent des applications** (*Smart App Control*) est activé sur ton PC, Windows l'empêchera de démarrer. Le désactiver réduit la protection de ton PC : essaie plutôt Tarkyz dans une machine virtuelle en attendant.

> [!NOTE]
> Le projet est jeune et peu testé. S'il fait une bêtise, raconte-la dans les [Issues](../../issues) 🐛

## 🔐 Et mes données ?

Elles ne quittent pas ton PC. Tarkyz n'a ni compte, ni serveur, ni publicité. Ton prénom, tes réponses et ton temps d'écran sont de simples fichiers chez toi. Les protections du programme sont décrites dans [SECURITY.md](SECURITY.md).

## ✍️ Code signing policy

Tarkyz n'est pas encore signé. Une demande de signature gratuite auprès de la [SignPath Foundation](https://signpath.org) est en préparation.

- **Committers, reviewers and approvers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Privacy policy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.
- **System changes:** Tarkyz installs two Windows services, edits the hosts file to block websites, and closes the apps chosen by the user. The installer says so before it starts, and uninstalling from Windows Settings removes everything.

## 🤔 Questions fréquentes

<details>
<summary><b>Est-ce que je peux tricher ?</b></summary>
<br>

Pas facilement. En mode strict :

- changer l'heure de Windows ne raccourcit pas le blocage ;
- renommer une appli ne la cache pas ;
- supprimer la règle juste avant qu'elle commence ne marche plus : elle se verrouille une heure avant ;
- quitter Tarkyz ou arrêter son service ne suffit pas : le gardien le relance ;
- le code d'urgence demande 15 minutes d'attente, et ne se met pas de côté pour plus tard.

Il reste une sortie, et c'est voulu : c'est **ton** PC, et un administrateur peut toujours désinstaller Tarkyz (en recopiant une phrase un peu gênante). Un proxy peut aussi contourner le blocage des sites. Le but n'est pas de t'enfermer, mais de te laisser le temps de changer d'avis.
</details>

<details>
<summary><b>La limite par jour marche-t-elle pour les sites ?</b></summary>
<br>

Pas encore : le compteur suit les applis. Une fois la limite atteinte, les sites de la règle se bloquent quand même.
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

L'appli n'a aucun pouvoir : elle ne fait que *demander*. C'est le service qui décide, et il refuse de lever une règle stricte. C'est ce qui rend le verrou sérieux.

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

- [ ] Limite de temps par site
- [ ] Écran de respiration à la place d'une fermeture sèche
- [ ] Jardin qui grandit à chaque focus
- [ ] Décor qui suit l'heure de la journée
- [ ] Application signée

---

<p align="center">
  <sub>Fait avec des <code>/</code>, des <code>|</code> et des <code>\</code> 🌾 · Licence dans <a href="LICENSE">LICENSE</a></sub>
</p>
