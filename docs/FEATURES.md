# Sorted feature plan

A small Windows app that shows your winget updates, tells you which ones need attention, and installs the ones you choose.

## Principles

- The app says "routine", never "safe". No tool can promise an update won't break something.
- Nothing is updated without a click, and apps are never force-closed.
- If the app can't identify something exactly, it says so and leaves it alone.
- It collects no usage data and leaves nothing running after you close it.

## Version 1

| Feature | What it does | Done when |
|---|---|---|
| Sorted list | Puts each update in **Routine**, **Check before updating** or **Version unclear** | Every update lands in exactly one group, with a reason for the last two |
| One main button | Updates everything ticked; only Routine is ticked at the start | Nothing outside Routine is ever ticked for the user; anything riskier they tick is named beside the button |
| Plain reasons | "Holds your databases. Back them up first." | Every Check before updating item has a one-line reason |
| Live progress | Shows the current app, "5 of 12", and a status for each | Stop finishes the current app and skips the rest |
| Open apps | Updates them last, each one as soon as it's closed | Never closes an app; **Don't wait** ends the run; gives up after an hour; the PC may sleep while it waits |
| Update summary | Old and new versions, failures and why, restart needed or not | Can be copied as text; failed apps come first, and a retry updates the same summary instead of replacing it |
| One permission prompt | A small helper runs the updates that need admin rights | A batch shows at most one prompt; per-user apps never run as admin |
| Permission only once | A setting that replaces the prompt before each run with a single one | Off by default and says what it means; can do nothing but update installed apps; goes away when switched off or uninstalled |
| Daily check | A setting that looks for updates once a day and shows a notification | Off by default; nothing keeps running; each version is told once; skipped and unclear apps don't count; goes away when switched off or uninstalled |
| Stepping away | The PC stays awake during a run | It may sleep again as soon as the run ends; the screen may turn off at any time |
| Exact matching | Uses the app's exact ID and source | No update is ever chosen by name |
| Respects winget | Pinned apps stay out of the list, and updates winget's own list leaves out are held back | Checked against the command line's list |
| Status badge | A bubbly green checkmark or yellow "!" beside the headline on Home | Green never shows while a known update is waiting, was skipped or failed, or while winget contradicts itself |
| News | Progress on the taskbar icon, and a notification when a run ends or needs an app closed | No notification while the user is looking at Sorted; the uninstaller takes its registration away |
| Release notes | **What's new** in the menu beside an update | Only there when winget has a link; only web pages are opened |
| Skipping | Skip one version, or always skip an app, from the menu beside it | A skipped app is never updated; Undo brings back the row and its tick; a skipped version ends when a newer one appears |
| History | What was updated and when, on Home and its own page | One entry per run, and a retry updates it; the last 100 runs are kept, on this PC only |
| Going back | Reinstalls the version from before an update, from History | Asks first; always shows the permission prompt; never uninstalls anything; never for apps that hold data; checks the version afterwards; the version that was left is skipped |
| A newer Sorted | A small panel in the corner of Home: "Update available", **Update now** and a cross | One click downloads, checks, installs and reopens; a copy from the zip gets the download page; never during a run; the cross hides it until the next version; betas are only offered to beta users; silent when GitHub can't be reached; can be switched off |
| Settings | Theme, animations, sounds, checking on open, checking daily, ticking routine updates, permission only once, news of a newer Sorted | Changes count right away and are there next time |
| Sounds | Short, quiet clicks when something is pressed | Nothing sounds by itself; made in code, so there are no sound files; can be switched off |
| App icons | Shows each app's own icon, read from the PC; a coloured terminal tile for command-line tools that have none, and a letter for anything else | Nothing is downloaded to get an icon |
| Accessible | Keyboard, Narrator, high contrast, light and dark | The whole flow works without a mouse; focus is always visible and moves to the headline on each new screen; high contrast uses the system colours |

## Sorting rules

The first match wins. The rules live in one readable file, so anyone can suggest a change.

1. **Version unclear:** the installed version is unknown or approximate, or winget's own list leaves the update out. These are never ticked for the user, and can't be ticked all at once.
2. **Check before updating:** the app is open; it holds data, such as a database; its first version number goes up, unless that number is a year; or it is a creative tool or engine with a new feature release.
3. **Routine:** everything else.

## Screens

A sidebar leads to four pages. It shows only icons when the window is narrower than 900.

- **Home:** one status card with the main button, a tile for each group, and what was updated recently.
- **Updates:** the three groups, then the progress and the update summary of a run. The headline and buttons stay put while the list scrolls. The summary stays until "Done".
- **History:** every run, newest first.
- **Settings:** look and feel, updates, and skipped apps.

What Home and Updates say at other times:

| When | What the user sees |
|---|---|
| Checking | "Checking for updates", with no badge |
| Offline, or winget is missing | "Couldn't check for updates" and the reason; never green |
| Permission refused | "Nothing was changed", or which apps were skipped |
| Restart needed | "Restart your PC to finish 2 of them"; never restarts by itself |
| Closing during an install | Keep updating, or close when the current app finishes |

## Design system

- **Logo:** three loose strips of cut paper, stacked from small to large into an S: one for each group. Icons use the S on `#1D5B4C`, drawn again on whole pixels for each small size. The name is lettering cut from the same shapes, not a font. Files are in [brand](brand).
- **Spacing:** 4, 8, 12, 16, 24, 32, 48. The window opens at 1200 x 800 and can't get narrower than 760. The sidebar is 224 wide, or 64 with icons only. Pages are up to 1040 wide with 48 around them, or 24 when narrow, so extra width never pulls an app's name away from its versions.
- **Type:** Segoe UI. 28 semibold for headlines, 16 for the line under them and section titles, 14 for everything else.
- **Shape:** 12 corners on cards, 8 on buttons and icons, 4 on checkboxes. Main buttons are 40 high and at least 152 wide, so they keep their size when their text changes. Inline ones are 32 high.
- **Colour:** one accent (`#1D5B4C` light, `#8AD0BA` dark). Amber (`#8A5000`, `#E9B565`) only where something needs attention. Control outlines are `#7A8580`.
- **Focus:** 2px ring, 2px away, `#3A8A76`.
- **Motion:** 400 ms or less, and it always starts from what's on screen, so opening and closing can turn around halfway. Everything is instant when the setting or Windows animations are off.
- **Sound:** under 30 ms and well below full volume. Ticks are a little higher than clears, and opening is a little higher than closing.
- **Window buttons:** drawn to match the app. Windows still does the moving, resizing and snapping. The one loss is Windows 11's layout menu when you hover over maximize; Win+Z still opens it.

## Later, if people ask

- Translations

## Not planned

Other package managers, finding and installing new apps, background or silent updates, accounts, and usage tracking.
