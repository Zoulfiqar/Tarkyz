<p align="center">
  <img src="docs/banniere.png" alt="Tarkyz, le calme verrouillé" width="100%">
</p>

<p align="center">
  <b>Tu voulais juste regarder une vidéo, ou lire deux ou trois tweets. Trois heures plus tard, tu es encore dessus.</b>
</p>

<p align="center">
  <a href="https://github.com/Zoulfiqar/Tarkyz/actions/workflows/build.yml"><img src="https://github.com/Zoulfiqar/Tarkyz/actions/workflows/build.yml/badge.svg" alt="Compilation et tests"></a>
  <img src="https://img.shields.io/badge/Windows-10%20et%2011-3f6b35?style=flat-square" alt="Windows 10 et 11">
  <img src="https://img.shields.io/badge/prix-gratuit-d9a03f?style=flat-square" alt="Gratuit">
  <img src="https://img.shields.io/badge/donn%C3%A9es-sur%20ton%20PC-123a47?style=flat-square" alt="Tes données restent sur ton PC">
</p>

<p align="center">
  <b>Français</b> · <a href="README.en.md">English</a>
</p>

---

On ouvre une vidéo comme on pousse une porte, sans y penser. Derrière, il y en a une autre, puis une autre encore, et la soirée s'en va par là.

Tarkyz referme ces portes. C'est un bloqueur d'applis et de sites pour Windows, gratuit et libre. Il ne te fait pas la morale : il met un peu de distance entre l'envie et le clic, juste assez pour que tu choisisses vraiment.

## Ce qu'il fait

- Il **bloque** les applis et les sites que tu choisis, toujours ou à certaines heures.
- Il **dose** quand interdire serait trop : trente minutes de Discord par jour, pas une de plus.
- Il **tient bon** quand tu craques. En mode strict, ni l'horloge de Windows ni une appli renommée ne le trompent.
- Il **t'accompagne** avec un Pomodoro, un objectif positif comme « une heure de lecture », et le bilan de ta semaine.

Le reste, et il y en a, est dans [le guide](docs/guide.md).

## Un décor qui pousse avec toi

Pas de photo, pas de vidéo : une prairie, de l'eau, des nuages ou un ciel étoilé, dessinés en direct avec des lettres et des signes. L'herbe grandit avec les jours que tu tiens, des fleurs viennent au bout d'une semaine, et chaque focus terminé y laisse quelque chose : une grande fleur, un canard, un oiseau, une étoile.

<p align="center">
  <img src="docs/decors.svg" alt="Les quatre décors : prairie, eau, nuages, étoiles" width="100%">
</p>

Avec l'extension pour Edge, Chrome ou Firefox, un site bloqué n'affiche plus une erreur, mais ce même décor, avec le temps qu'il reste.

<p align="center">
  <img src="docs/extension-grass-dark.png" alt="Instagram bloqué, dans la prairie de nuit" width="49%">
  <img src="docs/extension-water-light.png" alt="YouTube bloqué, sur l'eau" width="49%">
  <img src="docs/extension-clouds-light.png" alt="YouTube bloqué, dans les nuages" width="49%">
  <img src="docs/extension-stars-dark.png" alt="YouTube bloqué, sous les étoiles" width="49%">
</p>

## Installer Tarkyz

1. Télécharge `Tarkyz-installation.exe` sur la page [Releases](../../releases).
2. Double-clique dessus et accepte la demande de Windows.
3. Lis ce que Tarkyz va faire, puis **Suivant**.

Tarkyz s'ouvre, et tu le retrouves ensuite dans le menu Démarrer. Pour ajouter l'extension à ton navigateur, [c'est par ici](docs/guide.md#ajouter-lextension-à-ton-navigateur).

> [!IMPORTANT]
> Tarkyz n'est pas encore signé. Si le **Contrôle intelligent des applications** (*Smart App Control*) est activé sur ton PC, Windows l'empêchera de démarrer. La plupart des PC ne l'ont pas : tu le vérifies dans **Sécurité Windows → Contrôle des applications et du navigateur**. Le désactiver reste ton choix, mais sache qu'il protège contre les virus et que, sur certaines versions de Windows, on ne peut le réactiver qu'en réinstallant Windows. Sinon, patience : une version signée est prévue.

## Tes données

Elles restent sur ton PC. Il n'y a ni compte, ni serveur, ni publicité. Tarkyz ne sort sur Internet que si tu lui demandes de chercher une mise à jour sur GitHub. Pour savoir comment il se protège, et te protège, lis [la page sécurité](SECURITY.md).

## Ce qui va pousser

- un écran de respiration avant d'ouvrir un site tentant ;
- le blocage des Shorts et des Reels sans bloquer tout YouTube ou Instagram ;
- une application signée.

Ce qui a déjà fleuri est dans le [journal des versions](CHANGELOG.md). Une idée, un bug ? Les [Issues](../../issues) sont ouvertes, et [voici comment participer](CONTRIBUTING.md).

## Code signing policy

Tarkyz is not signed yet.

- **Committers and reviewers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Approvers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Privacy policy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.
- **System changes:** Tarkyz installs two Windows services, edits the hosts file to block websites, closes the apps chosen by the user, starts with the Windows session, and lets the optional Tarkyz extension for Edge, Chrome and Firefox ask it which websites are blocked. The installer says so before it starts, and uninstalling from Windows Settings removes everything.

---

<p align="center">
  <sub>Le temps perdu ne se rattrape pas. Celui qu'on garde, on en fait ce qu'on veut.</sub><br>
  <sub>Fait avec des <code>/</code>, des <code>|</code> et des <code>\</code> · <a href="LICENSE">licence MIT</a></sub>
</p>
