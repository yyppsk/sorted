# Troubleshooting

## Sorted couldn't check for updates

| Message | What to do |
|---|---|
| You seem to be offline | Connect to the internet, then press **Try again** |
| winget is missing | Install **App Installer** from the Microsoft Store |
| winget didn't answer, gave only part of an answer, or gave two different answers | Wait a moment and try again. If it keeps happening, run `winget upgrade` in a terminal. If that fails too, the problem is in winget |

Sorted never shows a green check when it isn't sure, so you may see one of these where another tool would say that all is well.

## An app wasn't updated

| Message | What it means, and what to do |
|---|---|
| It was open | Close the app, then try again. Some keep running beside the clock on the taskbar |
| Windows didn't get permission | Someone chose **No**, or closed the prompt. Try again and choose **Yes** |
| The download stalled | Its server sent nothing for 10 minutes, so Sorted went on with the next app. Nothing was installed. Try again later |
| Download failed, or no internet connection | Try again. A company network may block the download |
| Blocked: the download didn't match | The file wasn't what winget expected, so it wasn't installed. The app's maker often changed the file before winget's catalogue caught up. Try again in a day or two |
| winget couldn't find it | The update was withdrawn. Check again |
| Its installer couldn't go back, or won't replace a newer version | This app can't go back while the newer version is installed. To go back anyway, uninstall it and get the older one from its website |
| It's still on a version | Its installer said it was done, but the newer version is still there. Restart the app and look at its version |
| No installer fits this install | winget has the older version, but not for the way this app was installed |
| No update fits this install | winget has no installer for the way this app was installed. Update it from its own website |
| Another install is running | Wait for it, or for Windows Update, then try again |
| Restart your PC first | An earlier install needs a restart |
| Not enough disk space | Free some space, then try again |
| Doesn't support this PC | The new version doesn't run on your Windows or processor |
| Blocked by your organization | Ask whoever manages the PC |
| Its installer failed (0x…) | The app's own installer gave up. Look the code up with `winget error`, or update from the app's website |

## Other questions

**It stays on "Connecting" for a while.** The app's server is slow to answer. Sorted keeps trying for 10 minutes, then goes on with the next app.

**An app shows up again right after I updated it.** Its installer may not have told Windows the new version. Restart the app, then your PC. If it stays, skip that version. Apps that never say which version they are only come back when there's a newer one.

**An app I have isn't in the list.** Sorted only shows apps that have an update in winget's own catalogue. It leaves out Microsoft Store apps, apps you've pinned, and apps you're skipping.

**Sorted didn't notice that an app was open.** It can only tell when Windows recorded where the app is installed.

**Sorted keeps waiting for an app I closed.** Part of it is still running. Look beside the clock on the taskbar, or press **Don't wait**.

**The window is blank or looks wrong.** Close Sorted, and rename `%LOCALAPPDATA%\Sorted` so it starts fresh. If that helps, please report it.

## Report it

[Open an issue](https://github.com/yyppsk/sorted/issues/new/choose) with your Sorted version (at the bottom of **Settings**), your Windows version, and what `winget --version` says. Add the update summary if an update failed. It lists the apps in that run, so remove any you'd rather not share. You need a free GitHub account.

Found a security problem? Please [report it privately](https://github.com/yyppsk/sorted/security/advisories/new) instead.
