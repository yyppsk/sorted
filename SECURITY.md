# Security

Sorted starts installers, some of them as admin, so security reports come first.

## Report a problem

Please don't open a public issue. On this repository's **Security** tab, press **Report a vulnerability**. Only the maintainers can see it. If that button isn't there, open an issue that says only that you'd like to report something privately, with no details.

Say what an attacker could do, the steps to show it, and your Sorted and Windows versions.

## What counts

- Getting the admin helper to do anything other than updating an app by its ID, or going back to a version in winget's catalogue after the user said yes to the prompt. With **Ask for permission only once** on, other programs the user runs can ask it for that too, which is known and explained in the setting. So is that the helper is a copy of the `Sorted.exe` on disk at the moment the setting is turned on, because Sorted isn't signed yet. The [guide](docs/wiki/how-it-works.md#asking-only-once) also names one known gap, for apps that never tell Windows their folder. Anything more is a flaw.
- Getting Sorted to install an app or a source the user didn't choose.
- Anything that turns off or gets around winget's file checks.
- Another program or user on the PC gaining rights through Sorted.

A bad installer in winget's own catalogue is a matter for [winget-pkgs](https://github.com/microsoft/winget-pkgs/issues). A SmartScreen warning isn't a vulnerability: Sorted isn't signed yet.

## Supported versions

Only the newest release gets fixes.

[How it works](docs/wiki/how-it-works.md#the-admin-helper) describes how the helper is protected.
