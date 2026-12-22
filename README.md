# OnlineFixExtract

Adds **Extract Online-Fix file** to the Windows 11 right-click menu for `.rar`, `.zip` and `.7z` archives.

## What it does

- Asks once for your games folder and whether to create Desktop and Start menu shortcuts.
- Extracts into a folder named after the game, without the version and `-OFME` suffix.
- Uses the password `online-fix.me` for archives ending in `-OFME`.
- Creates a shortcut to the game's exe, and asks you to pick one when it is unclear.
- Asks before updating an existing game folder. Files that are not in the archive are kept.

## Requirements

- Windows 11, x64
- [WinRAR](https://www.win-rar.com/)
- To build from source: Visual Studio Build Tools with C++, Windows SDK 10.0.26100.0, .NET Framework 4.8

## Install

Download `OnlineFixExtract-Setup.exe` from [Releases](https://github.com/Azer884/OnlineFixExtract/releases/latest) and run it. Only WinRAR is needed. The installer is not code signed, so SmartScreen may warn you: choose **More info**, then **Run anyway**.

It shows one admin prompt to trust a self-signed certificate in `LocalMachine\TrustedPeople`. The private key was deleted after signing the package. Uninstall from **Settings > Apps**.

## Build from source

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

Run `build-installer.ps1` to make the installer. `install.ps1` shows one admin prompt. The prompt trusts a self-signed certificate, made on your PC, in `LocalMachine\TrustedPeople`. The private key is deleted after signing.

Change settings later with **Online-Fix Extract Settings** in the Start menu.

## Uninstall a source install

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

Games and their shortcuts are kept.

## Disclaimer

This project is for educational purposes only. It shows how to add a Windows 11 context menu entry with a packaged `IExplorerCommand` handler and how to automate archive extraction.

It contains no games or cracks and is not affiliated with online-fix.me or WinRAR. Use it only with files you have the right to use. It does not support piracy. The software is provided as is, without warranty, and you use it at your own risk.
