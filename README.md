<img src="assets/Sliver%20logo.png" width="72" alt="">

# Sliver

Keeps your app windows in place on Windows. Each screen is split into spots, each spot holds a stack of apps, and a thin strip of tabs beside it switches between them.

- Drag the line between two apps to change their sizes. It snaps to quarters, thirds and halves.
- Drag an app to a side for a half, to a corner for a quarter, or onto another app to make them tabs.
- One key for full screen and back, next size, swap places, or letting go of every window.
- Save layouts, and switch between them with a key or a Stream Deck.
- Can switch layouts by itself while a game is open, and back when it closes.

Windows 10 or 11. One small file, nothing to install, no account, nothing sent anywhere.

## Get it

Download `Sliver.new.exe` from the newest [release](../../releases/latest).

- **New computer:** put it in a folder of its own and double-click it.
- **Already have Sliver:** put it in the same folder as `Sliver.exe` and double-click it. It takes the old one's place and keeps your settings. The old one goes to `_archive`.

Sliver 3.3 and later also picks up a `Sliver.new.exe` in its folder without the double-click.

Click the icon by the clock for the settings.

## Build it

Double-click `build.cmd`. It uses the compiler that comes with Windows. `build.cmd install` also puts the result in `Developer\Tools\Sliver` in your user folder, or in the folder named by `SLIVER_DIR`.

How it works: [docs/how-it-works.md](docs/how-it-works.md). What changed: [CHANGELOG.md](CHANGELOG.md). Rules for coding agents: [AGENTS.md](AGENTS.md).

## License

[MIT](LICENSE)
