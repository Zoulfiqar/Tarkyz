# The Tarkyz guide

[← Back to the home page](../README.en.md) · [Français](guide.md)

Everything the README leaves out, gathered here for anyone who wants the full picture.

## What Tarkyz can do

**Block apps and websites.** You pick them, and they no longer open. If an app is already open when the rule starts, you get one minute to save your work before it closes.

**Shut the door on adult sites.** Tick one box in the rule, and more than 800,000 sites close in the browser that has the extension. Without it, the hundred best known stay closed everywhere. The list lives on your PC, inside the extension: no address is sent anywhere to be checked. A brand new site can still slip through, and pictures in a search engine or on social media aren't filtered.

**Block without telling the whole room.** Tick "add discreetly" and the site closes like any other, but its name is no longer shown: the rule says "•••", and the block page simply says "This site is blocked". Adult sites are always treated this way. While editing the rule, hover over "•••" to see the name again.

**Ration instead of forbid.** "30 minutes of Discord a day", and not one more. Websites count too, with the browser extension. The counter resets at midnight.

**Start from a ready-made rule.** "Study time", "Social-free morning", "One hour of games"… When you create a rule, one click fills everything in. Change what you like, then save.

**Follow your rhythm.** Each rule has its own days and hours: evenings, mornings, weekdays. A range like 22:00 to 06:00 goes past midnight, and the « always » button keeps a rule on day and night.

**The allowlist.** The other way round: everything is closed except the sites you choose, like Moodle or Wikipedia. Handy for an exam, or for good. It needs the extension, and browsers without it are closed meanwhile. To keep private browsing, tick "Allow in private browsing" in the extension's settings: otherwise that browser is closed too, so a private window can't slip around the allowlist.

**Pomodoro.** Four rhythms, or your own. Distractions switch off during focus and come back for the break. The full screen button leaves nothing but the timer, big, over your scene. In the options you can set a goal for the day, say 6 hours of focus: the bar creeps forward minute by minute while you work. The keyboard is enough: space to start or pause, F for full screen, Escape to close.

**A positive goal.** Not just less screen, but more of what matters: "an hour of reading a day". You choose the apps that count, or your focus sessions, and a bar fills up in the left column.

**The weekly report.** Screen time day by day, your hours of focus, the attempts avoided if you have the extension, and your streak of days held. The streak also shows on the block page, right when it helps most. A day is held when you used the PC with no emergency unlock and without going over your screen time limit. A day without the PC breaks nothing.

**See when the urge comes back.** Click the extension's icon: it tells you how many times you tried to open a blocked site in the last 7 days, which ones, and around what time. These details stay in your browser, and discreet sites have no name there. Tarkyz only receives how many attempts there were, for the weekly report.

**Strict mode.** A strict, active rule can't be deleted on a whim. It even locks an hour before it starts. For a real emergency there is a way out, but it takes a fifteen-minute wait, then a code, or, if you prefer, a rather unflattering sentence to copy out by hand. The rule then comes back by itself when the current block is over, 24 hours later at most. You can also turn it back on sooner.

**Sounds, if you like.** A soft soundscape that follows your scene (wind, water, rain, a night by the pond), during focus or while Tarkyz is on screen, and a bell when a focus ends. It's all in ⚙ settings, and nothing plays until you ask.

**A small counter by the clock.** During a Pomodoro or a block, if you turn it on in the settings.

**Two languages.** Tarkyz follows the language of Windows, and switches between English and French with one click in the settings.

**Updates.** A new version? Tarkyz downloads it, checks its fingerprint and installs it. Your rules stay where they are.

## A scene that lives with you

Meadow, water, clouds or stars: everything is drawn live with letters and signs, with no photo or video. The scene reacts to the mouse. Set to « time of day », it follows your day: clouds in the morning, meadow in the afternoon, water in the evening, stars at night.

It also keeps track of your efforts:

- the grass grows with your streak, and flowers appear from day seven;
- each finished focus leaves something for the week: a tall flower in the meadow, a yellow duck on the water, a bird in the clouds or a golden star in the night;
- when a block starts, a gust of wind sweeps across the meadow.

## Adding the extension to your browser

It is installed with Tarkyz, in `C:\Program Files\Tarkyz\Extension`. It isn't in any store, so you add it by hand, once.

**Edge or Chrome**

1. Open `edge://extensions` (or `chrome://extensions`).
2. Turn on **Developer mode**.
3. Click **Load unpacked** and choose the folder `C:\Program Files\Tarkyz\Extension`.

It updates itself along with Tarkyz. The browser will sometimes remind you that a developer mode extension is active: that's expected.

**Firefox**

1. Open `about:debugging#/runtime/this-firefox`.
2. Click **Load Temporary Add-on** and choose `manifest.json` in the same folder.

Firefox forgets it each time it closes, so you'll need to load it again next time.

## Questions

### Can I cheat?

You can try. In strict mode:

- changing the Windows clock doesn't shorten the block;
- renaming an app doesn't hide it;
- deleting the rule just before it starts doesn't work, since it locks an hour ahead;
- quitting Tarkyz or stopping its service isn't enough, the watchdog brings it back;
- the emergency code can't be requested "just in case" for later: it only lasts an hour.

But there is still a door, on purpose. It's your PC: an administrator can always uninstall Tarkyz, after copying out a slightly awkward sentence. A proxy can also get around website blocking. Tarkyz doesn't lock you in. It turns a two-second urge into a real decision, and that is often enough.

### Do daily limits work for websites?

Yes, with the extension. It counts the time spent on the rule's sites while they're in front of you, or while they play sound. Apps and sites share the same counter, and once the limit is reached, everything is blocked until midnight. Without the extension, only apps are counted.

### How do I uninstall it?

In **Settings → Apps**, find **Tarkyz**, then **Uninstall**. Every block is lifted cleanly, and you choose whether to keep your data.

## How it works

```mermaid
flowchart LR
    A["Tarkyz<br>the app you see"] -- asks --> B["The service<br>decides and blocks"]
    C["The watchdog"] -- "restarts it if it stops" --> B
    B --> D["Apps"]
    B --> E["Websites"]
```

The app has no power: it asks, the service decides. With a strict rule, it doesn't negotiate. That's the whole lock.

| Project | Role |
|---|---|
| `Tarkyz.Core` | Rules, schedules, strict mode, blocking |
| `Tarkyz.Service` | The Windows service that enforces the rules |
| `Tarkyz.Watchdog` | The watchdog that keeps it running |
| `Tarkyz.UI` | The app and its scenes (WPF) |
| `Tarkyz.Tests` | The tests, run by GitHub on every change |

On every change, GitHub builds Tarkyz, runs the tests, then installs it, tries it out and uninstalls it on a clean Windows machine. Releases come straight out of that pipeline, with their SHA-256.

Security details are in [SECURITY.md](../SECURITY.md) (in French).

## Building it yourself

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). In PowerShell, run as administrator:

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\install.ps1
```
