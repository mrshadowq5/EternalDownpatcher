# EternalDownpatcher
A Downpatcher for DOOM Eternal.

***downpatch it quick!***

![Preview](https://github.com/mrshadowq5/EternalDownpatcher/blob/main/assets/preview.png?raw=true)

### Why this project exists

I created EternalDownpatcher as a separate implementation after running into issues using [Xiae's Downpatcher](https://github.com/mcdalcin/DoomEternalDownpatcher).

---

## _EternalDownpatcher checks_:

- **Installed version.** Before a downpatch, EternalDownpatcher identifies the installed build and checks that the selected version is older.
- **Existing files.** It checks the size and SHA-1 hash of files it plans to keep. If a file is missing or its contents differ from the target version, it gets downloaded again.
- **Downloaded files.** Before reporting success, it verifies the downloaded files against the Steam manifests for the selected version. In **Download All Files** mode, it also flags unexpected files in the download folder.
- **Changes during a download.** When backups are enabled, it checks the installed version again before applying the patch. If Steam updated the game in the meantime, the patch stops.
- **Backup integrity.** Before restoring a backup made with 1.3.4, it verifies the saved files and checks that the backup belongs to this installation and is the next one to restore. If a patched file was edited afterward, it stops and tells you which file changed.

---

#### Important

You **must own** [DOOM Eternal](https://store.steampowered.com/app/782330/DOOM_Eternal/) on **Steam**.

## Requirements

* Windows 10/11
* [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for framework-dependent builds. Self-contained builds include the runtime needed by EternalDownpatcher.

## User guide

Read the full guide: **[English](docs/DOCUMENTATION.md)** · **[Русский](docs/ru/DOCUMENTATION-RU.md)** · **[Español](docs/es/DOCUMENTATION-ES.md)**.

- **[Separate copy](docs/DOCUMENTATION.md#separate):** select **Download All Files** (the default mode) to download a complete version into an empty folder. An existing installation is not required.
- **[Existing installation](docs/DOCUMENTATION.md#existing):** select **Downpatch** to downpatch a recognized installation. Patch files are applied automatically after downloading, with a backup created first.

The guide also covers [Steam sign-in and options](docs/DOCUMENTATION.md#steam), [backups and troubleshooting](docs/DOCUMENTATION.md#support), and choosing an output folder.

## Bulding from source

To publish a Windows executable:

```powershell
dotnet publish .\DEDownpatcher.WinForms.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o .\bin\publish-single
```

Do not package working folders, `settings.json`, `account.config`, or login logs.
