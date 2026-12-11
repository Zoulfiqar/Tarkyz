<p align="center">
  <img src="docs/banniere.svg" alt="Tarkyz, le calme verrouillé" width="100%">
</p>

<p align="center">
  <b>Tu voulais juste regarder une vidéo. Trois heures plus tard, tu es encore là.</b><br>
  Tarkyz ferme la porte aux distractions et te laisse avec un peu d'herbe qui ondule. 🌿
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20et%2011-3f6b35?style=flat-square" alt="Windows 10 et 11">
  <img src="https://img.shields.io/badge/.NET-8-5f9a4c?style=flat-square" alt=".NET 8">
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

Elles ne quittent pas ton PC. Tarkyz n'a ni compte, ni serveur, ni publicité. Ton prénom, tes réponses et ton temps d'écran sont de simples fichiers chez toi.

## 🤔 Questions fréquentes

<details>
<summary><b>Est-ce que je peux tricher ?</b></summary>
<br>

Oui, si tu es vraiment décidé : c'est ton PC, et un administrateur peut toujours tout désinstaller. Le but n'est pas de t'enfermer, mais de te laisser le temps de changer d'avis. Un VPN ou le DNS sécurisé d'un navigateur peut aussi contourner le blocage des sites.
</details>

<details>
<summary><b>La limite par jour marche-t-elle pour les sites ?</b></summary>
<br>

Pas encore : le compteur suit les applis. Une fois la limite atteinte, les sites de la règle se bloquent quand même.
</details>

<details>
<summary><b>Comment le désinstaller ?</b></summary>
<br>

Dans PowerShell ouvert en administrateur, depuis le dossier extrait :

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\uninstall.ps1
```

Tous les blocages sont levés proprement.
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
</details>

<details>
<summary><b>Le compiler soi-même</b></summary>
<br>

Il faut Windows et le [SDK .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0). Dans PowerShell ouvert en administrateur :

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
