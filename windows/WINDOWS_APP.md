# Clawgram — Windows app

WinUI 3 (Windows App SDK) desktop client for **Clawgram** — store and browse your
files inside your own Telegram account. Free for everyone; no subscription, no
licence server, no metering.

> **Source recovery note.** The original source tree was lost. This tree was
> reconstructed from the last shipped MSIX package (app version
> 1.0.12.0, build commit `28949ac6`): managed assemblies were decompiled with
> ILSpy and the compiled XAML resources were recovered from `resources.pri`
> (XBF → XAML). It was then rebranded to **Clawgram 2.0.0** and the paid tier was
> removed. See [`../../README.md`](../../README.md) for the full provenance report.

## Requirements

- Windows 11 (or Windows 10 1809+)
- .NET 10 SDK
- Visual Studio 2022/2026 with the **Windows application development** workload
  (or just the .NET 10 SDK + Windows App SDK 2.6.4 for CLI builds)

## Build

```powershell
cd windows
dotnet build Clawgram.sln -c Debug -p:Platform=x64
```

Run the unpackaged build:

```powershell
dotnet run --project src/Clawgram/Clawgram.csproj -c Debug
```

Run the unit tests (core library only — no UI or network needed):

```powershell
dotnet test src/Clawgram.Core.Tests -p:Platform=x64
```

Packaged (MSIX) build for the Store (requires the MSIX packaging toolchain,
i.e. the Windows SDK / VS "MSIX Packaging Tools" component):

```powershell
dotnet build src/Clawgram/Clawgram.csproj -c Release -p:Platform=x64 `
  -p:WindowsPackageType=MSIX -p:GenerateAppxPackageOnBuild=true
```

By default the project builds **unpackaged** (`WindowsPackageType=None`) so
`dotnet build` / `dotnet run` work on a plain .NET 10 SDK install.

## Layout

```
windows/
  Clawgram.sln
  src/
    Clawgram.Core/      # net10.0 class library: TDLib client, vault crypto, sync engine, cloud
      Clawgram.Core.Td/       TDLib interop
      Clawgram.Core.Vault/    encrypted Private Vault
      Clawgram.Core.Sync/     folder sync engine
      Clawgram.Core.Cloud/    cloud model, listing, duplicates, thumbnails
      Clawgram.Core.Protocol/ on-the-wire file metadata
    Clawgram/           # net10.0-windows WinUI 3 app (WinExe)
      App.xaml(.cs)        # Application + resource dictionaries
      MainWindow.xaml(.cs) # shell window (title bar, overlays, lock screen)
      FreeWelcome.cs       # one-time animated "Clawgram is free" welcome
      Pages/               # ShellPage, HomePage, BrowserPage, VaultPage,
                           # SettingsPage, AutoSyncPage, SignInPage
      Controls/            # Cards, FolderArt, PreviewOverlay
      ViewModels/          # Observable models for the pages
      Security/            # AppLock, HelloGate (Windows Hello)
      Themes/SilverGlass.xaml
      Assets/              # logos, tiles, fonts (Geist / Jakarta)
    Clawgram.Core.Tests/  # xUnit tests for the core library
```

## Notes

- The app talks to Telegram through **TDLib** (`tdjson.dll`, via `tdlib.native.win-x64`)
  from `Clawgram.Core.Td`.
- Image thumbnails/format conversion use **Magick.NET** (`Clawgram.Core.Cloud.ImageThumbs`).
- The XAML in this tree was decompiled from the compiled XBF resources. It is
  faithful but a few algorithmically-derived names were resolved by hand
  (e.g. `Window.Title` / `Window.SystemBackdrop` / `Window.Content` in `MainWindow.xaml`).
- **Free for everyone.** `Entitlement.IsActive` is unconditionally `true`, so every
  gate that used to require the paid tier is open: automatic backup, sync-back,
  unlimited folders, all folder colours, Silver Glass, free-up-space and encrypted
  vault folders. `Dialogs.ShowProAsync` is a no-op that reports "allowed".
- `FreeWelcome.ShowOnceAsync` shows a warm, animated one-time dialog the first time
  the shell loads after upgrading; it is recorded by
  `AppSettings.FreeAnnouncementSeen`.
- Telegram API credentials are **not** stored in source. Put `TELEGRAM_API_ID` and
  `TELEGRAM_API_HASH` in the git-ignored `windows/local.properties` (copy
  `local.properties.example`); the `GenerateTelegramSecrets` target in
  `src/Clawgram/Clawgram.csproj` compiles them into an internal
  `TelegramSecrets` class. Building without the file yields a credential-less app
  that reports the problem at launch.
- The on-the-wire markers are `#NEXAFILE` (file metadata) and `#CLAWGRAMVAULT*`
  (vault captions). Clawgram reads and writes the same markers, so anything you
  store stays readable on every platform and every future version.