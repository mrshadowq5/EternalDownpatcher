# How to download or downpatch DOOM Eternal

[English](DOCUMENTATION.md) · [Русский](ru/DOCUMENTATION-RU.md) · [Español](es/DOCUMENTATION-ES.md) · [Project README](../README.md)

[Choose a mode](#start) · [Download a separate copy](#separate) · [Downpatch an installation](#existing) · [Steam sign-in](#steam) · [Restore files and get help](#support)

<a id="start"></a>

## Choose a mode

To try an older version and keep playing your current one, choose **Download All Files**. You'll get a second copy in its own folder. To change the version of a game you already have installed, choose **Downpatch**. The app starts in **Download All Files** mode on every launch.

Choose **Upgrade** to move a recognized installation to a newer build. The game-folder picker lists Steam installations and known copies. With **Reuse installed game files** enabled in **Settings → Game Files**, Upgrade and Download All Files check those copies for matching files before downloading.

You'll need an internet connection, a Steam account that owns DOOM Eternal and disk space for the download. Before patching an installation, close the game, let Steam finish any updates and leave room for a backup.

On startup, EternalDownpatcher creates the `DOWNPATCH_FILES` folder if it's missing. It uses DepotDownloader to fetch game files and installs it from GitHub if needed. You can cancel setup or retry a failed download. Later, if there's a downloader update, the app shows the versions, release date, notes and a link to the release. Choose **OK** to install it. **Ignore** or closing the window puts it off until the next launch. If you're downloading the game, the prompt waits until you're done. If the update check fails, you can keep using the installed downloader.

<a id="separate"></a>

## Download a separate copy

1. Choose **Download All Files** and pick a **Game Version**. This works even if you haven't installed the game yet.
2. Choose an empty **Download Folder** for this copy. Enter your Steam account name and password, click **Download** and complete any Steam Guard prompt.
3. Wait for the completion message. The app checks the downloaded files against the selected version and creates `steam_appid.txt`.
4. Keep Steam running and signed in to the account that owns the game. Run `DOOMEternalx64vk.exe` from the download folder. You can also add that executable to your Steam library as a non-Steam game.

To resume an interrupted download, pick **the same version and the same folder**. If the log names an unexpected file, move that file somewhere you want to keep it, or start in another empty folder.

<a id="existing"></a>

## Downpatch an installation

1. Choose **Downpatch**, click **Select game folder** and open the folder containing `DOOMEternalx64vk.exe`. Once the app recognizes the installed version, pick an older one from the list.
2. **Settings → Game Files → Back up files before patching** is on by default. For your first patch with 1.3.4, choose an empty **Patch Files Folder**, such as `DOWNPATCH_FILES`. Keep the game and patch folders separate, with neither inside the other. You can reuse a patch folder prepared by 1.3.4 for later versions. If the app declines an old folder that already contains files, pick a fresh one.
3. Enter your Steam account name and password. Click **Downpatch**, check the details and confirm. The app verifies the download and the installed version, backs up the files it's about to replace and applies the patch. Wait for the completion message.

Turning off **Back up files before patching** makes the downloader write directly to the game folder. If that update stops partway through, run it again with the same target version and backups still off. Once a direct update finishes, Restore Backup can no longer use backups made before that update.

**Validate files** asks DepotDownloader to run an extra check, which can take longer. It stays on for direct updates. In Download All Files mode the checkbox is disabled. During a download or patch, the main button turns red and changes to **Cancel**. After clicking it, wait for the log to confirm cancellation.

<a id="steam"></a>

## Sign in to Steam

Both modes use the account name you type when signing in to Steam. Your public profile name may be different. If Steam Guard sends an email or authenticator code, enter it in the window that opens. If Steam asks for mobile approval, confirm the sign-in in the Steam app. All eight game depots use the same DepotDownloader session.

To fill in your account name on startup, open **Settings → Game Files**, turn on **Remember Steam account name** and click **OK**. To clear it, turn the option off and click **OK** again. Enter your password each session. When upgrading from an older release, the app clears obsolete sign-in fields from its settings and keeps your language, theme and backup choices. DepotDownloader manages its own Steam session. Steam Guard may ask you to sign in again on a later download.

<a id="support"></a>

## Restore a backup

Close the game and click **Restore Backup**. Choose the game folder if prompted, then select the whole `EternalDownpatcher_Backup_…` folder and check both paths before confirming. If you've patched several times, restore the newest backup first and work backwards.

Keep `eternaldownpatcher-backup.json` and the `files` subfolder together. Keep the game's `.DepotDownloader` folder too. It records which backup belongs to the installation. A backup restores replaced game files and removes files the patch added. Your saves and Steam profile are stored separately. If a patched file has since been edited, 1.3.4 stops the restore and names the file. Older backups support fewer checks. A backup without a manifest can't identify files added by the patch.

If a patch with backups enabled fails or is cancelled while replacing files, the app tries to put the originals back. If recovery fails, keep the backup folder shown in the error message.

### If you get stuck

- **The app can't identify the installed version.** Check that the selected folder contains `DOOMEternalx64vk.exe`. The app looks up its size in the version catalog and checks other files when needed. You can download a separate copy if your build is unknown or modified. If Steam updated the game during a patch download, select the game folder again.
- **The download has stopped.** Read the last few log lines and check for a Steam Guard request. Check your sign-in details, connection and free disk space.
- **The download finished but the game won't run.** Click the clipboard icon above the log. The app masks the password and Steam Guard codes you entered. In the **DE Downpatcher Support** thread, include the game version, GPU, driver version and what happens when you launch it. [Modern DOOM Speedrunning Discord](https://discord.gg/dtDa9VZ)
