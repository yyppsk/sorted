# Contributing to Sorted

Thank you for helping. You don't need to write code: knowing one app well is enough to make Sorted better for everyone who has it.

| You want to | Do this |
|---|---|
| Say that an app needs care before updating | [Suggest a rule](#suggest-a-rule), or open a "Suggest a sorting rule" issue |
| Report a problem | Open a "Something went wrong" issue |
| Report a security problem | Follow [SECURITY.md](SECURITY.md), and please don't open a public issue |
| Fix a bug or a page of the docs | [Make a change](#make-a-change) |
| Add something new | Open an issue first, so nobody's work goes to waste. [The plan](docs/FEATURES.md) lists what fits and what doesn't |

Be kind and assume good intentions. Comments that attack people get removed.

## What Sorted stands for

A change is easy to accept when it keeps these true:

- **Nothing updates without a click.** No background updates. The daily check, for those who turn it on, only looks.
- **It never closes someone's app.**
- **It says "routine", never "safe".** When Sorted isn't sure about an app, it says so and leaves it alone.
- **It collects nothing.** The only thing it asks online itself is GitHub's list of Sorted releases. winget and the installers do the rest.
- **It needs nothing installed**, to run or to build. New dependencies need a very good reason.

## Suggest a rule

Rules live in [`src/rules.txt`](src/rules.txt), one per line:

```
winget id pattern = note shown to the user
```

- `*` matches anything. Keep patterns as narrow as you can.
- Put the rule in the right section:
  - `[always]`: an update can damage something people keep in the app, such as a database.
  - `[open]`: the note shown while the app is running. Every open app already gets a general note, so add one only if you can say something more useful.
  - `[feature]`: creative tools whose new feature releases can change the project format. `{old}` and `{new}` become version numbers.
- The first matching line in a section wins.
- Write one or two short sentences: what is at stake, and what to do. The note has to be true for everyone who has the app.
- In the pull request, say how you know. A link to the app's own documentation is best.

You can do all of this in the browser: open the file on the `dev` branch and press the pencil.

## Make a change

You need Windows 10 or 11 with winget, and Git. The compiler comes with Windows.

1. Fork the repository, then start a branch from `dev`:

   ```powershell
   git switch dev
   git switch -c fix/short-name
   ```

   Start the name with `fix/`, `feature/`, `rule/` or `docs/`.
2. Make the change, with a test if it changes what Sorted does.
3. Build and run the tests. It takes under a minute:

   ```powershell
   .\build.ps1 -Test
   ```

   The app is then in `dist`. Keep `Sorted.exe` and the `.winmd` file next to it together. If Windows says that running scripts is disabled, use `powershell -ExecutionPolicy Bypass -File build.ps1 -Test`. Only the installer needs something extra, [Inno Setup](https://jrsoftware.org/isinfo.php): `winget install JRSoftware.InnoSetup`, then `.\build.ps1 -Setup`.

4. If people using Sorted would notice the change, add a line under **Unreleased** in [CHANGELOG.md](CHANGELOG.md).
5. Open a pull request into `dev`. GitHub builds and tests it, and you can download that build from the run's page to try it.

Keep one topic per pull request. Small ones get reviewed faster.

### Which branch is which

| Branch | What's in it | How it changes |
|---|---|---|
| `main` | Exactly what was last released | Only from `dev` at a release, or from a `hotfix/` branch |
| `dev` | What's going into the next release | Pull requests, squashed into one commit each |
| `fix/…`, `feature/…`, `rule/…`, `docs/…` | One change | Yours, deleted after it's merged |

### Commit messages

Say what the change does, as an instruction, in one short line: `Skip apps that are open`. If the reason isn't obvious, leave an empty line and explain it below. Pull request titles work the same way, because they become the commit.

### Code

- The code is C# 5, because that's what Windows' own compiler understands: no `$"..."` strings, `?.` or `nameof`.
- [How it works](docs/wiki/how-it-works.md) shows which file does what.
- A warning fails the build.
- Text in the app is short and plain. Say what happened and what to do next.
- Never rebuild the list when something is ticked. It loses keyboard focus, and screen readers lose their place.
- Changes to a window need a look in light, dark and high contrast, and with the keyboard only.

### Tests

- Tests are public static methods in classes whose names end in `Tests`. There's no framework to learn: `Check.Equal` and `Check.True` do the work.
- They must never install anything, ask for admin rights, or depend on what's installed. Use the fake engine in `tests/SessionTests.cs`.
- To run only some of them, build once with `-Test`, then give part of a name: `.\dist\tests\Sorted.exe RulesTests`

### Code that runs as admin

[`src/Helper.cs`](src/Helper.cs) and [`src/Quiet.cs`](src/Quiet.cs) get extra care. The helper takes an app ID, and a version when going back. It checks them, and builds the winget command itself. Please don't widen that. If you think you have to, open an issue first.

## What happens next

A maintainer reads your pull request, and may ask for changes or say no, with a reason. After it's merged into `dev`, it goes out with the next release. [Releasing](docs/wiki/releasing.md) explains versions and betas.

By contributing, you agree that your work is shared under the project's [MIT licence](LICENSE).
