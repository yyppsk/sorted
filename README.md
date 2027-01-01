<p align="center">
  <a href="https://github.com/yyppsk/sorted/releases">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="docs/showcase/hero-dark.png">
      <img src="docs/showcase/hero-light.png" alt="Sorted, a Windows app that sorts your updates into routine ones and ones to check first" width="100%">
    </picture>
  </a>
</p>

<p align="center">
  <b><a href="https://github.com/yyppsk/sorted/releases">Download for Windows</a></b>
  &nbsp;·&nbsp; <a href="https://sorted.pranjal.fyi/">Website</a>
  &nbsp;·&nbsp; <a href="docs/wiki/README.md">Guide</a>
  &nbsp;·&nbsp; <a href="CHANGELOG.md">What's new</a>
  &nbsp;·&nbsp; <a href="CONTRIBUTING.md">Help out</a>
</p>

Nobody wants to spend an evening updating apps. But hitting "update all" and finding out your database went with it is worse.

Sorted sits in between. It looks at everything [winget](https://learn.microsoft.com/windows/package-manager/) can update on your PC and splits it up for you. The boring updates are ticked and ready, so one click handles them. The ones that could ruin your afternoon wait to one side, each with a short note: back this up first, close that before you start, this one just jumped three versions.

## Get started

1. Grab the newest `Sorted-…-setup.exe` from [Releases](https://github.com/yyppsk/sorted/releases) and open it. It doesn't need admin rights.
2. Open Sorted. It goes looking for updates right away.
3. Glance at the ticks, press **Update**, and go make a coffee.

You need 64-bit Windows 10 or 11 with winget, which most PCs already have. Rather not install anything? There's a zip too.

> **Windows might warn you** the first time, because Sorted isn't signed yet. [Here's what that means and how to check your download.](docs/wiki/install.md#if-windows-warns-you)

## What it's like to use

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/showcase/updates-dark.png">
  <img src="docs/showcase/updates-light.png" alt="The Updates page, with a note beside each app that needs a look first" width="100%">
</picture>

- **You know why.** "PostgreSQL 17: Holds your databases. Back them up first." No guessing from version numbers.
- **You can walk away.** Let Sorted [ask for permission once](docs/wiki/using.md#ask-for-permission-only-once), and most updates stop interrupting you with Windows prompts.
- **It can give you a nudge.** Turn on the [daily check](docs/wiki/using.md#check-daily) and you'll get a notification when something new is out. Nothing runs in between.
- **Not interested? Hide it.** One version, or that app for good.
- **Slow download? Skip it.** The rest carries on, and it'll be there next time.
- **No mystery failures.** If something didn't update, you'll know why.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/showcase/progress-dark.png">
  <img src="docs/showcase/progress-light.png" alt="Sorted updating Firefox, 72% downloaded" width="100%">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/showcase/summary-dark.png">
  <img src="docs/showcase/summary-light.png" alt="The update summary, showing what was updated and one app that was skipped because it was open" width="100%">
</picture>

<sub>The pictures show made-up apps and versions. On your PC, apps appear with their own icons.</sub>

## Can you trust it?

Fair question for something that installs software. Here's the deal:

- **You press the button, or nothing happens.** The daily check only looks.
- **You can change your mind.** If an update causes trouble, most apps can [go back a version](docs/wiki/using.md#go-back-a-version).
- **Your open apps stay open.** If an app is running when its turn comes, Sorted leaves it for last and updates it once you close it.
- **It only installs what winget lists**, matched by exact ID, and winget still checks every download.
- **No account, no ads, no tracking.** The only thing Sorted itself asks the internet is whether there's a newer Sorted, and you can turn that off.
- **It's all here to read.** The part that runs as admin is small on purpose, and [the guide explains how it's locked down](docs/wiki/how-it-works.md#the-admin-helper).

One honest caveat: "Routine" means nothing stood out, not that nothing can go wrong. And pressing Update accepts the licence terms of the apps you ticked, so installs don't stop to ask.

## It's a beta

Sorted has updated real apps, but on only a few PCs so far. Start with one or two small ones and see how it feels. A few things to know:

- It covers winget's own catalogue, not the Microsoft Store or other package managers.
- It updates apps you already have. It doesn't find new ones.
- English only for now.

Something off? [Tell us](https://github.com/yyppsk/sorted/issues/new/choose). In Sorted, **Copy summary** gives you the details to paste in.

## Know an app that bites?

That's the most useful thing you can add, and you don't need to write code. Every warning is one line in [a plain text file](src/rules.txt):

```
PostgreSQL.* = Holds your databases. Back them up first.
```

[Suggest one](CONTRIBUTING.md#suggest-a-rule), and everyone with that app gets the heads-up.

## Build it

The compiler already comes with Windows, so this is all it takes:

```powershell
.\build.ps1
```

You'll find the app in `dist`. [Contributing](CONTRIBUTING.md#make-a-change) covers tests and the installer.

## Licence

[MIT](LICENSE). Do what you like with it. A few files come from other projects, and [those are listed here](THIRD-PARTY.md).
