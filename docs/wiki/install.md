# Install, update and remove

You need 64-bit Windows 10 or 11 with winget. winget is part of **App Installer**, which most PCs already have. If yours doesn't, get App Installer from the Microsoft Store.

## Install

1. Open [Releases](https://github.com/yyppsk/sorted/releases) and download the newest `Sorted-…-setup.exe`. Versions with `beta` in the name are for trying out.
2. Open it and choose **Install**.

Sorted is then in your Start menu. It installs just for you, in `%LOCALAPPDATA%\Programs\Sorted`, so Windows doesn't ask for permission. Nothing starts with Windows.

### Without installing

1. Download the newest `Sorted-….zip` instead.
2. Right-click it, choose **Extract All**, and pick a folder you'll keep, such as `Documents\Sorted`.
3. Open `Sorted.exe`. Leave the other files in that folder where they are: Sorted needs them.

Both ways use the same settings and history, so you can switch.

## If Windows warns you

Sorted isn't signed yet, so SmartScreen may say **Windows protected your PC**. That means Windows doesn't know the program, not that it found something wrong. If you downloaded it from the Releases page above, choose **More info**, then **Run anyway**.

### Check the download

To make sure it's the file that was released, compare its fingerprint with the `.sha256` file next to it on the Releases page:

```powershell
Get-FileHash .\Sorted-*
```

If you'd rather not run a downloaded program, [build it yourself](../../README.md#build-it). It takes one command.

## Update

When a newer version is out, Home shows **Update available**. Press **Update now**: Sorted downloads it, closes, installs it and opens again. If you use the zip, the button opens the download page. Close Sorted and replace the files in your folder. Your settings, skipped apps and history stay. The version you have is at the bottom of **Settings**.

Betas are only offered to people who already use one.

## Remove

Uninstall Sorted in Windows' **Settings > Apps**. If you had turned on **Ask for permission only once**, that goes away with it. It asks whether to delete your settings and history too, and keeps them unless you say yes.

If you use the zip, first turn off **Ask for permission only once** in Settings if it's on, then delete the folder you extracted. Your settings and history are in `%LOCALAPPDATA%\Sorted`. The apps you updated aren't affected.
