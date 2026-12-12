<p align="center">
  <img src="docs/banniere.png" alt="Tarkyz, calm under lock and key" width="100%">
</p>

<p align="center">
  <b>You only meant to watch one video, or read two or three tweets. Three hours later, you're still at it.</b>
</p>

<p align="center">
  <a href="https://github.com/Zoulfiqar/Tarkyz/actions/workflows/build.yml"><img src="https://github.com/Zoulfiqar/Tarkyz/actions/workflows/build.yml/badge.svg" alt="Build and tests"></a>
  <img src="https://img.shields.io/badge/Windows-10%20and%2011-3f6b35?style=flat-square" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/price-free-d9a03f?style=flat-square" alt="Free">
  <img src="https://img.shields.io/badge/data-on%20your%20PC-123a47?style=flat-square" alt="Your data stays on your PC">
</p>

<p align="center">
  <a href="README.md">Français</a> · <b>English</b>
</p>

---

You open a video the way you push a door, without thinking. Behind it there is another, then another, and the evening slips away through them.

Tarkyz closes those doors. It's a free, open source app and website blocker for Windows. It doesn't lecture you: it puts a little distance between the urge and the click, just enough for you to really choose.

## What it does

- It **blocks** the apps and websites you pick, always or at set hours.
- It **rations** when forbidding would be too much: thirty minutes of Discord a day, not one more.
- It **holds firm** when you give in. In strict mode, neither the Windows clock nor a renamed app can fool it.
- It **keeps you company** with a Pomodoro timer, a positive goal like "an hour of reading", and a weekly report.

The rest, and there is plenty, is in [the guide](docs/guide.en.md).

## A scene that grows with you

No photo, no video: a meadow, water, clouds or a starry sky, drawn live with letters and signs. The grass grows with the days you hold, flowers come after a week, and each finished focus leaves something behind: an apple tree, a duck, a bird, a star.

<p align="center">
  <img src="docs/decors.svg" alt="The four scenes: meadow, water, clouds, stars" width="100%">
</p>

With the extension for Edge, Chrome or Firefox, a blocked site no longer shows an error, but that same scene, with the time left.

<p align="center">
  <img src="docs/extension-grass-dark.png" alt="Instagram blocked, in the meadow at night" width="49%">
  <img src="docs/extension-water-light.png" alt="YouTube blocked, on the water" width="49%">
  <img src="docs/extension-clouds-light.png" alt="YouTube blocked, in the clouds" width="49%">
  <img src="docs/extension-stars-dark.png" alt="YouTube blocked, under the stars" width="49%">
</p>

## Install Tarkyz

1. Download `Tarkyz-installation.exe` from the [Releases](../../releases) page.
2. Double-click it and accept the Windows prompt.
3. Read what Tarkyz will do, then **Next**.

Tarkyz opens, and you'll find it in the Start menu afterwards. To add the extension to your browser, [see the guide](docs/guide.en.md#adding-the-extension-to-your-browser).

> [!IMPORTANT]
> Tarkyz isn't signed yet. If **Smart App Control** is on, Windows won't let it start. Most PCs don't have it on: check in **Windows Security → App & browser control**. Turning it off is your call, but it does guard against malware, and on some versions of Windows it can only be turned back on by reinstalling Windows. Otherwise, hang on: a signed version is on the way.

## Your data

It stays on your PC. No account, no server, no ads. Tarkyz only goes online when you ask it to look for an update on GitHub. To see how it protects itself, and you, read [the security page](SECURITY.md) (in French).

## What's growing next

- a breathing screen before a tempting site opens;
- blocking Shorts and Reels without blocking all of YouTube or Instagram;
- a signed app.

What has already bloomed is in the [changelog](CHANGELOG.md) (in French). An idea, a bug? The [Issues](../../issues) are open, and [here's how to contribute](CONTRIBUTING.md).

## Code signing policy

Tarkyz is not signed yet.

- **Committers and reviewers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Approvers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Privacy policy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.
- **System changes:** Tarkyz installs two Windows services, edits the hosts file to block websites, closes the apps chosen by the user, starts with the Windows session, and lets the optional Tarkyz extension for Edge, Chrome and Firefox ask it which websites are blocked. The installer says so before it starts, and uninstalling from Windows Settings removes everything.

---

<p align="center">
  <sub>Lost time never comes back. The time you keep is yours to spend.</sub><br>
  <sub>Made of <code>/</code>, <code>|</code> and <code>\</code> · <a href="LICENSE">MIT licence</a></sub>
</p>
