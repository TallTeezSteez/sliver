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

<!-- app-team:begin -->
## App team
This app uses the shared app team (repo app-team). This app's own rules win over the team's files, except on the owner's firm rules for all his apps: one family look, every feature free forever, nothing private in the code, and what waits for his go. An older rule here that says otherwise? Follow the firm rule and tell the Lead, who gets the old line fixed.
- "The owner" is the person this app belongs to. In the thread they talk to, you're the Lead: follow `.team/lead.md`. With a job card, you're a helper: follow `.team/rules.md` and the role it names, and skip the Lead's files.
- **All of this app's rules count for both Claude and Codex.** If `CLAUDE.md` holds more than a line that points here, those are rules too. Codex: read it, and when it's long, search it for the parts your job touches. New rules go in this file.
- **Team scripts** run as `.team/run.cmd X.py`, in PowerShell or Git Bash. It finds a Python even when `python` isn't there.
- **Start by getting the latest,** work on a branch, and push before you stop. The owner works from several computers.
- **Every agent keeps the board true.** New thread: read it with `.team/run.cmd board.py`. Before starting, find or create its issue and `--take "Job (#12)"`. Pick one up from another chat: `--take` with `--from`. Changed or stopping: `--update`. Finished: `--done`, in the same turn. Helpers only use `--note`. The exact lines are in `.team/board.md`. Only `docs/milestones.md` may also track goals. Follow `.team/showcase.md` for visible changes, proven milestones and screenshots.
- **One repo per app.** The board, directions and job issues are in this app's own repo, and that can be public: nothing private on them, no open security hole, nothing about money. The business page and server plan go in the owner's own notes, never on GitHub.
- **He never waits for tests.** A change goes to a preview link he can try within minutes, then you start his next job. Full checks run later, in one batch, before the main version: `.team/previews.md`.
- **Stop and ask first:** database changes, deleting data, sign-in, payments, who can see what, anything public, anything that costs money.
- **The owner's newest direction wins** over older docs, screens and your own memory. Before you change how something looks or works, run `.team/run.cmd directions.py WORD`. A new one? The Lead writes it there in the same turn (`.team/directions.md`).
- **One family look for every app:** `.team/family-look.md`. No fonts, text sizes or colors written by hand.
- **No personal info or keys** in code, commits, pull requests or sample data. Write "the owner", never a name.
- **Use the team's skills.** They are our set ways of doing a job, the same for Claude and Codex: a wish or change `brief`, a new app idea `team-idea-check`, building a new app `team-new-app`, one feature from screen to data `team-feature`, a bug `team-fix`, going public `team-launch`, servers and costs `team-scale`, a check or a messy app `team-review`, junk files `team-cleanup`. No skill button? Read `.agents/skills/<name>/SKILL.md`. Where a general add-on skill covers the same thing, like brainstorming, planning, branches or reviews, the team's way wins.
- No favourites between Claude and Codex. The Lead picks with `.team/lead.md`, `.team/models.md` and `.team/scoreboard.md`, and hands work over with `.team/handoff.md`.
- Plain words to app words: search `.team/word-book.md` and `.team/my-words.md`.
- Don't edit the team's files here. Change them in the app-team repo, then run its installer. `.team/my-words.md`, `.team/scoreboard.md` and `.team/app.json` are the exceptions.
<!-- app-team:end -->
