# Releasing

## Versions

The version is in one place, the [`VERSION`](../../VERSION) file. It looks like `1.4.2`, or `1.4.2-beta.1` for a beta.

| Part | Goes up when | Example |
|---|---|---|
| First | People have to do something differently, or lose something they relied on | 1.4.2 to 2.0.0 |
| Second | There's something new | 1.4.2 to 1.5.0 |
| Third | Only fixes and rules | 1.4.2 to 1.4.3 |

Until 1.0.0, the second number covers both of the first two rows.

A build that isn't a release says so. Yours is `0.1.0-beta.1+local`, and one from GitHub ends in its commit, such as `+3f2a91c`. Settings shows it.

### What 1.0.0 needs

- Updates worked on several PCs, on Windows 10 and 11, with and without admin rights.
- Refusing permission, a failed install and a needed restart were all seen for real.
- No known bug that installs the wrong thing or shows a wrong green check.

## Branches

- **`main`** is what people are using. Every commit on it is a release or a step into one.
- **`dev`** is the next release. Pull requests go here and get squashed.
- **`hotfix/…`** starts from `main`, for a problem that can't wait.

## Make a release

1. In a pull request to `dev`:
   - set `VERSION`
   - in `CHANGELOG.md`, give what's under **Unreleased** a heading like `## [0.2.0-beta.1] - 2027-01-31`, and leave an empty **Unreleased** above it
2. Open a pull request from `dev` to `main` called `Release 0.2.0-beta.1`. When it's green, choose **Create a merge commit**. Don't squash, or the two branches drift apart.
3. Tag that commit on `main`:

   ```powershell
   git switch main
   git pull
   git tag v0.2.0-beta.1
   git push origin v0.2.0-beta.1
   ```

GitHub does the rest. It builds, runs the tests, installs and uninstalls Sorted once, checks that the tag matches `VERSION` and is on `main`, and publishes the installer and the zip, each with its checksum, and the text from the changelog. A version with `beta` in it is marked as a pre-release.

4. Download the installer and the zip from the Releases page and open each once.
5. In the next pull request to `dev`, move `VERSION` on to the next planned beta, so new builds don't carry the old number.
6. Look at [sorted.pranjal.fyi](https://sorted.pranjal.fyi/). Its download button finds the new version by itself within an hour. Its Help page is a copy of the guides here, so if one of them changed, change it there too.

## Betas

A new feature goes out as a beta first. Fix what comes up, release `beta.2` and so on, then release the same version without `-beta` once a beta has gone a week without a serious problem.

## Hotfix

1. Branch `hotfix/short-name` from `main`. Fix it, raise the third number, and add the changelog entry.
2. Open a pull request to `main`, merge it and tag it as above.
3. Merge `main` back into `dev`, so the fix isn't lost.

## If a release is bad

Don't move or reuse a tag. Mark the release as a pre-release or delete it from the Releases page, so nobody else gets it, then put out a fixed version with a new number.
