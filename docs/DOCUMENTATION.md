# EternalDownpatcher user guide

[English](DOCUMENTATION.md) · [Русский](ru/DOCUMENTATION-RU.md) · [Español](es/DOCUMENTATION-ES.md) · [Project README](../README.md)

[Getting started](#start) · [Separate copy](#separate) · [Downpatch and Upgrade](#existing) · [Steam sign-in](#steam) · [Settings](#settings) · [File reuse](#reuse) · [Restore a backup](#support) · [Updates](#updates) · [FAQ](#faq)

<a id="start"></a>

## Getting started

You need Windows 10 or 11 (x64), the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), an internet connection and a Steam account that owns [DOOM Eternal](https://store.steampowered.com/app/782330/DOOM_Eternal/).

1. Open the [latest release](https://github.com/mrshadowq5/EternalDownpatcher/releases/latest). Under **Assets**, download the ZIP ending in `-win-x64.zip`.
2. Extract the entire archive into its own folder. Keep the executable, DLLs and subfolders together.
3. Run `EternalDownpatcher.exe`. The app downloads DepotDownloader when needed.

#### Choose a mode

- **Download All Files** creates a separate copy. It is selected every time the app starts. Use an empty folder outside any game installation and leave space for the full game.
- **Downpatch** changes an installed copy to an older version.
- **Upgrade** changes an installed copy to a newer version.

<a id="separate"></a>

## Download a separate copy

1. Choose **Download All Files** and pick a **Game Version**. This works even if you haven't installed the game yet.
2. Choose an empty **Download Folder** for the new copy.
3. If you already have the game, you can click **Reuse files from…** and select an existing installation. The app copies matching files into the download folder and leaves the originals in place.
4. Enter your Steam account name and password, click **Download** and complete any Steam Guard prompt.
5. Wait for the completion message. The app checks the downloaded files against the selected version and creates `steam_appid.txt`.
6. Keep Steam running and signed in to the account that owns the game. Run `DOOMEternalx64vk.exe` from the download folder. You can also add that executable to your Steam library as a non-Steam game.

Choose **Verify and open folder** to check an existing copy. The app checks every required file's size and SHA-1 against local Steam manifests without signing in or changing any files. If manifests are missing or verification fails, the folder stays closed. Choose **Create a separate copy** to download the game to another folder.

To resume an interrupted download, pick **the same version and the same folder**. If the log names an unexpected file, move that file somewhere you want to keep it, or start in another empty folder.

<a id="existing"></a>

## Downpatch or upgrade an installation

Close the game and let Steam finish any updates. Leave space for the temporary download and a backup. The app manages the temporary folder automatically.

1. Choose **Downpatch** or **Upgrade**. The app will change the game in the folder shown. If the path is empty, click **Choose folder…**. To switch installations, click **Change folder…**. Select the folder containing `DOOMEternalx64vk.exe`. For a separate copy, use **Download All Files**.
2. Select the **Target version** and check the change at the top of the window, for example **Installed version 4.1 → Target version 1.1**. To copy matching files from a different installation, use **Reuse files from…** above. The game folder below stays selected.
3. Enter your Steam account name and password. Click **Downpatch** or **Upgrade** and confirm the current and target versions.
4. Wait for the completion message. With backups enabled, the app verifies the download, checks the installed version again, backs up the affected files and applies the patch.

EternalDownpatcher always checks files against Steam manifests. DepotDownloader also validates existing files when patching the game folder directly, resuming or repeating a download in the same folder, or downloading files again to repair them.

During a download or patch, the main button changes to **Cancel**. In the dark theme, it also turns red. After clicking it, wait for the log to confirm cancellation.

> [!WARNING]
> With **Back up files before patching** off, the app writes directly to the game folder. If interrupted, repeat the operation with the same folder and target version, keeping backups off. Once it finishes, earlier backups can no longer restore this installation.

<a id="steam"></a>

## Sign in to Steam

Use the account name you type when signing in to Steam. Your public profile name may be different. If Steam Guard sends an email or authenticator code, enter it in the window that opens. If Steam asks for mobile approval, confirm the sign-in in the Steam app. All eight game depots use the same DepotDownloader session.

<a id="settings"></a>

## Settings

Click the gear icon to open **Settings**. Click **OK** to save changes. Preferences are stored in `%APPDATA%\EternalDownpatcher\settings.json`.

- **Game Files** controls [backups](#support) and [file reuse](#reuse). **Back up files before patching** and **Reuse installed game files** are on by default.
- In **General**, choose the **Application language** and decide whether to remember the game folder and Steam account name separately. The snowflake toggles falling snow from December 15 through January 7. Use the sun or moon on the main window to switch themes.
- **Info** shows the app version and links to GitHub and Discord.

<a id="reuse"></a>

## File reuse

#### Reuse installed game files

In all three modes, **Reuse files from…** selects the first folder to check for matching files. The lower field is the destination. **Download All Files** creates a copy there. **Downpatch** and **Upgrade** modify the game there. Keep the two folders separate. To clear the preferred source, choose **Reuse files from… → Find matching files automatically**.

With **File source: Auto**, the app compares Steam libraries and known game folders before each operation. It starts with the folder likely to provide the most missing data for the selected version. Only files needed for this download or patch count. The estimate uses paths, sizes and locally available Steam manifests. The app checks other copies for any files still missing.

The window shows the folder being checked. **Output Log** lists the estimate, the files actually copied from each folder and what remains for Steam. The app verifies each file against the target SHA-1 before accepting it. A separate copy still needs space for the entire game.

#### How much data can I reuse?

These estimates use one complete installation of **DOOM Eternal 6.66r3.2** (Steam build **25216728**) as the only source for **Download All Files**, with drive scanning off.

| Target version | Reusable data | Share of target | Remaining file data |
|---|---:|---:|---:|
| 1.0 | 34.07 GB | 77.19% | 10.07 GB |
| 1.1 | 36.68 GB | 77.97% | 10.36 GB |
| 3.1 | 54.75 GB | 96.15% | 2.19 GB |
| 5.0 | 69.59 GB | 95.40% | 3.36 GB |
| 6.4 | 82.58 GB | 97.30% | 2.29 GB |

The percentage measures how much of the target version matches locally. Steam compression affects actual download size.

#### Search all local drives

Leave this off if the app already finds your copies. For an old copy outside Steam, enable **Settings → Game Files → Reuse installed game files → Search all local drives**. **Drives to skip** excludes selected drives.

**Download All Files** and **Downpatch** check folders that supplied matching files on earlier scans before searching the drives for missing files. **Upgrade** uses known game folders and skips the full scan.

<a id="support"></a>

## Restore a backup

Close the game and click **Restore Backup**. Choose the game folder if prompted, then select the whole `EternalDownpatcher_Backup_…` folder and check both paths before confirming. If you've patched several times, restore the newest backup first and work backwards.

**Settings → Game Files → Delete older backups** is off by default. After a successful patch, the app checks the active backup chain for that installation. If it contains at least three backups, it removes the two oldest. With three backups this leaves one restore step. Older, unrelated and already restored copies outside the chain are left alone.

Keep `eternaldownpatcher-backup.json` and the `files` subfolder together. Keep the game's `.DepotDownloader` folder too. It records which backup belongs to the installation. A backup restores replaced game files and removes files the patch added. Your saves and Steam profile are stored separately. If a patched file has since been edited, EternalDownpatcher stops the restore and names the file. Older backups support fewer checks. A backup without a manifest can't identify files added by the patch.

If a patch with backups enabled fails or is cancelled while replacing files, the app tries to put the originals back. If recovery fails, keep the backup folder shown in the error message.

<a id="updates"></a>

## Updates

#### EternalDownpatcher

If you're using **1.3.4**, follow the [installation steps](#start) to update manually. Starting with **2.0**, the app checks GitHub at startup. When a newer stable release is available, click the **green arrow** to download and install it. The app restarts after installation. **Upgrade** changes the game version only.

#### DepotDownloader

DepotDownloader is installed from GitHub when needed. The game catalog can specify a particular release. If it differs from the installed version, the app asks before switching, including when the selected version is older. Choose **OK** to install it or **Ignore** to keep the current version until the next prompt. If the check fails, you can keep using the installed downloader.

<a id="faq"></a>

## FAQ and troubleshooting

#### The download finished but the game won't launch. What should I share?

Keep Steam signed in and make sure you're launching the intended copy. Use the clipboard icon above the log, remove personal details and post the relevant lines in **DE Downpatcher Support** on the [Modern DOOM Speedrunning Discord](https://discord.gg/dtDa9VZ). Include the mode, game version, GPU, driver version and the exact error.

#### Why is the Upgrade list disabled?

Select a recognized installation first. If it already has the latest supported build, there is no newer version to select.

#### Why is my installation unrecognized?

Check that the folder contains `DOOMEternalx64vk.exe`. The app uses its size and, when needed, other files to identify the build. If Steam changed the game during a download, select the folder again. For an unknown or modified build, [download a separate copy](#separate).

#### The download seems stuck. What should I check?

Read **Output Log**, check for a Steam Guard prompt and verify your connection, login and free space. Verifying or copying large files can take several minutes on an HDD.

#### I'm getting a "The server is not reachable" error. What should I do?

This error may occur when Denuvo is unable to reach its activation servers.

Make sure Steam is running in online mode and check whether your firewall is blocking `DOOMEternalx64vk.exe`. If necessary, allow the executable through your firewall and click **Retry**.

> [!NOTE]
> This issue can occur even if all game files have been downloaded and verified successfully.
