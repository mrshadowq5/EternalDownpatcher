# EternalDownpatcher
A Downpatcher for Doom Eternal.

You **must own** [DOOM Eternal](https://store.steampowered.com/app/782330/DOOM_Eternal/) on **Steam**.

![Preview](https://github.com/mrshadowq5/EternalDownpatcher/blob/main/assets/preview.png?raw=true)

---

## User guide

**Version 2.0** adds Upgrade mode, Steam library discovery and verified file reuse across installations. [Full changelog](.github/release-notes/2.0.md)

Read the full guide: **[English](docs/DOCUMENTATION.md)** · **[Русский](docs/ru/DOCUMENTATION-RU.md)** · **[Español](docs/es/DOCUMENTATION-ES.md)**.

- **[Separate copy](docs/DOCUMENTATION.md#separate):** select **Download All Files** (the default mode) to download a complete version into an empty folder. An existing installation is not required.
- **[Existing installation](docs/DOCUMENTATION.md#existing):** select **Downpatch** to downpatch a recognized installation. Patch files are applied automatically after downloading, with a backup created first.
- **Upgrade** updates a recognized installation to a newer catalog build. Choose the installation, pick a newer version and confirm the source and target. Backup and direct-update settings also apply to upgrades.

For **Downpatch** and **Upgrade**, select only the game folder. By default, the app verifies the download in a temporary folder before replacing game files. In **Settings → Game Files**, you can opt into deleting the two oldest backups when the active restore chain reaches three.

The guide also covers [Steam sign-in and options](docs/DOCUMENTATION.md#steam), [backups and troubleshooting](docs/DOCUMENTATION.md#support), and choosing an output folder.

---

### Why this project exists?

I created EternalDownpatcher as a separate implementation after running into issues using [Xiae's Downpatcher](https://github.com/mcdalcin/DoomEternalDownpatcher).

---

## _what EternalDownpatcher checks_:

- **Installed version.** Before a downpatch, Downpatcher identifies the installed build and checks that the selected version is older.
- **Existing files.** It checks the size and SHA-1 hash of files it plans to keep. If a file is missing or its contents differ from the target version, it gets downloaded again.
- **Downloaded files.** Before reporting success, it verifies the downloaded files against the Steam manifests for the selected version. In **Download All Files** mode, it also flags unexpected files in the download folder.
- **Changes during a download.** When backups are enabled, it checks the installed version again before applying the patch. If Steam updated the game in the meantime, the patch stops.
- **Backup integrity.** Before restoring a backup made with downpatcher, it verifies the saved files and checks that the backup belongs to this installation and is the next one to restore. If a patched file was edited afterward, it stops and tells you which file changed.

---

## Requirements

* Windows 10/11
* [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for framework-dependent builds. Self-contained builds include the runtime needed by Downpatcher.

## Building from source

To build the same Windows x64 package as the release workflow, run

```powershell
dotnet publish .\DEDownpatcher.WinForms.csproj -c Release -r win-x64 --self-contained false -p:DebugSymbols=false -p:DebugType=None -o .\bin\publish-release
```

Keep the executable, DLL, runtime configuration, and content folders together. A self-contained or single-file build can be updated manually.

## Selecting a DepotDownloader release

Change the top-level `depotDownloaderTag` in [data/versions.json](data/versions.json) on `main`. Use `"latest"` to follow upstream or an exact [SteamRE release tag](https://github.com/SteamRE/DepotDownloader/releases) such as `"DepotDownloader_3.4.0"`. Check that the release includes `DepotDownloader-windows-x64.zip`.

The next catalog refresh picks up this change even if the game versions are unchanged. New installations download that release. Existing installations ask before switching, including when the selected version is older.

## Publishing a release

Commit the project version and its matching `.github/release-notes/<version>.md` to `main`. Open **Actions → Publish release → Run workflow** on that branch. With the publish checkbox clear, the run tests the project and saves the verified Windows ZIP under **Artifacts**.

When ready, run the workflow on `main` again with the publish checkbox enabled. Check the commit shown on the run. The workflow tests that revision, publishes its ZIP and release notes, and marks the release as latest.

PLEASE do not package working folders, `settings.json`, `account.config`, or login logs.
