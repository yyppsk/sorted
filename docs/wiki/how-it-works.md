# How it works

Sorted is one program, and nothing of it keeps running after you close it. It asks winget what's new, sorts the answer, and tells winget to install what you ticked.

```
MainWindow  ──  Session  ──  WingetEngine  ──  winget (your own rights)
 what you see    what it does      │
                 and remembers     └─  Helper  ──  winget (admin rights)
```

## Which file does what

| File in `src` | What it does |
|---|---|
| `Program.cs` | Starts the app, or the helper. Keeps it to one window |
| `Session.cs` | Everything the window shows and what its buttons do. No window code, so tests can drive it |
| `MainWindow.xaml`, `MainWindow.cs` | The window, its themes and its title bar |
| `Parts.cs`, `Motion.cs`, `Sounds.cs` | Parts made for this window: folding groups, animation and click sounds |
| `WingetEngine.cs` | Asks winget for updates and runs them |
| `WingetText.cs` | Reads winget's text output and exit codes |
| `Rules.cs`, `rules.txt` | Decide which group an app belongs in |
| `Downloads.cs` | Follows winget's downloads: how far, how fast, and whether one stalled |
| `Helper.cs` | The part that runs as admin |
| `Daily.cs` | Looks once a day, for those who want it |
| `Notice.cs` | Windows notifications |
| `Quiet.cs` | Sets up, starts and removes the helper that asks for permission only once |
| `AccountParts.cs` | Adds the parts of an app that belong to your account, when its installer couldn't |
| `Guarded.cs` | Checks that only administrators can change an app, before it is updated without asking |
| `Releases.cs`, `Updater.cs` | Find out whether there is a newer Sorted, and install it |
| `Store.cs` | Settings, skipped apps and history |
| `Icons.cs`, `Native.cs`, `Model.cs` | App icons, calls to Windows, and the shared types |

## Finding updates

winget can be asked in two ways, and they don't always agree. Sorted asks both: its programming interface, which knows exact versions and where apps are installed, and the `winget upgrade` command, which leaves out what winget wouldn't update itself.

- An app that only the interface knows goes under **Version unclear**.
- If the two contradict each other, Sorted asks a second time. If they still do, it says it couldn't check.
- "Everything is up to date" needs both to agree. Half an answer never shows a green check.

The text is read by its layout and never by its words, because winget speaks the user's language.

## Sorting

`Rules.cs` goes through these in order, and the first match wins:

1. The version is unknown or rough, or winget's own list leaves it out: **Version unclear**
2. A line under `[always]` in `rules.txt`: **Check before updating**
3. The app is open: **Check before updating**
4. The first version number goes up, unless it's a year: **Check before updating**
5. A line under `[feature]`, and the first two version numbers changed: **Check before updating**
6. Anything else: **Routine**

## Updating

Apps update one at a time, and those that need admin rights go first. Just before each one, Sorted checks again whether the app is open, and if so leaves it for last. Then it runs:

```
winget upgrade --id <exact id> --exact --source winget --silent --include-unknown --accept-package-agreements --accept-source-agreements --disable-interactivity
```

winget's file checks stay on.

### Going back a version

winget has no command for this. `upgrade` only goes up, and so does `install`, unless it gets `--force`. So Sorted runs:

```
winget install --id <exact id> --version <exact version> --exact --source winget --silent --force --scope <machine or user> --accept-package-agreements --accept-source-agreements --disable-interactivity
```

- With `--force`, winget doesn't look at the copy you have. Without the scope, an older version could land beside the newer one. Sorted leaves the scope out only when the older installer doesn't say which one it's for.
- `--force` doesn't turn off winget's file checks.
- Nothing is uninstalled first. If the installer refuses, you still have the app.
- An installer can report success and change nothing, so Sorted asks winget for the version again at the end.

## The admin helper

The window never runs as admin. When a run has apps that need admin rights, Sorted starts a second copy of itself with `--helper`, and Windows asks you once. The two talk over a private pipe until the run ends.

- The helper takes two kinds of request: `upgrade <id>`, and `back <scope> <id> <version>`. During a download it also listens for `skip`. It refuses anything else.
- It checks the ID and the version itself. Neither can start with a dash, so they can't pass as an option.
- It builds the winget command itself, and only uses the winget in Windows' protected folder.
- The pipe has a random name, refuses network connections, and only lets in you and administrators.
- Each side checks that the other really is the process it expects.
- It ends when the window closes the pipe.

