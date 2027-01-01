# Using Sorted

## The three groups

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="../showcase/updates-dark.png">
  <img src="../showcase/updates-light.png" alt="The Updates page, with a note beside each app that needs a look first" width="100%">
</picture>

| Group | What it means | What to do |
|---|---|---|
| **Routine** | Nothing about this update stood out | They're ticked for you. Press **Update** |
| **Check before updating** | There's a reason to look first, and Sorted tells you what it is | Read the note, then tick it if you're ready |
| **Version unclear** | winget doesn't know exactly which version you have, or leaves the update out of its own list | You may already have the new version. Tick it if you want to update anyway. Sorted never ticks these for you |

"Routine" doesn't mean "safe". No tool can promise that an update won't break something.

An app lands in **Check before updating** when:

- it holds data that a bad update could damage, such as a database
- it's open right now. Sorted updates it once you close it
- the first number of its version goes up, such as 29 to 33. Years don't count
- it's a creative tool whose new version may save projects that the old one can't open

## Update

1. Tick the apps you want. The button says how many that is, and the line beside it names any app you ticked that has a note.
2. Press **Update**. This also accepts the licence terms of those apps, so that installs don't stop to ask.
3. If Windows asks for permission, choose **Yes**. It asks at most once per run, and only when an app is installed for everyone on the PC. You can also have it [ask only once](#ask-for-permission-only-once). If you choose **No**, those apps are left alone and the others still update.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="../showcase/progress-dark.png">
  <img src="../showcase/progress-light.png" alt="Sorted updating Firefox, 72% downloaded" width="100%">
</picture>

While it runs, each app says what it's doing:

- **Getting ready:** winget is finding out what to download.
- **Connecting:** the app's server hasn't sent anything yet. Some take half a minute.
- **Downloading:** a small app can be done before you see a percentage.
- **Installing:** installers don't say how far they are, so there's no percentage here.

Taking too long? Press **Skip** beside a download to go on without that app. It stays in your list, and **Try again** is on the summary. Once an app is installing, Sorted always lets it finish.

If nothing comes in for 10 minutes, Sorted gives up on that download and goes on with the next app.

You can keep using your PC, or step away: it won't go to sleep by itself until the run is done. **Stop after this app** finishes the current install and skips the rest. If you close the window during an install, Sorted asks whether to keep going or close when the current app is done.

An app that is open when its turn comes goes to the end. When only open apps are left, Sorted waits and updates each one as soon as you close it. Press **Don't wait** to finish without them. After an hour, Sorted finishes by itself. It never closes your apps.

If you're in another window, you get a notification when Sorted needs an app closed, and when the run is done.

## The update summary

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="../showcase/summary-dark.png">
  <img src="../showcase/summary-light.png" alt="The update summary, with one app that was skipped because it was open" width="100%">
</picture>

When a run ends, you see what changed, the old and new versions, what failed and why, and whether to restart. **Try again** updates the same summary. **Copy summary** gives you the text, which helps if you report a problem.

## See what's new

Open the **⋯** menu beside an update and choose **What's new**. It opens the release notes in your browser. It's only there when winget has a link, which takes a few seconds to arrive after a check.

## Go back a version

If an update causes trouble, open **History**, then the **⋯** menu beside the app, and choose **Go back to** its old version. Sorted checks that winget still has that version, and asks before it does anything.

- **Settings and files may not survive.** What the newer version saved may not open in the older one. Keep a copy of anything you can't lose.
- Afterwards, Sorted skips the version you left, and tells you when a newer one is out. To get it back, use **Stop skipping** under **Settings**.
- Windows always asks for permission for apps that are installed for everyone, even if you chose **Ask for permission only once**.
- Only an app's latest update can be taken back, and only if Sorted did it.
- Databases and virtual machines can't go back, because an older version could damage their data. Neither can apps packaged the way Store apps are.
- Some installers refuse to replace a newer version. Sorted then says so. It never removes the app first, so you keep the one you have.

## Check daily

Sorted only looks for updates while it's open. To hear about them without opening it, turn on **Check daily and notify me** under **Settings**.

- Once a day, around 10:00, Windows starts Sorted without a window. It takes a few seconds and then stops. If your PC was off or offline, it happens once it's back.
- You get a notification only when there's something new. Click it to open Sorted. Each version is mentioned once.
- Apps you skipped and apps with an unclear version don't count.
- It only looks. It never installs anything, and it doesn't need permission.
- If nothing appears, check that notifications are on for Sorted in Windows' **Settings > System > Notifications**.

If you use the zip and move Sorted to another folder, open it once from there. Turn the setting off before you delete the folder.

## Ask for permission only once

Normally Windows asks for permission before each run that updates apps for everyone on the PC. If you'd rather press **Update** and walk away, turn on **Ask for permission only once** under **Settings**. Windows asks one last time, and from then on such runs start without a prompt.

What it means:

- Sorted puts a small helper in `C:\Program Files\Sorted Helper`, which Windows starts when Sorted needs it. It never runs by itself, and only your account can start it.
- **Other programs that you run can start it too.** All they could do is have winget update an app you already have, to the newest version winget knows. The helper can't install, remove or open anything else, and only administrators can change it.
- Some apps still ask. If Sorted sees that any program could change the app, for example because it's in a folder on another drive, updating it without asking wouldn't be safe. Windows then asks at the start of the run, as usual.
- The helper is a copy of the Sorted you have at that moment, so turn this on only if you got Sorted from its own releases page.
- Installers run in the background, where nobody can see or answer a question. If one fails that way, **Try again** asks for permission and runs it the ordinary way. If one takes more than an hour, Sorted stops waiting for it.
- A few installers ask Windows for permission themselves, whatever Sorted does.
- Installers run as Windows here, not as you. If an app has its own entry in the Share or right-click menu, Sorted updates that for your account afterwards. Anything else an installer changes only for your account, such as a new desktop shortcut, may be left out.
- When Sorted updates itself, the helper stays as it was. Turn this off and on again if the release notes say so. **Skip** isn't there for some apps until you do, if you turned this on before beta 7.

Turn it off in the same place at any time. The helper then removes itself, and so it does when you uninstall Sorted. If it can't, Windows asks for permission to remove it.

## Skip an app

Open the **⋯** menu beside it:

- **Skip this version** hides it until a newer version comes out.
- **Always skip this app** hides it for good.

**Undo** brings it straight back. Later, use **Stop skipping** under **Settings**. Apps you've pinned in winget are left out of the list too.

## Settings

| Setting | What it does |
|---|---|
| Theme | Match Windows, light or dark. High contrast in Windows always wins |
| Animations | Always off when Windows animations are off |
| Click sounds | Quiet clicks when you press something |
| Check when Sorted opens | If this is off, press **Check again** when you want to look |
| Tick routine updates for me | If this is off, nothing is ticked until you tick it |
| Check daily and notify me | Looks for updates once a day, even when Sorted is closed. [More about it](#check-daily) |
| Ask for permission only once | Windows asks once instead of before each run. [What it means](#ask-for-permission-only-once) |
| Tell me about new Sorted versions | Asks GitHub when Sorted checks for updates, at most once an hour. If this is off, Sorted never asks |

Settings, skipped apps and history are in `%LOCALAPPDATA%\Sorted`, on your PC only.
