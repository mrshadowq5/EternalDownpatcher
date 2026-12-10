using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EternalDownpatcher.WinForms;

public sealed partial class MainForm : Form
{
    #region Download and patch workflow

    private async void RestoreBackupButton_Click(object? sender, EventArgs e)
    {
        if (_isRunning)
        {
            return;
        }

        _versionDataCancellation?.Cancel();
        string? targetFolder = _doomRootFolder;
        if (string.IsNullOrWhiteSpace(targetFolder) || !IsValidDoomRootFolder(targetFolder))
        {
            targetFolder = SelectFolder("Select DOOM Eternal root folder to restore backup into");
            if (targetFolder is null) return;
            if (!IsValidDoomRootFolder(targetFolder))
            {
                ShowErrorKey("SelectedTargetFolderInvalid");
                return;
            }
        }

        string? backupFolder = SelectFolder("Select EternalDownpatcher backup folder", targetFolder);
        if (backupFolder is null) return;
        if (!Directory.Exists(backupFolder) || !Directory.EnumerateFileSystemEntries(backupFolder).Any())
        {
            ShowErrorKey("BackupFolderInvalid");
            return;
        }

        bool legacy = PatchBackup.RequiresLegacyConfirmation(backupFolder);
        if (!ConfirmRestore(backupFolder, targetFolder, legacy))
        {
            WriteLog("Restore backup cancelled.");
            return;
        }

        try
        {
            bool completeBackup = await RestoreBackupFilesAsync(backupFolder, targetFolder, allowLegacy: legacy);
            if (!completeBackup)
                WriteLog(L("LegacyBackupWarning"));
            WriteLog("Backup restored successfully.");
            ShowRestoreCompleted(completeBackup);
        }
        catch (Exception exception)
        {
            ShowErrorKey("RestoreBackupFailed", exception.Message);
        }
    }

    private async Task<bool> RestoreBackupFilesAsync(string backupFolder, string targetFolder, bool allowLegacy = false)
    {
        if (_isRunning)
            throw new InvalidOperationException("Another operation is already running.");

        _versionDataCancellation?.Cancel();
        // Create the window handle here so the restore worker can send updates to the UI thread
        _ = Handle;
        _isRestoringBackup = true;
        _doomRootFolder = targetFolder;
        _installedVersion = null;
        _installedExecutableSize = null;
        SetRunningState(true);
        _restoreProgressBar.Visible = true;
        _gameFolderStatusLabel.Text = L("RestorePreparing");
        ApplyStatusLabelColors(GetThemePalette(_isDarkTheme));
        WriteLog($"Restoring backup: {backupFolder}");
        WriteLog($"Restore target: {targetFolder}");
        bool reportFiles = true;
        var progress = new Progress<PatchBackup.RestoreProgress>(update =>
        {
            if (!reportFiles || !_isRestoringBackup || IsDisposed || Disposing) return;
            _gameFolderStatusLabel.Text = LF("RestoreProgress", update.CompletedFiles, update.TotalFiles);
            if (update.CurrentFile is not null) WriteLog(LF("RestoreCurrentFile", update.CurrentFile));
        });
        bool complete;
        try
        {
            complete = await PatchBackup.RestoreAsync(backupFolder, targetFolder, progress, allowLegacy);
        }
        finally
        {
            reportFiles = false;
            _gameFolderStatusLabel.Text = L("RestoreCheckingVersion");
            // A failed restore can also leave a different version on disk.
            try
            {
                _installedVersion = await Task.Run(() => DetectInstalledVersion(targetFolder));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                WriteLog($"{L("DetectVersionFailed")} {error.Message}");
            }
            finally
            {
                _isRestoringBackup = false;
                _restoreProgressBar.Visible = false;
                RefreshDownpatchVersions();
                ApplyLanguage();
                SetRunningState(false);
            }
        }
        TrackFolder(targetFolder, preferred: true);
        return complete;
    }

    private bool UpdateRequiredFieldsStatus(bool logMissingFields = false)
    {
        bool downloadAllFiles = _downloadAllFilesRadioButton.Checked;
        List<string> missingFields = [];
        if (_versionComboBox.SelectedItem is null)
        {
            missingFields.Add("MissingGameVersion");
        }

        if (string.IsNullOrWhiteSpace(_steamUsernameTextBox.Text))
        {
            missingFields.Add("MissingSteamLogin");
        }

        if (string.IsNullOrWhiteSpace(_steamPasswordTextBox.Text))
        {
            missingFields.Add("MissingSteamPassword");
        }

        if (!downloadAllFiles && string.IsNullOrWhiteSpace(_doomRootFolder))
        {
            missingFields.Add("MissingDoomRoot");
        }

        if (!IsDirectUpdate && string.IsNullOrWhiteSpace(_downpatchFolderTextBox.Text))
        {
            missingFields.Add(downloadAllFiles ? "MissingDownloadFolder" : "MissingPatchFolder");
        }

        bool ready = missingFields.Count == 0;
        if (_isRunning && !_isRestoringBackup)
            _requiredFieldsLabel.Text = L(_steamAccessConfirmed ? "SteamSignedInLabel" : "SteamSigningInLabel");
        else if (_upgradeRadioButton.Checked && _versionComboBox.Items.Count == 0 &&
            missingFields.All(key => key is "MissingGameVersion" or "MissingDoomRoot"))
            _requiredFieldsLabel.Text = ""; // The installation status already explains why Upgrade is unavailable.
        else
            _requiredFieldsLabel.Text = L(ready ? "Ready" : "RequiredFieldsMissing");
        ApplyStatusLabelColors(GetThemePalette(_isDarkTheme));
        if (!ready && logMissingFields)
        {
            string names = string.Join(", ", missingFields.Select(L));
            WriteLog("ERROR: " + LF("MissingPrefix", names));
        }
        return ready;
    }

    private async void StartButton_Click(object? sender, EventArgs e)
    {
        if (_isRunning)
        {
            if (!_isRestoringBackup && _operationCancellation is { IsCancellationRequested: false } operation)
            {
                operation.Cancel();
                UpdateActionButton();
                WriteLog("Cancelling operation.");
            }
            return;
        }
        await _startupDiscovery;
        await _selectionTask;
        if (!_selectionTask.IsCompleted || IsDisposed || Disposing || _readingFolders || _isRunning) return;
        bool upgrade = _upgradeRadioButton.Checked;
        LocalCopy[] copies = [];
        if (_userSettings.ReuseGameFiles && GetSelectedVersion() is { } requested &&
            (_discoveredFolders.Length > 0 || KnownFolders().Length > 0))
        {
            _readingFolders = true;
            Enabled = false;
            try
            {
                copies = await ReadCopiesAsync(requested);
                if (IsDisposed || Disposing) return;
                Enabled = true;
                if (_downloadAllFilesRadioButton.Checked && OfferExistingCopies(copies, requested)) return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                if (!IsDisposed && !Disposing) ShowError(error.Message);
                return;
            }
            finally
            {
                _readingFolders = false;
                if (!IsDisposed && !Disposing) Enabled = true;
            }
        }
        SaveAccountName();
        if (!UpdateRequiredFieldsStatus(logMissingFields: true))
        {
            return;
        }

        bool downloadAllFiles = _downloadAllFilesRadioButton.Checked;
        bool createBackup = _userSettings.CreateBackup;
        bool directUpdate = IsDirectUpdate;
        // Keep the same version data from the confirmation prompt through the download
        _versionDataCancellation?.Cancel();
        DownpatchVersion? selectedVersion = GetSelectedVersion();
        if (selectedVersion is null)
        {
            ShowErrorKey("SelectedVersionInvalid");
            return;
        }

        if (selectedVersion.ManifestIds.Length != DepotIds.Length)
        {
            ShowErrorKey("InvalidManifestData");
            return;
        }

        string? fileListPath = null;
        if (!downloadAllFiles)
        {
            DownpatchVersion? pending = FindPendingVersion(_doomRootFolder!);
            if (pending is not null && (!directUpdate || !pending.ManifestIds.SequenceEqual(selectedVersion.ManifestIds)))
            {
                ShowErrorKey("PendingDirectError", pending.DisplayName);
                return;
            }
            int installedIndex = _installedVersion is null ? -1 : GetVersionIndex(_installedVersion.Name);
            if (upgrade && pending is null && installedIndex < 0)
            {
                ShowErrorKey("UpgradeUnknown");
                return;
            }
            if (_installedVersion is null && !directUpdate)
            {
                ApplyLanguage();
                OfferFullDownloadForUnknownVersion();
                return;
            }

            int targetIndex = GetVersionIndex(selectedVersion.Name);
            if (targetIndex < 0 || (!directUpdate && installedIndex < 0))
            {
                ShowErrorKey("UnableCompareVersions");
                return;
            }

            if (pending is null && installedIndex >= 0 && !IsTargetInDirection(targetIndex, installedIndex))
            {
                ShowErrorKey(upgrade ? "TargetMustBeNewer" : "TargetMustBeOlder");
                return;
            }

        }

        if (!DepotDownloaderStartup.Prepare(GetAppWorkingFolder(), _userSettings)) return;
        string? depotDownloaderPath = FindDepotDownloaderPath();
        if (depotDownloaderPath is null)
        {
            ShowErrorKey("DepotDownloaderMissing");
            return;
        }

        string outputFolder;
        try
        {
            outputFolder = Path.GetFullPath(directUpdate ? _doomRootFolder! : _downpatchFolderTextBox.Text.Trim());
            if (directUpdate) PathSafety.RejectLinks(outputFolder);
            else
            {
                PathSafety.ValidateOutput(outputFolder, GetAppWorkingFolder(), _doomRootFolder);
                foreach (string known in _discoveredFolders.Concat(KnownFolders()).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!Directory.Exists(known))
                        continue;

                    if (downloadAllFiles && AreSameDirectory(outputFolder, known))
                        continue;

                    PathSafety.RequireSeparate(outputFolder, known);
                }
            }
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
            return;
        }

