# A [DOOM Eternal](https://store.steampowered.com/app/782330/DOOM_Eternal/) Downpatcher for Steam users

## Eternal Downpatcher

![Preview](https://github.com/mrshadowq5/EternalDownpatcher/blob/main/assets/preview.png?raw=true)

Read the full guide: **[English](docs/DOCUMENTATION.md)** · **[Русский](docs/ru/DOCUMENTATION-RU.md)** · **[Español](docs/es/DOCUMENTATION-ES.md)**

---

## Downpatching with EternalDownpatcher

- **Reuse existing game files.** Files that already match the selected build are kept, so you only download what’s missing or different.
- **Verify the download.** Downloaded files are checked against Steam’s manifests for the selected build before the downpatch is marked complete.
- **Keep a way back.** With backups enabled, you can restore the previous build. EternalDownpatcher verifies the backup before restoring it.

---

### Why does this project exists?

I created EternalDownpatcher as a separate implementation after running into issues using [Xiae's Downpatcher](https://github.com/mcdalcin/DoomEternalDownpatcher).

---

## Requirements

* Windows 10/11
* [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for framework-dependent builds. Self-contained builds include the runtime needed by Downpatcher.

## Building from source

To publish a Windows executable:

```powershell
dotnet publish .\DEDownpatcher.WinForms.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o .\bin\publish-single
```

PLEASE do not package working folders, `settings.json`, `account.config`, or login logs.
