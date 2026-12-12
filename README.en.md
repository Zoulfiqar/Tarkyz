<p align="center">
  <img src="docs/banniere.png" alt="Tarkyz, calm under lock and key" width="100%">
</p>

<p align="center">
  <b>You only meant to watch one video. Three hours later, you are still there.</b><br>
  Tarkyz locks distractions away and gives you your time back. With a meadow on top. 🌿
</p>

<p align="center">
  <a href="README.md">Français</a> · <b>English</b>
</p>

---

Tarkyz is a free, open source app and website blocker for Windows 10 and 11. It speaks English and French.

## 🌱 Features

| | |
|---|---|
| 🚪 **Blocks apps and websites** | They no longer open. If an app is already open, you get one minute to save your work. |
| ⏳ **Daily limits** | "30 minutes of Discord a day", and not one more. Websites too, with the browser extension. The counter resets at midnight. |
| 🌿 **A page instead of an error** | With the optional extension for Edge, Chrome and Firefox (installed in `C:\Program Files\Tarkyz\Extension`, load it as an unpacked extension), a blocked site shows your scene and the time left. |
| 📝 **Allowlist** | The other way round: every site is blocked but the ones you pick. For an exam, or all the time with the « always » schedule. It needs the extension, and other browsers are closed meanwhile. |
| 🗓️ **Schedules** | Each rule has its own days and hours. |
| 🍅 **Pomodoro** | Distractions are blocked during focus and come back for the break. Full screen shows nothing but the timer, and each finished focus leaves a tree, a duck, a bird or a golden star in your scene. |
| ★ **Positive goal** | Not just less screen: "1 h of reading a day", with a bar that fills up. |
| ◔ **By the clock** | A small counter above the Windows clock, if you want it. |
| 📊 **Weekly report** | Screen time day by day, focus sessions, and your streak of days held: ✿ 6 days with no emergency unlock and no limit passed. The meadow grows with it, and blooms from day 7. Stored on your PC only. |
| 🇬🇧 **English and French** | Tarkyz follows the language of Windows. One click in ⚙ settings switches between English and French. |
| ⬆️ **One-click updates** | Checked only when you ask, or once a day if you turn it on. Downloads are verified before they are installed. |
| 🔒 **Strict mode** | An active rule cannot be removed on impulse. For real emergencies, there is a way out, after a 15-minute wait, and a sentence to copy out by hand if you choose. |
| 🎨 **Four living scenes** | Grass, water, clouds and stars, drawn live with nothing but text characters. Or let them follow the time of day. |

## 🌿 A page instead of an error

With the browser extension, a blocked site shows which rule blocks it, how long is left, and your goal, in your own scene.

<table>
  <tr>
    <td><img src="docs/extension-grass-dark.png" alt="Instagram blocked, in the meadow at night"></td>
    <td><img src="docs/extension-clouds-light.png" alt="YouTube blocked, in the clouds"></td>
  </tr>
  <tr>
    <td><img src="docs/extension-water-light.png" alt="YouTube blocked, on the water"></td>
    <td><img src="docs/extension-stars-dark.png" alt="YouTube blocked, under the stars"></td>
  </tr>
</table>

## 🚀 Install

1. Download `Tarkyz-installation.exe` from [**Releases**](../../releases).
2. Double-click it and accept the Windows prompt.
3. Read what Tarkyz will do, then **Next**.

For 0.4 and earlier, use `Tarkyz-installation.zip`: right-click, **Extract all**, then double-click **Installer Tarkyz**.

To uninstall: **Settings → Apps → Tarkyz → Uninstall**.

> [!IMPORTANT]
> Tarkyz is not signed yet. If **Smart App Control** is on, Windows will not let it start. Turning it off lowers the protection of your whole PC: we suggest trying Tarkyz in a virtual machine until it is signed.

## 🏗️ How it works

The app runs without privileges: it only *asks*. A Windows service *decides*, after validating every request. A second service restarts the first one if it stops. Details and threat model in [SECURITY.md](SECURITY.md) (French).

| Project | Role |
|---|---|
| `Tarkyz.Core` | Rules, schedules, strict mode, blocking |
| `Tarkyz.Service` | The Windows service that enforces the rules |
| `Tarkyz.Watchdog` | The service that keeps it running |
| `Tarkyz.UI` | The app (WPF) |

Every push is built on GitHub, unit-tested, then installed, tried out and uninstalled on a clean Windows machine. Releases come straight out of [that workflow](.github/workflows/build.yml), and ship with their SHA-256.

## ✍️ Code signing policy

Tarkyz is not signed yet. We are applying for free code signing by [SignPath.io](https://about.signpath.io), with a certificate by the [SignPath Foundation](https://signpath.org).

- **Committers and reviewers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Approvers:** [Zoulfiqar](https://github.com/Zoulfiqar)
- **Privacy policy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.
- **System changes:** Tarkyz installs two Windows services, edits the hosts file to block websites, closes the apps chosen by the user, starts with the Windows session, and lets the optional Tarkyz extension for Edge, Chrome and Firefox ask it which websites are blocked. The installer says so before it starts, and uninstalling from Windows Settings removes everything.

## Licence

[MIT](LICENSE)