        string? doomRootFolder = null;
        if (!downloadAllFiles)
        {
            doomRootFolder = Path.GetFullPath(_doomRootFolder!);
            if (!IsUsableGameFolder(doomRootFolder))
            {
                ShowErrorKey("InvalidDoomRootFolder");
                return;
            }

            if (!directUpdate && AreSameDirectory(outputFolder, doomRootFolder))
            {
                ShowErrorKey("PatchFolderSameAsGame");
                return;
            }

            if (!directUpdate && IsSubdirectoryOf(doomRootFolder, outputFolder))
            {
                ShowErrorKey("DoomFolderInsidePatchFolder");
                return;
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(_doomRootFolder) && AreSameDirectory(outputFolder, _doomRootFolder))
            {
                ShowErrorKey("DownloadFolderSameAsRoot");
                return;
            }
        }

        bool reuseExistingOutput = false;
        if (!directUpdate && !PathSafety.TryPrepareOutput(outputFolder,
            () => ConfirmCreateFolder(downloadAllFiles),
            out reuseExistingOutput, out string? preparationError))
        {
            if (preparationError is null) WriteLog("Operation cancelled. Output folder was not created.");
            else ShowError(preparationError);
            return;
        }
        if (reuseExistingOutput)
        {
            try
            {
                if (!GameDownloadOperation.CanUseOutput(outputFolder, selectedVersion.ManifestIds, downloadAllFiles))
                {
                    ShowErrorKey("DownloadFolderIsDoomRoot");
                    return;
                }
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                ShowError(error.Message);
                return;
            }
            WriteLog(L("ReuseVerifiedDownload"));
        }

        if (!ConfirmDownload(selectedVersion, downloadAllFiles, createBackup, upgrade))
        {
            WriteLog("Operation cancelled before download.");
            return;
        }

