# Building and releasing EternalDownpatcher

[Project README](../README.md)

## Build and test

Install the .NET 10 SDK on Windows. From the repository root, run the [local checks](../checks/Safety/README.md) and build the Windows x64 package.

```powershell
dotnet run --project checks/Safety/Safety.csproj -c Release
dotnet run --project checks/VersionLabels/VersionLabels.csproj -c Release -- .
dotnet publish .\DEDownpatcher.WinForms.csproj -c Release -r win-x64 --self-contained false -p:DebugSymbols=false -p:DebugType=None -o .\bin\publish-release
```

Keep the published files together. Update self-contained and single-file builds manually.

## Select a DepotDownloader release

Set the top-level `depotDownloaderTag` in [data/versions.json](../data/versions.json) on `main` to `"latest"` or an exact [SteamRE release tag](https://github.com/SteamRE/DepotDownloader/releases), such as `"DepotDownloader_3.4.0"`. Check that the release includes `DepotDownloader-windows-x64.zip`.

The next catalog refresh picks up the change even if the game versions stay the same. Existing installations ask before switching, including when the selected release is older.

## Publish a release

Commit the project version and matching `.github/release-notes/<version>.md` to `main`. Go to **Actions → Publish release → Run workflow** on that branch. Leave the publish checkbox clear to test the build and save the verified ZIP under **Artifacts**.

Check the commit and the ZIP before running the workflow again with publishing enabled. The workflow publishes that revision's ZIP and release notes as the latest stable release. Keep working folders, `settings.json`, `account.config` and login logs out of the package.

## Credits

I built EternalDownpatcher as a separate implementation after running into issues with [Xiae's Downpatcher](https://github.com/mcdalcin/DoomEternalDownpatcher). Steam downloads use [DepotDownloader](https://github.com/SteamRE/DepotDownloader) by SteamRE.

[MIT License](../LICENSE)
