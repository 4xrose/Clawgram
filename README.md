# Clawgram

**Your files, in your own Telegram. Free for everyone, forever.**

Clawgram stores and browses your files inside your own Telegram account — the same
folders as Clawgram on Android and the web. No servers of ours, no subscriptions,
no limits.

This repository is the **Windows** client: a WinUI 3 / Windows App SDK app backed
by a .NET 10 core library that talks to Telegram through TDLib.

- **Developer:** Axrosen
- **License:** MIT — see [LICENSE](LICENSE)
- **Version:** 2.0.3

---

## It's free now

Clawgram used to have a paid tier. It doesn't any more. **Every feature is
unlocked for everyone**: automatic folder backup, sync-back, unlimited cloud
folders, every folder colour, the Silver Glass interface, free-up-space, the
Private Vault and encrypted vault folders.

There is no licence server, no code to redeem and no metering — the app never
phones home. The first launch after upgrading shows a one-time welcome.

---

## Build

Requirements: Windows 10 1809+ / Windows 11, the **.NET 10 SDK**, and (optionally)
Visual Studio 2022+ for XAML tooling.

```powershell
cd windows
dotnet build Clawgram.sln -c Debug -p:Platform=x64     # app + core + tests
dotnet test  src\Clawgram.Core.Tests -p:Platform=x64   # 38 unit tests
dotnet run   --project src\Clawgram -p:Platform=x64    # launch it
```

The default build is **unpackaged**, so `dotnet build` / `dotnet run` work on a
plain SDK install. For a packaged (MSIX) build pass
`-p:WindowsPackageType=MSIX -p:GenerateAppxPackageOnBuild=true`.

### Telegram API credentials

The app needs a Telegram `api_id` / `api_hash`. They are **not** in source control.

```powershell
copy windows\local.properties.example windows\local.properties
# then edit windows\local.properties
```

`local.properties` is git-ignored. The `GenerateTelegramSecrets` MSBuild target
(`src/Clawgram/Clawgram.csproj`) compiles the values into an internal
`TelegramSecrets` class at build time. Without the file the build still succeeds
and the app reports the missing credentials at launch instead of crashing.

Get your own pair at <https://my.telegram.org/apps>.

---

## Layout

```
windows/
  Clawgram.sln
  src/
    Clawgram.Core/        net10.0 class library
      Clawgram.Core.Td/       TDLib client (tdjson P/Invoke)
      Clawgram.Core.Vault/    encrypted Private Vault
      Clawgram.Core.Sync/     folder sync engine
      Clawgram.Core.Cloud/    cloud model, listing, duplicates, thumbnails
      Clawgram.Core.Protocol/ on-the-wire file metadata
    Clawgram/            net10.0-windows WinUI 3 app (WinExe)
      App.xaml(.cs) MainWindow.xaml(.cs) FreeWelcome.cs
      Pages/            Shell, Home, Browser, Vault, Settings, AutoSync, SignIn
      Controls/         Cards, FolderArt, PreviewOverlay
      ViewModels/       Observable models for the pages
      Security/         AppLock, HelloGate (Windows Hello)
      Themes/           SilverGlass.xaml
      Assets/           logo, tiles, fonts (Geist / Jakarta)
    Clawgram.Core.Tests/  xUnit tests for the framework-agnostic core
```

---

## Compatibility

File metadata rides in Telegram message captions tagged `#NEXAFILE`, and vault
captions use the `#CLAWGRAMVAULT*` prefixes. Clawgram writes and reads these
markers consistently, so everything you store from this build onward stays
readable on every platform and every future version.

---

## Provenance

The original source tree was lost and this code was reconstructed from the last
shipped MSIX package (app version 1.0.12.0, build commit `28949ac6`):

| Artifact in the MSIX | How it was recovered |
| --- | --- |
| the app's managed assemblies (UI + core) | decompiled to C# with ILSpy |
| `*.xbf` inside `resources.pri` | extracted and decompiled back to XAML |
| `Package.appxmanifest`, `Assets/`, fonts | taken from the package |
| NuGet dependency set | read from the app's dependency manifest |

The tree was then rebranded to Clawgram (v2.0.0), the paywall was removed, and a
test project was added. Compiler-generated glue (`InitializeComponent`, `x:Name`
fields, `XamlTypeInfo`, WinRT vtables) was stripped so the XAML compiler
regenerates it from the recovered markup. See
[`windows/WINDOWS_APP.md`](windows/WINDOWS_APP.md) for the platform details and
the handful of hand-resolved XAML property names.

---

## Contributing

Issues and pull requests are welcome. `dotnet test` must stay green, and please
keep the `#NEXAFILE` / `#CLAWGRAMVAULT` wire markers untouched.