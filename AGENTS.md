# Sliver

A small Windows tray tool that holds app windows in place. How it works: `docs/how-it-works.md`.

## Working on it

- `src/Sliver.cs` is the tool, in one file. `src/Layouts.cs` is the small program behind each layout and app key: it looks at its own file name to know what to do.
- Pull the newest `main` first. The owner works from several computers.
- Every change: a branch, a pull request, then merge it for the owner. He doesn't go to GitHub himself.
- For a new version, bump `AssemblyVersion` in `src/Sliver.cs`, add a line to `CHANGELOG.md` and one to the list at the top of `src/Sliver.cs`.
- To put a build on the computer you're on: `build.cmd install`. Never overwrite or delete `Sliver.exe`, `Sliver.ini` or anything in `Layouts` there. Sliver swaps itself and keeps the old one in `_archive`.
- To give other computers the new version: put `Sliver.new.exe` in a release named `v<version>` (the Release workflow does it). Every Sliver from 3.5 on finds it within the hour, so a release goes to all of the owner's computers: only release what passed the tests.
- `tests/sim/run.sh` tests it in a simulated Windows on Linux. Run it for any change to where windows go. `tests/windows/updates.ps1` checks on real Windows that an old copy updates itself from GitHub. The simulated one can't show everything: the invisible resize edges around windows only exist on real Windows. Say so when something was only tested there.

## Rules

- C# 5 only and .NET Framework 4.8: the compiler that comes with Windows has to build it. No `?.`, no `$"..."`, no `nameof`, no packages.
- The source is UTF-8 without a mark at the start, so compile with `/codepage:65001`.
- On Linux, compile against Microsoft's reference files (`build.sh` gets them), never Mono's.
- Never touch a game: no injection, no hooks into it, no reading its memory. Window positions, titles and program names only. Shortcuts use `RegisterHotKey`.
- Sliver runs all day: no busy loops, and nothing that steals the focus from the app being used.
- A settings file from an older version must keep working.
- Each computer's `Sliver.ini` and layouts are its own. They are not in this repo, apart from the starter set in `setups/`.
- The only network use is `Online` in `src/Sliver.cs`: it asks GitHub for the newest release and downloads it. Nothing about the computer is sent. No other network calls. No secrets. Write "the owner", never a name, and keep PC names and personal paths out.
- Plain words in anything the owner sees.
