# Changelog

What changed in each release, for the people who use Sorted. The newest is first. Versions follow [Semantic Versioning](https://semver.org), and the [release guide](docs/wiki/releasing.md) says what counts as what.

## [Unreleased]

## [0.1.0-beta.8] - 2027-01-01

Open apps no longer get left out, and you can undo an update that causes trouble.

### Added

- **Open apps wait their turn.** Sorted does the rest first, then updates each open app once you close it. **Don't wait** ends the run without them.
- **Go back a version.** In **History**, open the **⋯** menu beside an app. Sorted asks first, and then skips the version you left. Databases and a few other apps can't go back.
- **What's new.** The **⋯** menu beside an update opens its release notes, when winget has a link to them.
- **Know when it's done.** The taskbar icon shows progress, and a notification tells you when a run ends or waits for an app to be closed. You only get one if you're in another window.
- **Apps with an unclear version can be updated.** They're never ticked for you.

### Changed

- An app that never says which version it is no longer comes back after each update. You see it again when there's a newer version.

## [0.1.0-beta.7] - 2026-12-27

If you use **Ask for permission only once**, turn it off and on again after this update. Then you can skip every app, and a stuck download can't hold up the rest.

### Added

- **Skip a slow download.** Sorted goes on with the next app, and the skipped one stays in your list for another time.

### Fixed

- When Sorted gave up on a stalled download, Windows went on trying in the background. It now stops too.
- With **Ask for permission only once** on, an app's own entry in the Share or right-click menu could stay on its old version. It's now updated along with the app.

## [0.1.0-beta.6] - 2026-12-27

Download progress now works for small apps as well.

### Fixed

- The percentage and speed now move during small downloads too. For files under about 10 MB they stayed at nothing until the end.
- Sorted says when it's still connecting to a server, instead of only "Downloading".
- On a very slow line, a download that was still coming in could be taken for a stalled one and given up after 10 minutes.

## [0.1.0-beta.5] - 2026-12-27

You can see how your downloads are going, and a stuck one no longer holds up the rest.

### Added

- **See how far a download is.** Each app shows its download as a percentage, and says so when it stalls. The sidebar shows the speed, and how much Sorted has downloaded for you in all.

### Fixed

- A download that stopped halfway could hold up the whole run for an hour. After 10 minutes without any data, Sorted now goes on with the next app. You can try the stalled one again from the summary. If you use **Ask for permission only once**, turn it off and on again to get this for every app: its helper stays as it was when Sorted updates.
- Sorted no longer lists itself among the apps to update, now that it is on its way into winget. It has its own **Update now**.

## [0.1.0-beta.4] - 2026-12-27

The first public release. Sorted can now tell you about updates while it's closed.

### Added

- **Check daily and notify me.** A new setting, off unless you turn it on. Once a day Windows starts Sorted without a window. It looks for updates, shows a notification if there's something new, and stops. Nothing keeps running, and nothing is installed. [More about it](docs/wiki/using.md#check-daily)

## [0.1.0-beta.3] - 2026-12-27

Betas 1 to 3 were private, so they aren't on the Releases page.

Fewer clicks. Both new features were tried for real on GitHub's test PCs, but not yet on anyone's own PC. If you have an earlier beta, install this one by hand once. From here on, Sorted can update itself.

### Added

- **Update Sorted in one click.** When a newer Sorted is out, a small panel on Home says so. **Update now** downloads it, checks it, installs it and opens Sorted again. If you use the zip, it opens the download page instead. To find out, Sorted asks GitHub when it checks for updates, at most once an hour, and sends nothing about you or your apps. You can switch that off in Settings.
- **Ask for permission only once.** A new setting, off unless you turn it on. Windows asks once, and after that Sorted updates apps without a prompt before each run, so you can step away. A few apps still ask, where updating without a prompt wouldn't be safe. [What it does and what it means](docs/wiki/using.md#ask-for-permission-only-once)

### Changed

- Settings says the same in far fewer words.
- Your PC doesn't go to sleep by itself while apps are updating. The screen still can.

## [0.1.0-beta.2] - 2026-12-27

An installer, and buttons that hold still. Installing Sorted has been tested. This version hasn't installed a real app update yet, so start with one or two small apps.

### Added

- **An installer.** It puts Sorted in your Start menu and in Windows' list of installed apps, just for you, without asking for admin rights. A newer one installs over it and keeps your settings and history. The zip is still there if you'd rather not install. [How to install](docs/wiki/install.md)

### Changed

- The receipt after a run is now called the **update summary**, and its button says **Copy summary**.
- Main buttons are a little lower, share one width when side by side, and keep their size when their text changes.

## [0.1.0-beta.1] - 2026-12-27

The first beta. It has made a few real updates on one PC, with and without admin rights. This exact version has only been run without installing anything, so start with one or two small apps.

### What it does

- Lists your winget updates in three groups: **Routine**, **Check before updating** and **Version unclear**, with a reason for each app in the last two.
- Updates the apps you tick, one after another, and asks Windows for permission at most once per run.
- Skips an app that is open when its turn comes. It never closes your apps.
- Shows live progress, then a receipt with old and new versions, what failed and why, and whether a restart is needed.
- Lets you skip one version of an app, or always skip the app.
- Keeps a history of the last 100 runs, on your PC only.
- Has light, dark and high contrast looks, animations and quiet click sounds. Animations and sounds can be switched off.

### Good to know

- The program isn't signed, so Windows SmartScreen may warn you when you open it. [What to do](docs/wiki/install.md#if-windows-warns-you)
- It needs 64-bit Windows 10 or 11 with winget.
- It hasn't been tried on Windows 11 yet.
