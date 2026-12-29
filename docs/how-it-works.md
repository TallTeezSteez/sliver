# How Sliver works

**Files next to `Sliver.exe`**

| File | What it is |
|---|---|
| `Sliver.ini` | Settings, and the apps when no layout is in use |
| `Sliver.log` | Starts with the version, updates, games opening and closing, errors |
| `Sliver.new.exe` | A new version waiting to be swapped in |
| `Sliver.download` | A new version while it's being downloaded |
| `Layouts\<name>.ini` | A layout. `current.txt` names the one in use, `Defaults\` holds what Reset goes back to |
| `Layouts\<name>.exe` | Sets up that layout: opens its apps, tells Sliver, tells OBS |
| `Layouts\Show <app>.exe` | Brings up one app |
| `Panels.png`, `Panels sign.png` | Shown behind an open game so the desktop doesn't show |
| `Cue Card.txt` | Lines for the cue card |

**A layout file.** Each `[monitor]` is a spot: `screen` (auto, main, left, top...), `zone` (left, top, width, height in percent), `side` (where the tabs are) and `exact = yes` for a quarter dropped by hand. Under it, each `[workspace]` is a group of apps: `app: Name = program name(s) | shortcut | color | off`.

**Parts of `Sliver.cs`**

- `Updater`: swaps in `Sliver.new.exe`. Windows allows renaming a running program. It waits for a game, a drag, an open settings window or freed windows. An arrangement made by hand is handed over in `Sliver.resume.txt`.
- `Online`: 20 seconds after the start and then every hour it asks `releases/latest`. GitHub answers with the address of the newest release, which ends in its version. If that's newer, it downloads `Sliver.new.exe`, checks that all of it arrived and that it is that version, and leaves the rest to `Updater`. `update by itself = no` in `Sliver.ini` turns the hourly look off.
- `Settings`, `Stack`, `Space`, `AppDef`: a layout, its spots, their groups, their apps. `Stack.Room` is where a spot ends up once empty neighbors are filled in. `Stack.Exact` keeps a quarter a quarter.
- `Manager`: the tray icon, shortcuts, watching for windows that open, move or come to the front, and putting them back. An app that keeps fighting is left alone after 3 tries.
- `Tiles`, `Landing`: the lines between spots, and what a drop would do.
- `Grip`: a line. Invisible until the mouse is near. Sliver looks 50 times a second when it is, and lifts the line in front of whatever covers it.
- `Strip`: the tabs. Kept in front of the apps because Windows' invisible resize edge would cover half of it.

**Fixed shortcuts for a Stream Deck:** Ctrl+Alt+Shift with F (full screen), S (next size), X (swap), P (free), K (keep this arrangement), R (reset). The ones in settings can be changed without breaking these.

**Worth knowing**

- Shortcuts are off while a full-screen game is in front.
- Windows' own Store apps (Calculator, Settings) share one program name, so they can't be added.
- The ChatGPT app's program can be called "codex". Steam's window belongs to "steamwebhelper".
- Another window manager, such as GlazeWM, will fight Sliver over the same windows.
