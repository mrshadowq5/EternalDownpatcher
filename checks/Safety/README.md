# Running the checks

From the repository root, run these commands in PowerShell with the .NET 10 SDK on Windows.

```powershell
dotnet run --project .\checks\Safety\Safety.csproj -c Release
dotnet run --project .\checks\VersionLabels\VersionLabels.csproj -c Release -- .
```

Each command prints how many checks passed. If one fails, the error identifies the case that failed.

## What they test

**Safety** builds small game folders in its test output directory and runs the app's patch and restore code on them. One case changes a file without changing its size to see whether verification catches it. Another applies two patches that touch different files, then tries to restore the older backup first. The suite also cancels a download, interrupts a restore and stops a child process just after it replaces the first game file. It then tries to recover the original files from disk.

Other cases cover missing files, damaged backup records, two operations trying to write to the same folder and resuming a partial download. The suite uses local files. A real Steam download, a full disk and a machine losing power still need separate testing.

**VersionLabels** opens the app against a test catalog and checks what happens when a version is added, renamed or saved to disk. It also checks the Steam account preference, required fields, the Cancel button, seasonal captions and the messages shown when a download fails. The sign-in tests use a stand-in downloader.

## How to read a backup failure

A format 2 backup belongs to one installation. The game folder's `.DepotDownloader` directory records which backup comes next. If you apply two patches, restore the second backup before the first. The restore code checks the saved originals before writing any of them back. It also checks the game files so it can flag a player's later edits.

A direct update writes into the game folder. If that folder has a current verified backup, the app records a hash of the installation before downloading. If sign-in fails before any game files change, the existing backup is still usable. If files have changed, finish the interrupted update with the same target version. Once a direct update completes, the earlier backups no longer apply.

Format 1 backups and backups without a manifest carry less information. Restoring one takes an extra confirmation. If the game has a newer, active backup chain, restore that first. An older backup keeps its original format and verification limits.
