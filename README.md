# Sliver

Sliver arranges Windows apps in saved layouts and puts a slim strip of tabs beside each stack.

- Switch between apps that share the same spot.
- Drag a window to a side or corner to fit it there.
- Drag the divider to resize two windows together.
- Switch layouts with a shortcut or a Stream Deck.

![Sliver with sample data](docs/showcase/1.jpg)

Windows 10 or 11. One small file, nothing to install, no account. It only goes online to look for a new version here on GitHub, and you can turn that off.

## Get it

<img src="assets/Sliver%20logo.png" width="72" alt="">

<img src="assets/Sliver%20logo.png" width="72" alt="">

Download `Sliver.new.exe` from the newest [release](../../releases/latest).

- **New computer:** put it in a folder of its own and double-click it.
- **Already have Sliver:** put it in the same folder as `Sliver.exe` and double-click it. It takes the old one's place and keeps your settings. The old one goes to `_archive`.

From 3.5 on that's the last time: Sliver looks for new versions every hour and switches to them when you're not in a game. The switch and a **Check for updates** button are in the settings, under **General**.

Click the icon by the clock for the settings.

## Build it

Double-click `build.cmd`. It uses the compiler that comes with Windows. `build.cmd install` also puts the result in `Developer\Tools\Sliver` in your user folder, or in the folder named by `SLIVER_DIR`.

How it works: [docs/how-it-works.md](docs/how-it-works.md). What changed: [CHANGELOG.md](CHANGELOG.md). Rules for coding agents: [AGENTS.md](AGENTS.md).

## License

[MIT](LICENSE)