        _operationCancellation = new CancellationTokenSource();
        bool validateFiles = _validateFilesCheckBox.Checked || reuseExistingOutput;
        DownpatchVersion? sourceVersion = downloadAllFiles ? null : _installedVersion;
        bool directFilesMayHaveChanged = false;
        SetRunningState(true);
        try
        {
            WriteLog($"Mode: {(downloadAllFiles ? "Download All Files" : upgrade ? "Upgrade" : "Patch existing install")}");
            WriteLog($"Selected version: {selectedVersion.DisplayName}");
            WriteLog($"DepotDownloader: {depotDownloaderPath}");
            if (downloadAllFiles)
            {
                WriteLog("Filelist: disabled");
                WriteLog($"Download folder: {outputFolder}");
            }
            else
            {
                WriteLog($"Patch files folder: {outputFolder}");
                WriteLog($"DOOM Eternal root folder: {doomRootFolder}");
            }

            if (directUpdate) WriteLog(L("DirectUpdateLog"));
            string username = _steamUsernameTextBox.Text.Trim(), password = _steamPasswordTextBox.Text;
            var planningTime = Stopwatch.StartNew();
            var manifests = new SteamManifestCache(SteamManifestCache.DefaultRoot,
                SteamManifestCache.FindExistingFolders(doomRootFolder, outputFolder)
                    .Concat(copies.SelectMany(copy => SteamManifestCache.FindExistingFolders(copy.Folder, outputFolder))),
                (requests, cacheFolder, token) => RunDepotDownloaderAsync(depotDownloaderPath,
                    requests.Select(request => request.DepotId).ToArray(), requests.Select(request => request.ManifestId).ToArray(),
                    null, false, false, username, password, rememberPassword: true, cacheFolder, token, manifestOnly: true));
            _gameFolderStatusLabel.Text = L("SteamSigningIn");
            UpdateRequiredFieldsStatus();
            WriteLog(_gameFolderStatusLabel.Text);
            try
            {
                await manifests.ConfirmSteamAccessAsync(selectedVersion.ManifestIds, _operationCancellation.Token);
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or InvalidDataException)
            {
                throw new InvalidOperationException(LF("SteamAccessFailed", error.Message), error);
            }
            _operationCancellation.Token.ThrowIfCancellationRequested();
            _steamAccessConfirmed = true;
            UpdateRequiredFieldsStatus();
            WriteLog(L("SteamAccessConfirmed"));

            if (doomRootFolder is not null)
            {
                // Steam or another tool may have changed the installation since it was selected.
                var catalog = _versions.ToArray();
                var current = await Task.Run(() =>
                {
                    var version = IdentifyVersion(doomRootFolder, catalog, out long? size);
                    return (version, size);
                }, _operationCancellation.Token);
                _operationCancellation.Token.ThrowIfCancellationRequested();
                _installedExecutableSize = current.size;
                if (current.version?.Name != sourceVersion?.Name)
                {
                    _installedVersion = current.version;
                    RefreshDownpatchVersions();
                    throw new InvalidOperationException(L("SourceVersionChanged"));
                }
            }

            bool stagedRollback = !downloadAllFiles && !upgrade && createBackup;
            ManifestSelection? selection = null;
            _gameFolderStatusLabel.Text = L("ManifestPlanning");
            WriteLog(L("ManifestPlanning"));
            string[] required = selectedVersion.BuildId is null ? ["DOOMEternalx64vk.exe"] :
                ["DOOMEternalx64vk.exe", "launcher/idTechLauncher.exe", "launcher/resources/app.asar"];
            try
            {
                bool interrupted = doomRootFolder is not null && FindPendingVersion(doomRootFolder) is not null;
                selection = await ManifestRollbackPlanner.PrepareAsync(manifests,
                    downloadAllFiles || interrupted ? null : sourceVersion?.ManifestIds,
                    selectedVersion.ManifestIds, downloadAllFiles ? null : doomRootFolder, required,
                    message => WriteLogThreadSafe(LF("ManifestSourceFallback", message)), _operationCancellation.Token,
                    deferRetainedHashes: stagedRollback);
                if (selection.Files.Length == selection.TargetFiles.Length)
                    WriteLog(LF("FullVersionSize", selection.TargetFiles.Length, selection.TargetBytes / 1_000_000_000d));
                else
                    WriteLog(LF("ManifestSelectionLog", selection.Files.Length, selection.TargetFiles.Length,
                        selection.SelectedBytes / 1_000_000_000d));
            }
            catch (Exception error) when (downloadAllFiles && !reuseExistingOutput && !_operationCancellation.IsCancellationRequested &&
                error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                WriteLog(LF("ManifestTargetFallback", error.Message));
            }
            _operationCancellation.Token.ThrowIfCancellationRequested();
            ApplyLanguage();
            _gameFolderStatusLabel.Text = L("CheckingOutputFolder");
            WriteLog(_gameFolderStatusLabel.Text);
            var filesToApply = selection?.Files.ToList();
            if (selectedVersion.BuildId is not null) filesToApply?.Add(VersionReceiptName);
            var plan = new GameDownloadPlan(downloadAllFiles, createBackup, validateFiles, outputFolder, doomRootFolder,
                selectedVersion.ManifestIds, filesToApply);

            WriteLog($"Planning and Steam access: {planningTime.Elapsed:g}");
            var verifiedStamps = createBackup && !downloadAllFiles
                ? new Dictionary<string, PatchBackup.FileStamp>(StringComparer.OrdinalIgnoreCase) : null;
            var matchingSources = copies.Where(copy => copy.Version?.ManifestIds.SequenceEqual(selectedVersion.ManifestIds) == true)
                .Select(copy => copy.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);

            async Task FetchFilesAsync(string folder, string[]? remaining, bool verifyExisting, CancellationToken token)
            {
                if (_userSettings.ReuseGameFiles && selection is not null)
                {
                    var ordered = copies.OrderByDescending(c => c.Version?.ManifestIds.SequenceEqual(selectedVersion.ManifestIds) == true)
                        .ThenByDescending(c => string.Equals(c.Folder, _doomRootFolder, StringComparison.OrdinalIgnoreCase));
                    var sources = ordered.Select(c => c.Folder).Where(path => !PathSafety.Contains(folder, path) && !PathSafety.Contains(path, folder));
                    var targets = selection.TargetFiles;
                    if (remaining is not null)
                    {
                        var needed = remaining.ToHashSet(StringComparer.OrdinalIgnoreCase);
                        targets = targets.Where(file => needed.Contains(file.Path)).ToArray();
                    }
                    var reuseTime = Stopwatch.StartNew();
                    var reused = await ReuseLocalFilesAsync(sources, folder, targets, token, matchingSources,
                        reuseDestination: directUpdate || upgrade || reuseExistingOutput, searchDrives: _userSettings.SearchAllLocalDrives && !upgrade, inPlace: directUpdate);
                    WriteLog($"Local file reuse: {reuseTime.Elapsed:g}");
                    WriteLog(LF("ReusedCount", reused.Paths.Count, reused.Bytes / 1_000_000_000d));
                    var missing = targets.Where(file => !reused.Paths.Contains(file.Path)).ToArray();
                    WriteLog(LF("RemainingAfterReuse", missing.Length, missing.Sum(file => file.Size) / 1_000_000_000d));
                    if (upgrade || reused.Paths.Count != 0) remaining = missing.Select(file => file.Path).ToArray();
                }
                if (remaining is { Length: 0 }) return;
                if (remaining is not null)
                {
                    fileListPath ??= Path.Combine(Path.GetTempPath(), "EternalDownpatcher-" + Guid.NewGuid().ToString("N") + ".filelist.txt");
                    await File.WriteAllLinesAsync(fileListPath, remaining, new System.Text.UTF8Encoding(false), token);
                    WriteLog($"Filelist: {fileListPath}");
                }
                token.ThrowIfCancellationRequested();
                _gameFolderStatusLabel.Text = L("StartingSteamDownload");
                WriteLog(_gameFolderStatusLabel.Text);
                var downloadTime = Stopwatch.StartNew();
                await RunDepotDownloaderAsync(depotDownloaderPath, DepotIds, selectedVersion.ManifestIds,
                    fileListPath, fileListPath is not null, verifyExisting, username,
                    password, rememberPassword: true, folder, token);
                WriteLog($"Steam transfer: {downloadTime.Elapsed:g}");
            }

            directFilesMayHaveChanged = directUpdate;
            GameDownloadResult completed = await GameDownloadOperation.ExecuteAsync(plan,
                async (folder, verifyExisting, token) =>
                {
                    if (downloadAllFiles && selection is not null)
                        await Task.Run(() => GameDownloadOperation.VerifyStandaloneContents(folder, selection, VersionReceiptName, token), token);
                    await FetchFilesAsync(folder, downloadAllFiles ? null : selection!.Files, verifyExisting, token);
                },
                async (folder, token) =>
                {
                    var verificationTime = Stopwatch.StartNew();
                    // DepotDownloader can finish with a depot missing, so verification still needs all the target manifests
                    if (selection is null)
                    {
                        SteamManifest[] target = await manifests.SnapshotAsync(selectedVersion.ManifestIds, token);
                        selection = await Task.Run(() => ManifestRollbackPlanner.Compare(null, target, null, required, token), token);
                    }
                    _gameFolderStatusLabel.Text = L("VerifyingDownload");
                    WriteLog(L("VerifyingDownload"));
                    Action<int, int, string> verificationProgress =
                        (count, total, path) => WriteLogThreadSafe(LF("VerifyDownloadFile", count, total, path));
                    if (stagedRollback)
                    {
                        var repairs = await DownloadedPayload.VerifyStagedRollbackAsync(doomRootFolder!, folder, selection,
                            async paths =>
                            {
                                verificationTime.Stop();
                                await FetchFilesAsync(folder, paths, true, token);
                                verificationTime.Start();
                                _gameFolderStatusLabel.Text = L("VerifyingDownload");
                                WriteLog(_gameFolderStatusLabel.Text);
                            }, token, verificationProgress, verifiedStamps, WriteLogThreadSafe);
                        filesToApply!.AddRange(repairs);
                    }
                    else
                    {
                        await Task.Run(() => directUpdate || downloadAllFiles
                            ? DownloadedPayload.VerifyInstallationAsync(folder, selection, token, verificationProgress, WriteLogThreadSafe)
                            : DownloadedPayload.VerifyAsync(folder, selection, token, verificationProgress, verifiedStamps, WriteLogThreadSafe), token);
                        if (downloadAllFiles)
                            await Task.Run(() => GameDownloadOperation.VerifyStandaloneContents(folder, selection, VersionReceiptName, token), token);
                        else if (!directUpdate)
                            await Task.Run(() => DownloadedPayload.VerifyRetainedAsync(doomRootFolder!, selection, token), token);
                    }
                    await Task.Run(() =>
                    {
                        string downloadedExe = Path.Combine(folder, "DOOMEternalx64vk.exe");
                        if (!long.TryParse(selectedVersion.Size, out long expectedSize) || new FileInfo(downloadedExe).Length != expectedSize)
                            throw new InvalidOperationException(L(directUpdate ? "DirectExecutableMismatch" : "DownloadedExecutableMismatch"));
                        SaveVersionReceipt(folder, selectedVersion, token);
                    }, token);
                    WriteLog($"Verification: {verificationTime.Elapsed:g}");
                },
                () =>
                {
                    _installedVersion = DetectInstalledVersion(doomRootFolder!);
                    if (_installedVersion is null || _installedVersion.Name != sourceVersion!.Name)
                        throw new InvalidOperationException(L("SourceVersionChanged"));
                }, WriteLogThreadSafe, count =>
                {
                    if (count % 100 == 0) WriteLogThreadSafe($"Copied files: {count}");
                }, _operationCancellation.Token, verifiedStamps);
            WriteLog("Download completed.");
            if (downloadAllFiles)
            {
                TrackFolder(outputFolder, preferred: false);
                WriteLog("steam_appid.txt created.");
                WriteLog("Download All Files completed successfully.");
                Dialogs.ShowInformation(this, "Download All Files completed successfully.");
                return;
            }
            int copiedFiles = completed.AppliedFiles;
            _installedVersion = DetectInstalledVersion(doomRootFolder!);
            RefreshDownpatchVersions();
            ApplyLanguage();
            if (directUpdate) WriteLog("Direct update completed in the selected game folder.");
            else WriteLog($"Completed. Files copied: {copiedFiles}");
            string success = upgrade ? LF("UpgradeDone", selectedVersion.DisplayName) : "Downpatch completed successfully.";
            WriteLog(success);
            Dialogs.ShowInformation(this, success);
        }
        catch (OperationCanceledException)
        {
            WriteLog("Operation cancelled.");
            if (directUpdate && FindPendingVersion(doomRootFolder!) is not null) WriteLog(L("DirectInterrupted"));
        }
        catch (Exception exception)
        {
            WriteLog($"ERROR: {exception.Message}");
            string message = directUpdate && FindPendingVersion(doomRootFolder!) is not null
                ? exception.Message + "\n\n" + L("DirectInterrupted") : exception.Message;
            Dialogs.ShowError(this, message);
        }
        finally
        {
            if (fileListPath is not null)
            {
                try { File.Delete(fileListPath); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            _steamAccessConfirmed = false;
            _operationCancellation?.Dispose();
            _operationCancellation = null;
            if (directFilesMayHaveChanged && doomRootFolder is not null)
            {
                try { _installedVersion = DetectInstalledVersion(doomRootFolder); }
                catch (Exception) { _installedVersion = null; }
                RefreshDownpatchVersions();
            }
            SetRunningState(false);
            if (!IsDisposed && !Disposing) ApplyLanguage();
        }
    }

    private async Task<(HashSet<string> Paths, long Bytes)> ReuseLocalFilesAsync(IEnumerable<string> sources, string folder,
        ManifestFile[] targets, CancellationToken token, IReadOnlySet<string> matchingSources, bool reuseDestination, bool searchDrives, bool inPlace)
    {
        _gameFolderStatusLabel.Text = L("CheckingLocalFiles");
        WriteLog(_gameFolderStatusLabel.Text);
        var clock = Stopwatch.StartNew();
        long nextUiUpdate = 0, nextLog = 0;
        bool active = true;
        IProgress<LocalFileProgress> ui = new Progress<LocalFileProgress>(file =>
        {
            if (!active || token.IsCancellationRequested || Disposing || IsDisposed) return;
            double fraction = file.Size == 0 ? 1 : (double)file.Bytes / file.Size;
            string message = LF(file.Copying ? "CopyingLocalFile" : "CheckingLocalFile", fraction, file.Path);
            _gameFolderStatusLabel.Text = message;
            if (clock.ElapsedMilliseconds >= nextLog)
            {
                WriteLog(message);
                nextLog = clock.ElapsedMilliseconds + 5000;
            }
        });

        void Report(LocalFileProgress file)
        {
            long now = clock.ElapsedMilliseconds;
            if (now < nextUiUpdate) return;
            nextUiUpdate = now + 400;
            ui.Report(file);
        }

        string[] paths = sources.ToArray();
        string[] remembered = _userSettings.DriveSearchFolders ?? [];
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IProgress<string> driveProgress = new Progress<string>(root =>
        {
            if (!active || token.IsCancellationRequested || Disposing || IsDisposed) return;
            _gameFolderStatusLabel.Text = LF("SearchingDrive", root);
            WriteLog(_gameFolderStatusLabel.Text);
        });
        try
        {
            return await Task.Run(() => DownloadedPayload.ReuseFromCopiesAsync(paths, folder, targets, token, Report,
                reuseDestination, searchDrives ? DownloadedPayload.LocalDriveRoots(_userSettings.ExcludedDrives) : null, driveProgress.Report, inPlace,
                matchingSources, remembered, path => found.Add(path)), token);
        }
        finally
        {
            active = false;
            if (found.Count > 0)
            {
                var folders = found.Concat(remembered).Distinct(StringComparer.OrdinalIgnoreCase).Take(256).ToArray();
                if (!folders.SequenceEqual(remembered, StringComparer.OrdinalIgnoreCase))
                {
                    _userSettings.DriveSearchFolders = folders;
                    if (!_saveSettings(_userSettings)) WriteLog(L("SettingsSaveFailed"));
                }
            }
        }
    }

    private Task SelectInstallationAsync(string selectedPath, bool manual) =>
        _selectionTask = InspectSelectionAsync(selectedPath, manual, ++_selectionRequest);

    private async Task InspectSelectionAsync(string selectedPath, bool manual, int request)
    {
        try
        {
            // A catalog update can arrive while a large launcher file is being hashed.
            while (!IsDisposed && !Disposing && request == _selectionRequest)
            {
                int revision = _catalogRevision;
                var versions = _versions.ToArray();
                var result = await Task.Run(() =>
                {
                    var found = IdentifyVersion(selectedPath, versions, out var size);
                    var pending = size is null ? GameDownloadOperation.ReadPending(selectedPath) : null;
                    bool usable = size.HasValue || (pending is not null && versions.Any(v => v.ManifestIds.SequenceEqual(pending)));
                    return (found, size, usable);
                });
                if (IsDisposed || Disposing || request != _selectionRequest || _isRunning) return;
                if (revision != _catalogRevision) continue;
                if (!result.usable)
                {
                    if (manual) ShowErrorKey("InvalidFolderNoExe");
                    return;
                }
                _doomRootFolder = selectedPath;
                _installedVersion = result.found;
                _installedExecutableSize = result.size;
                if (manual) TrackFolder(selectedPath, preferred: true);
                break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            if (!IsDisposed && !Disposing && request == _selectionRequest)
            {
                if (manual) ShowError(error.Message);
                else WriteLog(error.Message);
            }
            return;
        }
        if (IsDisposed || Disposing || request != _selectionRequest) return;
        if (_installedVersion is null)
        {
            _gameFolderStatusLabel.Text = L("RootSelectedButVersionNotDetected");
            ApplyStatusLabelColors(GetThemePalette(_isDarkTheme));
            RefreshDownpatchVersions();
            WriteLog($"DOOM Eternal folder: {selectedPath}");
            if (manual && _patchExistingRadioButton.Checked && !IsDirectUpdate && FindPendingVersion(selectedPath) is null) OfferFullDownloadForUnknownVersion();
            ApplyLanguage();
            return;
        }

        _gameFolderStatusLabel.Text = string.Format(L("RootSelected"), _installedVersion.DisplayName);
        ApplyStatusLabelColors(GetThemePalette(_isDarkTheme));
        WriteLog($"DOOM Eternal folder: {selectedPath}");
        WriteLog($"Installed DOOM Eternal version: {_installedVersion.DisplayName}");
        RefreshDownpatchVersions();
        ApplyLanguage();
    }

    private bool IsDirectUpdate => !_downloadAllFilesRadioButton.Checked && !_userSettings.CreateBackup;

    private DownpatchVersion? FindPendingVersion(string folder)
    {
        string[]? manifests = GameDownloadOperation.ReadPending(folder);
        return manifests is null ? null : _versions.FirstOrDefault(version => version.ManifestIds.SequenceEqual(manifests));
    }

    private bool IsUsableGameFolder(string folder) => IsValidDoomRootFolder(folder) || FindPendingVersion(folder) is not null;

    private void UpdateBackupMode()
    {
        bool direct = IsDirectUpdate;
        _selectGameFolderButton.Enabled = !_isRunning && (!_downloadAllFilesRadioButton.Checked || _userSettings.ReuseGameFiles);
        if (direct)
        {
            if (_savedOutputFolder is null)
            {
                _savedOutputFolder = _downpatchFolderTextBox.Text;
                _savedValidateFiles = _validateFilesCheckBox.Checked;
            }
            _downpatchFolderTextBox.Text = _doomRootFolder ?? "";
            _validateFilesCheckBox.Checked = true;
        }
        else if (_savedOutputFolder is not null)
        {
            _downpatchFolderTextBox.Text = _savedOutputFolder;
            _savedOutputFolder = null;
            _validateFilesCheckBox.Checked = _savedValidateFiles;
        }
        if (_downloadAllFilesRadioButton.Checked) _validateFilesCheckBox.Checked = false;
        _downpatchFolderTextBox.ReadOnly = direct;
        _downpatchFolderTextBox.Enabled = !_isRunning;
        _selectDownpatchFolderButton.Enabled = !_isRunning && !direct;
        _validateFilesCheckBox.Enabled = !_isRunning && !_downloadAllFilesRadioButton.Checked && !direct;
        if (direct) _folderLabel.Text = L("DirectGameFolder");
    }

    private void SetRunningState(bool isRunning)
    {
        _isRunning = isRunning;
        UpdateActionButton();
        _selectDownpatchFolderButton.Enabled = !isRunning;
        UpdateVersionPicker();
        _steamUsernameTextBox.Enabled = !isRunning;
        _steamPasswordTextBox.Enabled = !isRunning;
        _downloadAllFilesRadioButton.Enabled = !isRunning;
        _patchExistingRadioButton.Enabled = !isRunning;
        _upgradeRadioButton.Enabled = !isRunning;
        _validateFilesCheckBox.Enabled = !isRunning && !_downloadAllFilesRadioButton.Checked;
        _restoreBackupButton.Enabled = !isRunning;
        _openOutputFolderButton.Enabled = !isRunning;
        _themeToggleButton.Enabled = !isRunning;
        _settingsButton.Enabled = !isRunning;
        RefreshAppUpdateButton();
        UpdateBackupMode();
    }

    private void DownloadMode_CheckedChanged(object? sender, EventArgs e)
    {
        if (sender is not RadioButton { Checked: true }) return;
        bool standalone = _downloadAllFilesRadioButton.Checked;
        if (standalone)
        {
            _folderLabel.Text = L("DownloadFolder");
            _validateFilesCheckBox.Checked = false;
            _validateFilesCheckBox.Enabled = false;
            _gameFolderStatusLabel.Text = L("DownloadAllFilesStatus");
            ApplyStatusLabelColors(GetThemePalette(_isDarkTheme));
            WriteLog("Download All Files mode enabled.");
        }
        else
        {
            _folderLabel.Text = L("PatchFilesFolder");
            _validateFilesCheckBox.Enabled = !_isRunning;
            _selectGameFolderButton.Enabled = !_isRunning;
            if (_doomRootFolder is null)
            {
                _gameFolderStatusLabel.Text = L("RootNotSelected");
            }
            else if (_installedVersion is not null)
            {
                _gameFolderStatusLabel.Text = string.Format(L("RootSelected"), _installedVersion.DisplayName);
            }

            ApplyStatusLabelColors(GetThemePalette(_isDarkTheme));
            WriteLog(_upgradeRadioButton.Checked ? L("UpgradeEnabled") : "Patch existing install mode enabled.");
        }

        RefreshDownpatchVersions();
        ApplyLanguage();
    }

    #endregion

    #region Versions and file lists

    private void LoadVersions()
    {
        string? cachedFolder = VersionDataCache.FindCurrentFolder(VersionDataCache.CacheRoot);
        string[] folders = [Path.Combine(GetAppWorkingFolder(), "data"), Path.Combine(AppContext.BaseDirectory, "data"), cachedFolder ?? ""];
        foreach (string folder in folders.Where(folder => !string.IsNullOrEmpty(folder)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(Path.Combine(folder, "versions.json")))
                continue;
            try
            {
                ApplyVersionData(folder);
            }
            catch (Exception exception)
            {
                WriteLog(LF("LoadVersionsFailed", exception.Message));
            }
        }

        if (_versions.Count > 0) return;

        // The startup check can fetch the catalog if the bundled copy is missing
        _startButton.Enabled = false;
        WriteLog(L("VersionsJsonNotFound"));
    }

    private bool ApplyVersionData(string folder)
    {
        string path = Path.Combine(folder, "versions.json");
        List<DownpatchVersion> versions = ReadVersionsJson(path);
        // Several builds share an executable, so use their manifests to recognize them even after a rename
        HashSet<string> incomingSnapshots = versions.Select(version => string.Join(",", version.ManifestIds)).ToHashSet(StringComparer.Ordinal);
        if (_versions.Any(version => !incomingSnapshots.Contains(string.Join(",", version.ManifestIds))))
        {
            WriteLog(L("VersionDataOlder"));
            return false;
        }
        // Keep verified rollback lists for matching builds when an older catalog leaves them out
        for (int index = 0; index < versions.Count; index++)
        {
            DownpatchVersion incoming = versions[index];
            DownpatchVersion? known = _versions.FirstOrDefault(version => version.ManifestIds.SequenceEqual(incoming.ManifestIds));
            var lists = (incoming.VerifiedRollbackFileLists ?? []).ToList();
            foreach (VerifiedRollbackFileList list in known?.VerifiedRollbackFileLists ?? [])
                if (!lists.Any(existing => existing.SourceManifestIds.SequenceEqual(list.SourceManifestIds))) lists.Add(list);
            versions[index] = incoming with
            {
                // Reuse the known label when an older catalog leaves it blank
                DisplayLabel = incoming.DisplayLabel ?? known?.DisplayLabel,
                VerifiedRollbackFileLists = lists.ToArray()
            };
        }
        if (versions.Select(version => version.DisplayName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != versions.Count)
            throw new InvalidDataException("Duplicate version display names.");
        _versionDataFolder = Path.GetFullPath(folder);
        _versions.Clear();
        _versions.AddRange(versions);
        _catalogRevision++;
        if (_installedVersion is not null)
            _installedVersion = _versions.FirstOrDefault(v => v.ManifestIds.SequenceEqual(_installedVersion.ManifestIds));
        if (_doomRootFolder is not null && _selectionTask.IsCompleted && !_isRunning)
            _ = SelectInstallationAsync(_doomRootFolder, manual: false);
        RefreshDownpatchVersions();
        ApplyLanguage();
        WriteLog(LF("LoadedVersionsLog", _versions.Count));
        WriteLog(LF("VersionsSourceLog", path));
        return true;
    }

    private async Task UpdateVersionDataAsync(Func<CancellationToken, Task<string>>? refreshVersionData = null)
    {
        if (_versionDataCancellation is not null || IsDisposed || Disposing)
            return;
        using CancellationTokenSource cancellation = new();
        _versionDataCancellation = cancellation;
        WriteLog(L("CheckingVersionData"));
        try
        {
            string folder = await (refreshVersionData ?? DownloadVersionDataAsync)(cancellation.Token);
            // The request can be cancelled while its result waits on the UI thread
            if (cancellation.IsCancellationRequested || _isRunning || IsDisposed || Disposing)
                return;
            if (ApplyVersionData(folder))
                WriteLog(L("VersionDataReady"));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Starting a download or closing the window ends this catalog check
        }
        catch (Exception exception)
        {
            if (cancellation.IsCancellationRequested || IsDisposed || Disposing)
                return;
            string reason = exception is OperationCanceledException ? L("VersionDataCancelled") : exception.Message;
            WriteLog(LF("VersionDataFallback", reason));
            if (_versions.Count == 0)
                ShowErrorKey("VersionsJsonNotFound");
        }
        finally
        {
            if (ReferenceEquals(_versionDataCancellation, cancellation))
                _versionDataCancellation = null;
        }
    }

    private static async Task<string> DownloadVersionDataAsync(CancellationToken cancellationToken)
    {
        using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"EternalDownpatcher/{AppVersion}");
        return await VersionDataCache.RefreshAsync(VersionDataCache.CacheRoot, client, cancellationToken).ConfigureAwait(false);
    }

    private void EnsureDefaultVersionSelection()
    {
        if (_versionComboBox.Items.Count <= 0)
        {
            _versionComboBox.SelectedIndex = -1;
            return;
        }

        if (_versionComboBox.SelectedIndex >= 0)
        {
            return;
        }

        DownpatchVersion? defaultVersion = _versionComboBox.Items.Cast<DownpatchVersion>()
            .FirstOrDefault(version => version.Name == "1.1");
        int defaultIndex = defaultVersion is null ? -1 : _versionComboBox.Items.IndexOf(defaultVersion);
        _versionComboBox.SelectedIndex = defaultIndex >= 0 ? defaultIndex : 0;
    }

    private string? FindVersionsJsonPath()
    {
        return _versionDataFolder is null ? null : Path.Combine(_versionDataFolder, "versions.json");
    }

    private static List<DownpatchVersion> ReadVersionsJson(string path, bool strict = false)
    {
        string json = File.ReadAllText(path);
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement versionsElement;
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            versionsElement = document.RootElement;
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("versions", out JsonElement nestedVersions))
        {
            versionsElement = nestedVersions;
        }
        else
        {
            throw new InvalidOperationException("versions.json has unsupported structure.");
        }

        List<DownpatchVersion> versions = [];
        foreach (JsonElement element in versionsElement.EnumerateArray())
        {
            string? name = GetStringProperty(element, "name", "version", "versionName");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (!TryGetProperty(element, out JsonElement manifestIdsElement, "manifestIds", "manifests"))
            {
                continue;
            }

            if (manifestIdsElement.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            List<string> manifestIds = [];
            foreach (JsonElement manifestIdElement in manifestIdsElement.EnumerateArray())
            {
                if (manifestIdElement.ValueKind == JsonValueKind.String)
                {
                    string? manifestId = manifestIdElement.GetString();
                    if (!string.IsNullOrWhiteSpace(manifestId))
                    {
                        manifestIds.Add(manifestId.Trim());
                    }
                }
                else if (manifestIdElement.ValueKind == JsonValueKind.Number)
                {
                    manifestIds.Add(manifestIdElement.GetRawText());
                }
            }

            if (manifestIds.Count != DepotIds.Length)
            {
                continue;
            }

            string size = GetStringProperty(element, "size") ?? "";
            string? displayName = null;
            if (element.TryGetProperty("displayName", out JsonElement label))
            {
                if (label.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(label.GetString()))
                    throw new InvalidDataException("Invalid version display name.");
                displayName = label.GetString()!.Trim();
                if (displayName.Length > 80 || displayName.Any(char.IsControl))
                    throw new InvalidDataException("Invalid version display name.");
            }
            DetectionFile[] detectionFiles = [];
            if (element.TryGetProperty("detectionFiles", out JsonElement detection))
            {
                if (detection.ValueKind != JsonValueKind.Array || detection.GetArrayLength() > 8)
                    throw new InvalidDataException("Invalid build detection files.");
                detectionFiles = detection.EnumerateArray().Select(file => new DetectionFile(
                    GetStringProperty(file, "path") ?? "", GetStringProperty(file, "size") ?? "",
                    GetStringProperty(file, "sha1") ?? "")).ToArray();
                foreach (DetectionFile file in detectionFiles)
                {
                    ValidateFileListPath(file.Path);
                    if (!long.TryParse(file.Size, out long fileSize) || fileSize <= 0 ||
                        !Regex.IsMatch(file.Sha1, @"\A[0-9a-fA-F]{40}\z"))
                        throw new InvalidDataException("Invalid build detection fingerprint.");
                }
            }
            string? buildId = GetStringProperty(element, "buildId");
            if (buildId is not null && (!ulong.TryParse(buildId, out ulong build) || build == 0))
                throw new InvalidDataException("Invalid Steam build ID.");
            VerifiedRollbackFileList[] verifiedLists = [];
            if (element.TryGetProperty("verifiedRollbackFileLists", out JsonElement listData))
            {
                if (listData.ValueKind != JsonValueKind.Array || listData.GetArrayLength() > 64)
                    throw new InvalidDataException("Invalid verified rollback lists.");
                verifiedLists = listData.Deserialize<VerifiedRollbackFileList[]>(new JsonSerializerOptions
                { PropertyNameCaseInsensitive = true }) ?? [];
                HashSet<string> sources = new(StringComparer.Ordinal);
                foreach (VerifiedRollbackFileList list in verifiedLists)
                {
                    if (list is null || list.SourceManifestIds is not { Length: 8 } ||
                        list.SourceManifestIds.Any(id => !ulong.TryParse(id, out ulong value) || value == 0) ||
                        !sources.Add(string.Join(",", list.SourceManifestIds)) ||
                        list.Files is not { Length: > 0 and <= 32768 })
                        throw new InvalidDataException("Invalid verified rollback pair.");
                    HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
                    foreach (string file in list.Files)
                    {
                        if (file is null) throw new InvalidDataException("Missing verified rollback path.");
                        ValidateFileListPath(file);
                        if (!paths.Add(file.Replace('\\', '/')))
                            throw new InvalidDataException("Duplicate verified rollback path.");
                    }
                    if (!paths.Contains("DOOMEternalx64vk.exe"))
                        throw new InvalidDataException("Verified rollback must include the game executable.");
                }
            }
            versions.Add(new DownpatchVersion(name.Trim(), displayName, size.Trim(), manifestIds.ToArray(),
                element.TryGetProperty("requiresCompleteFileList", out JsonElement completeFileList) &&
                completeFileList.ValueKind == JsonValueKind.True, buildId, detectionFiles, verifiedLists));
        }

        if (versions.Count == 0)
        {
            throw new InvalidOperationException("No valid versions were found in versions.json.");
        }

        if (strict)
        {
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> displayNames = new(StringComparer.OrdinalIgnoreCase);
            if (versions.Count != versionsElement.GetArrayLength())
                throw new InvalidDataException("versions.json contains incomplete version entries.");
            foreach (DownpatchVersion version in versions)
            {
                if (!Regex.IsMatch(version.Name, @"\A(?:[0-9]+(?:\.[0-9]+)*|Build [0-9]+)\z") || !names.Add(version.Name) ||
                    !displayNames.Add(version.DisplayName) ||
                    !long.TryParse(version.Size, out long size) || size <= 0 ||
                    version.ManifestIds.Any(id => !ulong.TryParse(id, out ulong value) || value == 0))
                    throw new InvalidDataException($"Invalid version metadata: {version.Name}");
            }
        }

        return versions;
    }

    internal static void PrepareVersionDataUpdate(string incomingFolder, string previousFolder)
    {
        string incomingPath = Path.Combine(incomingFolder, "versions.json");
        List<DownpatchVersion> incoming = ReadVersionsJson(incomingPath, strict: true);
        List<DownpatchVersion> previous = ReadVersionsJson(Path.Combine(previousFolder, "versions.json"), strict: true);
        HashSet<string> snapshots = incoming.Select(version => string.Join(",", version.ManifestIds)).ToHashSet(StringComparer.Ordinal);
        if (previous.Any(version => !snapshots.Contains(string.Join(",", version.ManifestIds))))
            throw new InvalidDataException("The downloaded catalog omits previously cached versions.");

        // Copy known labels into the new catalog so they survive a restart, even for builds added after release
        JsonNode document = JsonNode.Parse(File.ReadAllText(incomingPath))!;
        JsonArray entries = document as JsonArray ?? document["versions"]!.AsArray();
        bool changed = false;
        for (int index = 0; index < incoming.Count; index++)
        {
            if (incoming[index].DisplayLabel is not null) continue;
            DownpatchVersion? known = previous.FirstOrDefault(version => version.ManifestIds.SequenceEqual(incoming[index].ManifestIds));
            if (known?.DisplayLabel is null) continue;
            entries[index]!["displayName"] = known.DisplayLabel;
            changed = true;
        }
        if (changed)
        {
            File.WriteAllText(incomingPath, document.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            ValidateVersionDataFolder(incomingFolder);
        }
    }

    internal static void ValidateVersionDataFolder(string folder)
    {
        string jsonPath = PathSafety.Resolve(folder, "versions.json");
        if (!File.Exists(jsonPath) || new FileInfo(jsonPath).Length > 1024 * 1024)
            throw new InvalidDataException("Missing or oversized versions.json.");
        List<DownpatchVersion> versions = ReadVersionsJson(jsonPath, strict: true);
        IEnumerable<string> requiredLists = versions.Skip(1).Where(version => !version.RequiresCompleteFileList).Select(version => version.Name);
        // The launch version uses a separate rollback list
        if (versions.Any(version => version.Name == "1.0"))
            requiredLists = requiredLists.Append("1.1.0");
        foreach (string name in requiredLists.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string path = PathSafety.Resolve(folder, name + ".txt");
            if (!File.Exists(path) || new FileInfo(path).Length > 1024 * 1024)
                throw new InvalidDataException($"Missing or oversized filelist: {name}.txt");
            string[] files = ReadFileListEntries(path).ToArray();
            if (files.Length == 0)
                throw new InvalidDataException($"Empty filelist: {name}.txt");
            foreach (string file in files)
                ValidateFileListPath(file);
        }
    }

    private static void ValidateFileListPath(string file)
    {
        // These paths are relative to the game folder, so we can check their syntax without opening any game files
        string[] parts = file.Split(['/', '\\']);
        if (string.IsNullOrWhiteSpace(file) || Path.IsPathRooted(file) ||
            parts.Any(part => part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new InvalidDataException($"Invalid filelist path: {file}");
    }

    private void RefreshDownpatchVersions()
    {
        string? selectedBefore = GetSelectedVersion()?.Name;
        _versionComboBox.Items.Clear();
        DownpatchVersion? pending = _doomRootFolder is null ? null : FindPendingVersion(_doomRootFolder);
        if (!_downloadAllFilesRadioButton.Checked && pending is not null)
        {
            _versionComboBox.Items.Add(pending);
            _versionComboBox.SelectedIndex = 0;
        }
        else if (_downloadAllFilesRadioButton.Checked || (!_upgradeRadioButton.Checked && _installedVersion is null))
        {
            foreach (DownpatchVersion version in _versions) _versionComboBox.Items.Add(version);
            RestoreVersionSelection(selectedBefore);
        }
        else if (_installedVersion is not null && (!_upgradeRadioButton.Checked || _doomRootFolder is not null))
        {
            int installedIndex = GetVersionIndex(_installedVersion.Name);
            if (installedIndex >= 0)
                for (int i = 0; i < _versions.Count; i++)
                    if (IsTargetInDirection(i, installedIndex)) _versionComboBox.Items.Add(_versions[i]);
            RestoreVersionSelection(selectedBefore);
            WriteLog($"Detected installed version: {_installedVersion.DisplayName}");
            WriteLog($"Available target versions: {_versionComboBox.Items.Count}");
        }
        UpdateVersionPicker();
    }

    private void UpdateVersionPicker()
    {
        bool enabled = !_isRunning && (!_upgradeRadioButton.Checked ||
            (_doomRootFolder is not null && _versionComboBox.Items.Count > 0));
        if (!enabled && _versionComboBox.DroppedDown) _versionComboBox.DroppedDown = false;
        _versionComboBox.Enabled = enabled;
        ApplyVersionPickerColors(GetThemePalette(_isDarkTheme));
    }

    private bool IsTargetInDirection(int target, int installed) =>
        _upgradeRadioButton.Checked ? target > installed : target < installed;

    private int GetVersionIndex(string versionName)
    {
        return _versions.FindIndex(version => string.Equals(version.Name, versionName, StringComparison.OrdinalIgnoreCase));
    }

    private void RestoreVersionSelection(string? name)
    {
        _versionComboBox.SelectedItem = _versionComboBox.Items.Cast<DownpatchVersion>()
            .FirstOrDefault(version => string.Equals(version.Name, name, StringComparison.OrdinalIgnoreCase));
        EnsureDefaultVersionSelection();
    }

    private DownpatchVersion? DetectInstalledVersion(string doomRootFolder)
    {
        var found = IdentifyVersion(doomRootFolder, _versions, out _installedExecutableSize);
        WriteLogThreadSafe($"DOOM Eternal folder: {doomRootFolder}");
        if (_installedExecutableSize is long size) WriteLogThreadSafe($"Executable size: {size} bytes");
        return found;
    }

    private static DownpatchVersion? IdentifyVersion(string doomRootFolder, IEnumerable<DownpatchVersion> versions, out long? executableSize)
    {
        string exePath = Path.Combine(doomRootFolder, "DOOMEternalx64vk.exe");
        executableSize = null;
        if (!File.Exists(exePath))
        {
            return null;
        }

        long exeSize = new FileInfo(exePath).Length;
        executableSize = exeSize;
        DownpatchVersion[] candidates = versions.Where(version =>
            long.TryParse(version.Size, out long size) && size == exeSize).ToArray();
        if (candidates.Length <= 1)
            return candidates.SingleOrDefault();

        // Trust a download receipt only while its recorded files still match the installation
        DownpatchVersion? receiptVersion = DetectReceiptVersion(doomRootFolder, candidates);
        if (receiptVersion is not null) return receiptVersion;
        Dictionary<string, string?> hashes = new(StringComparer.OrdinalIgnoreCase);
        string? FileHash(string relative)
        {
            if (hashes.TryGetValue(relative, out string? cached)) return cached;
            try
            {
                using FileStream file = File.OpenRead(PathSafety.Resolve(doomRootFolder, relative));
                return hashes[relative] = Convert.ToHexString(SHA1.HashData(file));
            }
            catch (IOException) { return hashes[relative] = null; }
            catch (UnauthorizedAccessException) { return hashes[relative] = null; }
        }
        DownpatchVersion[] matches = candidates.Where(version => version.DetectionFiles is { Length: > 0 } &&
            version.DetectionFiles.All(file => string.Equals(FileHash(file.Path), file.Sha1, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (matches.Length == 1) return matches[0];
        DownpatchVersion? steamVersion = DetectSteamSnapshot(doomRootFolder, candidates.Where(version => version.DetectionFiles is not { Length: > 0 }).ToArray());
        if (steamVersion is not null) return steamVersion;
        return null;
    }

    private static readonly string[] ReceiptPaths = ["DOOMEternalx64vk.exe", "launcher/idTechLauncher.exe", "launcher/resources/app.asar"];
    private const string VersionReceiptName = "eternaldownpatcher-version.json";

    private static DownpatchVersion? DetectReceiptVersion(string folder, DownpatchVersion[] candidates)
    {
        try
        {
            string path = PathSafety.Resolve(folder, VersionReceiptName);
            if (!File.Exists(path) || new FileInfo(path).Length > 16 * 1024) return null;
            VersionReceipt? receipt = JsonSerializer.Deserialize<VersionReceipt>(File.ReadAllText(path));
            if (receipt is not { FormatVersion: 1, Files.Length: 3, ManifestIds.Length: 8 } ||
                receipt.Files.Any(file => file is null) || !receipt.Files.Select(file => file.Path).SequenceEqual(ReceiptPaths)) return null;
            DownpatchVersion? version = candidates.FirstOrDefault(candidate => candidate.ManifestIds.SequenceEqual(receipt.ManifestIds));
            if (version is null) return null;
            foreach (ReceiptFile file in receipt.Files)
            {
                string filePath = PathSafety.Resolve(folder, file.Path);
                if (!File.Exists(filePath) || new FileInfo(filePath).Length != file.Size) return null;
                using FileStream input = File.OpenRead(filePath);
                if (!string.Equals(Convert.ToHexString(SHA256.HashData(input)), file.Sha256, StringComparison.OrdinalIgnoreCase)) return null;
            }
            return version;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        { return null; }
    }

    private static void SaveVersionReceipt(string folder, DownpatchVersion version, CancellationToken cancellationToken)
    {
        if (version.BuildId is null) return;
        ReceiptFile[] files = ReceiptPaths.Select(relative =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = PathSafety.Resolve(folder, relative);
            using FileStream input = File.OpenRead(path);
            return new ReceiptFile(relative, input.Length, Convert.ToHexString(SHA256.HashData(input)));
        }).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        File.WriteAllText(PathSafety.Resolve(folder, VersionReceiptName),
            JsonSerializer.Serialize(new VersionReceipt(1, version.ManifestIds, files)));
    }

    private static DownpatchVersion? DetectSteamSnapshot(string folder, DownpatchVersion[] candidates)
    {
        try
        {
            DirectoryInfo? common = Directory.GetParent(Path.GetFullPath(folder));
            if (common is null || !common.Name.Equals("common", StringComparison.OrdinalIgnoreCase) || common.Parent is null) return null;
            string path = PathSafety.Resolve(common.Parent.FullName, "appmanifest_782330.acf");
            if (!File.Exists(path) || new FileInfo(path).Length > 1024 * 1024) return null;
            string text = File.ReadAllText(path);
            string installDir = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
            if (!string.Equals(installDir, Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), StringComparison.OrdinalIgnoreCase)) return null;
            // Use InstalledDepots so staged downloads can't affect the detected version
            Match installed = Regex.Match(text, "\"InstalledDepots\"\\s*\\{(?<body>(?:[^{}]|\\{[^{}]*\\})*)\\}");
            if (!installed.Success) return null;
            Dictionary<string, string> manifests = Regex.Matches(installed.Groups["body"].Value,
                "\"(?<depot>[0-9]+)\"\\s*\\{[^{}]*?\"manifest\"\\s*\"(?<manifest>[0-9]+)\"[^{}]*\\}")
                .ToDictionary(match => match.Groups["depot"].Value, match => match.Groups["manifest"].Value);
            DownpatchVersion[] matches = candidates.Where(version => DepotIds.Select((depot, i) =>
                manifests.TryGetValue(depot.ToString(), out string? manifest) && manifest == version.ManifestIds[i]).All(match => match)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        { return null; }
    }

    private string BuildGeneratedFileListPath(DownpatchVersion targetVersion)
    {
        int targetIndex = GetVersionIndex(targetVersion.Name);
        int installedIndex = _installedVersion is null ? -1 : GetVersionIndex(_installedVersion.Name);
        if (targetIndex < 0) throw new InvalidOperationException("Target version was not found in versions list.");
        if (!IsDirectUpdate && installedIndex < 0) throw new InvalidOperationException(L("InstalledVersionNotDetected"));
        DownpatchVersion? pending = _doomRootFolder is null ? null : FindPendingVersion(_doomRootFolder);
        if (pending is not null && (!IsDirectUpdate || !pending.ManifestIds.SequenceEqual(targetVersion.ManifestIds)))
            throw new InvalidOperationException(LF("PendingDirectError", pending.DisplayName));
        if (pending is null && installedIndex >= 0 && targetIndex >= installedIndex)
            throw new InvalidOperationException(L("TargetMustBeOlder"));
        if (RequiresCompleteFileList(targetVersion))
        {
            string completePath = Path.Combine(GetAppWorkingFolder(), "filelist.txt");
            File.WriteAllText(completePath, "regex:.*" + Environment.NewLine);
            WriteLog(L(IsDirectUpdate ? "DirectTargetCheck" : "CompleteTargetDownloadWarning"));
            return completePath;
        }

        if (FindVerifiedRollbackFileList(targetVersion) is VerifiedRollbackFileList verified)
        {
            string path = Path.Combine(GetAppWorkingFolder(), "filelist.txt");
            // Write paths with forward slashes to match DepotDownloader
            File.WriteAllLines(path, verified.Files.OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                .Select(file => "regex:^" + Regex.Escape(file.Replace('\\', '/')) + "$"));
            WriteLog(LF("VerifiedRollbackFiles", verified.Files.Length));
            return path;
        }

        HashSet<string> aggregatedFiles = new(StringComparer.OrdinalIgnoreCase);
        List<string> includedFileLists = [];
        WriteLog($"Target version: {targetVersion.DisplayName}");
        WriteLog($"Installed version: {_installedVersion!.DisplayName}");
        if (string.Equals(targetVersion.Name, "1.0", StringComparison.OrdinalIgnoreCase) && FindRawFileListPath("1.1.0") is not null)
        {
            includedFileLists.Add("1.1.0");
        }

        for (int i = targetIndex + 1; i <= installedIndex; i++)
        {
            includedFileLists.Add(_versions[i].Name);
        }

        WriteLog("Included filelists:");
        foreach (string intermediateName in includedFileLists)
        {
            string? fileListPath = FindRawFileListPath(intermediateName);
            if (fileListPath is null)
            {
                throw new InvalidOperationException($"Filelist for intermediate version {intermediateName} was not found.");
            }

            int addedFromThisFile = 0;
            foreach (string file in ReadFileListEntries(fileListPath))
            {
                if (aggregatedFiles.Add(file))
                {
                    addedFromThisFile++;
                }
            }

            WriteLog($"- {intermediateName}: {addedFromThisFile} new entries");
        }

        if (aggregatedFiles.Count == 0)
        {
            throw new InvalidOperationException("Generated filelist is empty.");
        }

        string generatedFileListPath = Path.Combine(GetAppWorkingFolder(), "filelist.txt");
        using StreamWriter writer = new(generatedFileListPath, false);
        foreach (string file in aggregatedFiles.OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
        {
            writer.WriteLine("regex:" + Regex.Escape(file));
        }

        WriteLog($"Generated filelist: {generatedFileListPath}");
        WriteLog($"Generated filelist entries: {aggregatedFiles.Count}");
        return generatedFileListPath;
    }

    private VerifiedRollbackFileList? FindVerifiedRollbackFileList(DownpatchVersion targetVersion)
    {
        if (_installedVersion is null ||
            (_doomRootFolder is not null && FindPendingVersion(_doomRootFolder) is not null)) return null;
        return targetVersion.VerifiedRollbackFileLists?.FirstOrDefault(list =>
            list.SourceManifestIds.SequenceEqual(_installedVersion.ManifestIds));
    }

    private bool RequiresCompleteFileList(DownpatchVersion targetVersion)
    {
        if (IsDirectUpdate && (_installedVersion is null || _installedVersion.Name == targetVersion.Name ||
            (_doomRootFolder is not null && FindPendingVersion(_doomRootFolder) is not null))) return true;
        if (_installedVersion is null || FindVerifiedRollbackFileList(targetVersion) is not null) return false;
        int target = GetVersionIndex(targetVersion.Name);
        int installed = GetVersionIndex(_installedVersion.Name);
        return target >= 0 && installed > target && _versions.Skip(target + 1).Take(installed - target)
            .Any(version => version.RequiresCompleteFileList);
    }

    private static IEnumerable<string> ReadFileListEntries(string fileListPath)
    {
        string text = File.ReadAllText(fileListPath);
        string[] entries = text.Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string entry in entries)
        {
            string file = entry.Trim();
            if (string.IsNullOrWhiteSpace(file))
            {
                continue;
            }

            if (file.StartsWith("regex:", StringComparison.OrdinalIgnoreCase))
            {
                file = file["regex:".Length..];
            }

            yield return file;
        }
    }

    private string? FindRawFileListPath(string versionName)
    {
        string[] dataFolders = _versionDataFolder is null ? [] : [_versionDataFolder];
        string[] wantedNames = [versionName, versionName + ".txt"];
        foreach (string dataFolder in dataFolders)
        {
            if (!Directory.Exists(dataFolder))
            {
                continue;
            }

            foreach (string wantedName in wantedNames)
            {
                string directPath = Path.Combine(dataFolder, wantedName);
                if (File.Exists(directPath))
                {
                    return Path.GetFullPath(directPath);
                }
            }

            foreach (string file in Directory.EnumerateFiles(dataFolder))
            {
                string fileName = Path.GetFileName(file);
                foreach (string wantedName in wantedNames)
                {
                    if (string.Equals(fileName, wantedName, StringComparison.OrdinalIgnoreCase))
                    {
                        return Path.GetFullPath(file);
                    }
                }
            }
        }

        return null;
    }

    private static string? GetStringProperty(JsonElement element, params string[] names)
    {
        foreach (string name in names)
        {
            if (!element.TryGetProperty(name, out JsonElement property))
            {
                continue;
            }

            return property.ValueKind switch
            {
                JsonValueKind.String => property.GetString(),
                JsonValueKind.Number => property.GetRawText(),
                _ => null
            };
        }

        return null;
    }

    private static bool TryGetProperty(JsonElement element, out JsonElement value, params string[] names)
    {
        foreach (string name in names)
        {
            if (element.TryGetProperty(name, out value))
            {
                return true;
            }
        }

        value = default;
        return false;
    }

    private DownpatchVersion? GetSelectedVersion()
    {
        return _versionComboBox.SelectedItem as DownpatchVersion;
    }

    private sealed record DetectionFile(string Path, string Size, string Sha1);
    private sealed record ReceiptFile(string Path, long Size, string Sha256);
    private sealed record VersionReceipt(int FormatVersion, string[] ManifestIds, ReceiptFile[] Files);
    private sealed record VerifiedRollbackFileList(string[] SourceManifestIds, string[] Files);
    // Name identifies the build and its file list, while DisplayName is what the player sees
    private sealed record DownpatchVersion(string Name, string? DisplayLabel, string Size, string[] ManifestIds, bool RequiresCompleteFileList = false,
        string? BuildId = null, DetectionFile[]? DetectionFiles = null, VerifiedRollbackFileList[]? VerifiedRollbackFileLists = null)
    {
        public string DisplayName => DisplayLabel ?? Name;
        public override string ToString() => DisplayName;
    }

    #endregion

    #region Files and folders

    private void OpenOutputFolderButton_Click(object? sender, EventArgs e)
    {
        string folder = _downpatchFolderTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        if (!Directory.Exists(folder))
        {
            ShowErrorKey("OutputFolderDoesNotExist");
            return;
        }

        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    internal static string GetAppWorkingFolder()
    {
        string current = Environment.CurrentDirectory;
        if (File.Exists(Path.Combine(current, "DEDownpatcher.WinForms.csproj")) &&
            PathSafety.Contains(current, AppContext.BaseDirectory))
        {
            return current;
        }

        return AppContext.BaseDirectory;
    }

    private static string GetDefaultPatchFilesFolder()
    {
        return Path.Combine(GetAppWorkingFolder(), "DOWNPATCH_FILES");
    }

    private static bool IsValidDoomRootFolder(string folder)
    {
        return Directory.Exists(folder) && File.Exists(Path.Combine(folder, "DOOMEternalx64vk.exe"));
    }

    private static bool AreSameDirectory(string first, string second)
    {
        string firstFull = NormalizeDirectoryPath(first);
        string secondFull = NormalizeDirectoryPath(second);
        return string.Equals(firstFull, secondFull, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSubdirectoryOf(string possibleChild, string possibleParent)
    {
        string child = NormalizeDirectoryPath(possibleChild);
        string parent = NormalizeDirectoryPath(possibleParent);
        return child.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeDirectoryPath(string path)
    {
        return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }

    #endregion
}

#region GitHub version data cache

internal static class VersionDataCache
{
    internal const string ArchiveUrl = "https://codeload.github.com/mrshadowq5/EternalDownpatcher/zip/refs/heads/main";
    private const int MaxArchiveBytes = 32 * 1024 * 1024;
    private const int MaxMetadataBytes = 8 * 1024 * 1024;
    private const int MaxFileBytes = 1024 * 1024;

    internal static string CacheRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EternalDownpatcher", "version-data");

    internal static string? FindCurrentFolder(string cacheRoot)
    {
        try
        {
            string pointer = PathSafety.Resolve(cacheRoot, "current.txt");
            if (!File.Exists(pointer) || new FileInfo(pointer).Length > 100)
                return null;
            string name = File.ReadAllText(pointer).Trim();
            if (!Regex.IsMatch(name, @"\Asnapshot-[0-9a-f]{32}\z"))
                return null;
            string folder = PathSafety.Resolve(cacheRoot, name);
            MainForm.ValidateVersionDataFolder(folder);
            return folder;
        }
        catch (Exception)
        {
            // Fall back to the bundled catalog if the cache can't be read
            return null;
        }
    }

    internal static async Task<string> RefreshAsync(string cacheRoot, HttpClient client, CancellationToken cancellationToken)
    {
        // Fetch one archive so every file comes from the same commit
        using HttpResponseMessage response = await client.GetAsync(ArchiveUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxArchiveBytes)
            throw new InvalidDataException("The GitHub archive is too large.");
        using MemoryStream download = new();
        using (Stream network = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await CopyLimitedAsync(network, download, MaxArchiveBytes, cancellationToken).ConfigureAwait(false);
        download.Position = 0;
        using ZipArchive archive = new(download, ZipArchiveMode.Read);
        ZipArchiveEntry[] versionEntries = archive.Entries.Where(entry =>
            Regex.IsMatch(entry.FullName, @"\A[^/]+/data/versions\.json\z")).ToArray();
        if (versionEntries.Length != 1)
            throw new InvalidDataException("The GitHub archive must contain data/versions.json.");
        string prefix = versionEntries[0].FullName[..^"versions.json".Length];
        ZipArchiveEntry[] entries = archive.Entries.Where(entry =>
            entry.FullName.StartsWith(prefix, StringComparison.Ordinal) &&
            entry.FullName == prefix + entry.Name &&
            (entry.Name == "versions.json" || Regex.IsMatch(entry.Name, @"\A[0-9]+(?:\.[0-9]+)*\.txt\z"))).ToArray();
        if (entries.Length > 512 || entries.Sum(entry => entry.Length) > MaxMetadataBytes ||
            entries.Select(entry => entry.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Length)
            throw new InvalidDataException("The GitHub metadata exceeds its limits or contains duplicate files.");

        PathSafety.RejectLinks(cacheRoot);
        Directory.CreateDirectory(cacheRoot);
        string staging = Path.Combine(cacheRoot, "staging-" + Guid.NewGuid().ToString("N"));
        string pointerTemp = Path.Combine(cacheRoot, "current-" + Guid.NewGuid().ToString("N") + ".tmp");
        string? uncommittedSnapshot = null;
        try
        {
            Directory.CreateDirectory(staging);
            foreach (ZipArchiveEntry entry in entries)
            {
                if (entry.Length > MaxFileBytes)
                    throw new InvalidDataException($"Metadata file is too large: {entry.Name}");
                // Use the checked file name and ignore the folders in the archive
                using Stream input = entry.Open();
                using FileStream output = new(Path.Combine(staging, entry.Name), FileMode.CreateNew, FileAccess.Write);
                await CopyLimitedAsync(input, output, MaxFileBytes, cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            MainForm.ValidateVersionDataFolder(staging);
            string? current = FindCurrentFolder(cacheRoot);
            if (current is not null)
            {
                // Compare the update with the saved catalog before switching to it
                MainForm.PrepareVersionDataUpdate(staging, current);
                if (Fingerprint(current).SequenceEqual(Fingerprint(staging)))
                    return current;
            }

            string name = "snapshot-" + Guid.NewGuid().ToString("N");
            string snapshot = Path.Combine(cacheRoot, name);
            Directory.Move(staging, snapshot);
            uncommittedSnapshot = snapshot;
            await File.WriteAllTextAsync(pointerTemp, name, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            string pointer = PathSafety.Resolve(cacheRoot, "current.txt");
            // Make the new catalog active once all its files have passed validation
            File.Move(pointerTemp, pointer, overwrite: true);
            uncommittedSnapshot = null;
            return snapshot;
        }
        finally
        {
            TryDeleteTemporary(staging);
            if (uncommittedSnapshot is not null)
                TryDeleteTemporary(uncommittedSnapshot);
            try { File.Delete(pointerTemp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static byte[] Fingerprint(string folder)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string file in Directory.EnumerateFiles(folder).OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(file) + "\0"));
            hash.AppendData(File.ReadAllBytes(file));
        }
        return hash.GetHashAndReset();
    }

    private static async Task CopyLimitedAsync(Stream input, Stream output, int limit, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[64 * 1024];
        int total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += count;
            if (total > limit)
                throw new InvalidDataException("The downloaded data exceeds its size limit.");
            await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
        }
    }

    private static void TryDeleteTemporary(string folder)
    {
        try
        {
            PathSafety.RejectLinks(folder);
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (InvalidOperationException) { }
    }
}

#endregion

#region Installations


public sealed partial class MainForm
{
    private readonly HashSet<string> _sessionFolders = new(StringComparer.OrdinalIgnoreCase);
    private string[] _discoveredFolders = [];
    private bool _readingFolders;
    private Task _startupDiscovery = Task.CompletedTask;
    private Task _selectionTask = Task.CompletedTask;
    private int _selectionRequest;
    private int _catalogRevision;

    private string[] KnownFolders() => _sessionFolders
        .Concat(_userSettings.RememberGameFolder ? _userSettings.KnownGameFolders ?? [] : [])
        .Append(_userSettings.RememberGameFolder ? _userSettings.GameFolder : "").Append(_doomRootFolder ?? "").Where(path => !string.IsNullOrWhiteSpace(path))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private async Task RefreshDiscoveredFoldersAsync()
    {
        var known = KnownFolders();
        var paths = await Task.Run(() => SteamGameFolders.Find(SteamGameFolders.DefaultRoots(), known));
        if (IsDisposed || Disposing) return;
        _discoveredFolders = paths;
    }

    private async Task DiscoverAtStartupAsync()
    {
        int initialRequest = _selectionRequest;
        await RefreshDiscoveredFoldersAsync();
        if (IsDisposed || Disposing || _isRunning || _readingFolders || initialRequest != _selectionRequest) return;
        string? remembered = _userSettings.RememberGameFolder ? _userSettings.GameFolder : null;
        if (!string.IsNullOrWhiteSpace(remembered) && Path.IsPathFullyQualified(remembered))
        {
            await SelectInstallationAsync(remembered, manual: false);
            if (IsDisposed || Disposing || _isRunning || _readingFolders || _doomRootFolder is not null ||
                _selectionRequest != initialRequest + 1) return;
        }
        ApplyLanguage();
    }

    private void TrackFolder(string path, bool preferred)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        _sessionFolders.Add(path);
        if (!_userSettings.RememberGameFolder) return;
        var known = (_userSettings.KnownGameFolders ?? []).Append(path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (known.Length == (_userSettings.KnownGameFolders?.Length ?? 0) &&
            (!preferred || string.Equals(path, _userSettings.GameFolder, StringComparison.OrdinalIgnoreCase))) return;
        _userSettings.KnownGameFolders = known;
        if (preferred) _userSettings.GameFolder = path;
        if (!_saveSettings(_userSettings)) WriteLog(L("SettingsSaveFailed"));
    }

    private sealed record LocalCopy(string Folder, DownpatchVersion? Version);

    private async Task<LocalCopy[]> ReadCopiesAsync(DownpatchVersion? requested = null)
    {
        await RefreshDiscoveredFoldersAsync();
        var versions = _versions.ToArray();
        var folders = _discoveredFolders;
        return await Task.Run(() => folders.Select(folder =>
        {
            try
            {
                // Only an exact version match can offer an offline shortcut before signing in.
                if (requested is not null && long.TryParse(requested.Size, out long size) &&
                    new FileInfo(Path.Combine(folder, "DOOMEternalx64vk.exe")).Length != size)
                    return new LocalCopy(folder, null);
                var version = GameDownloadOperation.HasPending(folder) ? null : IdentifyVersion(folder, versions, out _);
                return new LocalCopy(folder, version);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            { return new LocalCopy(folder, null); }
        }).ToArray());
    }

}

#endregion

#region SteamGameFolders


internal static class SteamGameFolders
{
    internal static string[] DefaultRoots()
    {
        var roots = new List<string>();
        foreach (var (key, value) in new[] {
            (@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"),
            (@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath") })
        {
            try { if (Registry.GetValue(key, value, null) is string path) roots.Add(path); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        }
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
        return roots.ToArray();
    }

    private static string ReadMetadata(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.Exists && file.Length <= 2 * 1024 * 1024) return File.ReadAllText(file.FullName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return "";
    }

    internal static string[] Find(IEnumerable<string> roots, IEnumerable<string> known)
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var games = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots.Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            libraries.Add(root);
            foreach (string location in new[] { "steamapps", "config" })
            {
                string vdf = ReadMetadata(Path.Combine(root, location, "libraryfolders.vdf"));
                foreach (Match pair in Regex.Matches(vdf, @"""(?:path|\d+)""\s+""([^""\r\n]+)""", RegexOptions.IgnoreCase))
                {
                    string library = pair.Groups[1].Value.Replace(@"\\", @"\");
                    if (Path.IsPathFullyQualified(library)) libraries.Add(library);
                }
            }
        }
        foreach (string library in libraries)
        {
            string apps = Path.Combine(library, "steamapps");
            string manifest = ReadMetadata(Path.Combine(apps, "appmanifest_782330.acf"));
            string dir = Regex.Match(manifest, @"""installdir""\s+""([^""\r\n]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
            if (dir is "" or "." or ".." || dir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
            Add(Path.Combine(apps, "common", dir));
        }
        foreach (string path in known) Add(path);
        return games.Order(StringComparer.OrdinalIgnoreCase).ToArray();

        void Add(string? path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return;
                string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                if (File.Exists(PathSafety.Resolve(folder, "DOOMEternalx64vk.exe"))) games.Add(folder);
            }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
        }
    }
}

#endregion