Apps installed just for you never go through the helper.

### Asking only once

With **Ask for permission only once**, a scheduled task starts the helper instead of a prompt. It has no schedule. Any program the user runs could start the task, so the helper is built to be useless for anything else:

- It runs as Windows' system account, not as the user. The user's settings, environment variables and temporary folder could all be used to trick a program that has the user's name and admin rights. The system account has its own, out of reach.
- Its copy of Sorted is in `C:\Program Files\Sorted Helper`, with its temporary files. Only administrators can change them.
- The task gets one thing from outside, the pipe's name. The helper refuses anything that doesn't look exactly like one, and extra words never open the window.
- An update may start the app's old uninstaller. `Guarded.cs` therefore checks that only administrators can change the uninstaller, and the app's folder if Windows knows it. Many apps never say where they are. Then only the uninstaller is checked, which is a gap for the few that start other files of their own when they are removed. The window checks before a run, to ask in time, and the helper checks again, because other programs can skip the window.
- It refuses `back`. An older version can have a security hole that was fixed since, and another program could ask for exactly that one. Going back always shows the prompt.
- It takes one request that the other helper doesn't, `remove`. Giving rights up is harmless, so that needs no permission.
- The other side of the pipe can see who the helper is, but can't act as it.
- Before each update the helper looks whether the setting is still on. With nothing to do for four hours, it stops.

One thing is left: Sorted isn't signed yet. When the user turns this on, the helper becomes a copy of the `Sorted.exe` on disk, so a program that had already replaced that file would be let in. The normal prompt has the same weakness, but only for one run.

The helper stays the same when Sorted is updated, because replacing it would need permission again. Both sides start with `sorted 1`. For something small and new, the window asks first, such as `can skip`: an older helper answers that with `exit -1`, like anything it doesn't know, and the window then does without. If a new Sorted needs a different helper, that number has to change, and Sorted then goes back to the prompt until the user turns the setting off and on. `remove` has to keep working in every version, whatever the number, or old helpers could never be taken away.

### Parts that belong to your account

Some apps have a small package that Windows keeps for each account, such as an entry in the Share menu. An installer can only add it for the account it runs as, and with the helper above that isn't yours. The new package is then in the app's folder, but your account still has the old one.

`AccountParts.cs` finishes that from the window, which has your rights and no more. The helper has no part in it.

- It notes which of these packages you have before an app updates, and looks again afterwards.
- It only adds one you already had, from the same folder, name and publisher, and only if this update brought a newer one or took the old one away.
- Windows checks the publisher's signature. If the old one is in use, Windows waits until it isn't.
- If it doesn't work, the app still counts as updated, because it is.

## A newer Sorted

When Sorted checks for updates, it also asks GitHub for the list of Sorted releases, at most once an hour. The request holds nothing about you, your PC or your apps. It runs on the side: it never delays the list, and if there's no answer, nothing is said.

- A release counts when it is published, has a proper version number and comes with an installer. A full release marked as a pre-release on GitHub is treated as taken back.
- Nothing is downloaded until the user presses **Update now**. The addresses are put together from the version number, never taken from the answer.
- The installer has to match the SHA-256 that GitHub lists for it. It then waits for Sorted to close, installs with the user's own rights, and opens Sorted again.
- Sorted never closes for this while apps are updating.
- A copy from the zip, or a release without a fingerprint, only gets the release's page.

## Building

The installer is `installer/Sorted.iss`, made with Inno Setup. It refuses to run while Sorted is open, because an update may be running. `installer/test.ps1` installs, updates and removes it for real, and `installer/test-helper.ps1` updates a real app through the helper that asks only once, and `installer/test-back.ps1` takes real apps back a version. That one is for GitHub's throwaway PCs.

`build.ps1` uses the C# compiler in `C:\Windows\Microsoft.NET`. The window's layout is a file inside the program and is read when it starts, so a mistake in it shows up in the tests, not in the compiler.

`lib\Microsoft.Management.Deployment.winmd` describes winget's interface. It has no code in it.
