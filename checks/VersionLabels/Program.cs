using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using EternalDownpatcher.WinForms;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;

internal static class Checks
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
    private static int _assertions;

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--check-release", var archive])
        {
            AppUpdateChecks.CheckReleaseArchiveAsync(archive).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--fixture-auth"])
        {
            Console.Write("Enter account password for test: ");
            Console.Out.Flush();
            string? password = Console.ReadLine();
            Console.Error.Write("STEAM GUARD! Please enter the auth code sent to the email at tester@example.invalid: ");
            Console.Error.Flush();
            string? emailCode = Console.ReadLine();
            Console.Error.Write("STEAM GUARD! Please enter your 2-factor auth code from your authenticator app: ");
            Console.Error.Flush();
            string? deviceCode = Console.ReadLine();
            Console.Error.WriteLine($"test echo [{password}] [{emailCode}] [{deviceCode}]");
            Environment.ExitCode = 17;
            return;
        }
        string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
        Environment.CurrentDirectory = root;
        string data = Path.Combine(root, "data");
        string scratch = Path.Combine(root, "checks", "VersionLabels", "obj", "fixtures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        string launchFolder = Directory.CreateDirectory(Path.Combine(scratch, "shortcut")).FullName;
        Directory.CreateDirectory(Path.Combine(launchFolder, "data"));
        try
        {
            Environment.CurrentDirectory = launchFolder;
            Assert(MainForm.GetAppWorkingFolder() == AppContext.BaseDirectory, "A shortcut changed the app working folder");
        }
        finally { Environment.CurrentDirectory = root; }
        Call(null, "ValidateVersionDataFolder", data);
        var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(data, "versions.json")))!;
        var entries = catalog["versions"]!.AsArray();
        var versions = (IList)Call(null, "ReadVersionsJson", Path.Combine(data, "versions.json"), true)!;
        Assert(versions.Count == entries.Count, "The version count doesn't match the catalog");

        using MainForm form = (MainForm)Activator.CreateInstance(typeof(MainForm), Hidden, null,
            [new UserSettings(), (Func<UserSettings, bool>)(_ => true)], null)!;
        var loaded = Field<IList>(form, "_versions");
        loaded.Clear();
        Assert((bool)Call(form, "ApplyVersionData", data)!, "The app could not load the test catalog");
        var combo = Field<ComboBox>(form, "_versionComboBox");
        var fullDownload = Field<RadioButton>(form, "_downloadAllFilesRadioButton");
        fullDownload.Checked = true;
        Assert(Value<string>(Call(form, "GetSelectedVersion")!, "Name") == "1.1", "Expected version 1.1 to be selected on startup");
        for (int i = 0; i < entries.Count; i++)
        {
            combo.SelectedIndex = i;
            object selected = Call(form, "GetSelectedVersion")!;
            string name = entries[i]!["name"]!.GetValue<string>();
            string label = entries[i]!["displayName"]?.GetValue<string>() ?? name;
            Assert(Value<string>(selected, "Name") == name, "The list selected the wrong build for " + name);
            Assert(selected.ToString() == label, "The list showed the wrong name for " + name);
            Assert(Value<string[]>(selected, "ManifestIds").SequenceEqual(
                entries[i]!["manifestIds"]!.AsArray().Select(x => x!.GetValue<string>().Trim())), "The list selected the wrong Steam manifests for " + name);
        }
        Assert(loaded.Cast<object>().Select(v => Value<string>(v, "DisplayName")).Distinct().Count() == entries.Count,
            "Two builds have the same name in the version list");
        object last = combo.SelectedItem!;
        string lastName = Value<string>(last, "Name");
        string lastLabel = Value<string>(last, "DisplayName");

        // Renaming a build in the catalog should keep that build selected
        catalog["versions"]!.AsArray().Last()!["displayName"] = "6.66 Rev 3.2 (Build 25216728) updated";
        string renamedFolder = WriteCatalog(scratch, "renamed", catalog);
        Assert((bool)Call(form, "ApplyVersionData", renamedFolder)!, "The app rejected a catalog with a renamed build");
        Assert(Value<string>(Call(form, "GetSelectedVersion")!, "Name") == lastName, "Renaming the build changed the selected version");
        Assert(combo.Text.EndsWith("updated"), "The version list still shows the old build name");
        Assert(Field<ToolTip>(form, "_versionToolTip").GetToolTip(combo) == combo.Text, "The tooltip doesn't match the full version name");
        Call(form, "ApplyVersionData", data);

        // An older catalog can leave out the labels for builds we already know
        foreach (JsonNode? entry in catalog["versions"]!.AsArray()) entry!.AsObject().Remove("displayName");
        string legacy = WriteCatalog(scratch, "legacy", catalog);
        var legacyVersions = (IList)Call(null, "ReadVersionsJson", Path.Combine(legacy, "versions.json"), true)!;
        Assert(legacyVersions.Cast<object>().All(v => Value<string>(v, "DisplayName") == Value<string>(v, "Name")),
            "A build without displayName should display its name");
        Call(form, "ApplyVersionData", legacy);
        Assert(Value<string>(Call(form, "GetSelectedVersion")!, "DisplayName") == lastLabel, "An older catalog cleared the name of a known build");

        // The receipt tells these three builds apart even though they share an executable
        var buildVersions = loaded.Cast<object>().Where(v => Value<string>(v, "Name").StartsWith("Build ")).ToArray();
        Assert(buildVersions.Length == 3, "Expected three separate Build entries in the catalog");
        var candidates = Array.CreateInstance(last.GetType(), buildVersions.Length);
        for (int i = 0; i < buildVersions.Length; i++) candidates.SetValue(buildVersions[i], i);
        string fakeGame = Path.Combine(scratch, "game");
        Directory.CreateDirectory(Path.Combine(fakeGame, "launcher", "resources"));
        foreach (string file in new[] { "DOOMEternalx64vk.exe", "launcher/idTechLauncher.exe", "launcher/resources/app.asar" })
            File.WriteAllText(Path.Combine(fakeGame, file), "test fixture");
        foreach (object build in buildVersions)
        {
            Call(null, "SaveVersionReceipt", fakeGame, build, CancellationToken.None);
            object found = Call(null, "DetectReceiptVersion", fakeGame, candidates)!;
            Assert(Value<string>(found, "Name") == Value<string>(build, "Name"), "The download receipt identified the wrong build for " + Value<string>(build, "Name"));
        }

        // Catalog labels must not affect the names used for file lists.
        Call(form, "ApplyVersionData", data);
        var revision = loaded.Cast<object>().Single(v => Value<string>(v, "Name") == "6.66.4");
        Assert(File.Exists(Path.Combine(Field<string>(form, "_versionDataFolder"), Value<string>(revision, "Name") + ".txt")),
            "Rev 3.1 lost its original file list");
        typeof(MainForm).GetField("_installedVersion", Hidden)!.SetValue(form, loaded[loaded.Count - 1]);
        Field<RadioButton>(form, "_patchExistingRadioButton").Checked = true;
        Call(form, "RefreshDownpatchVersions", true);
        Assert(combo.Items.Count == entries.Count - 1, "The Downpatch list has the wrong number of older versions");
        Assert(combo.Items.Cast<object>().All(v => Value<string>(v, "Name") != lastName), "Downpatch mode offered the version already installed");

        var invalid = JsonNode.Parse(File.ReadAllText(Path.Combine(data, "versions.json")))!;
        invalid["versions"]![0]!["displayName"] = invalid["versions"]![1]!["name"]!.GetValue<string>();
        RejectCatalog(scratch, "duplicate", invalid);
        invalid["versions"]![0]!["displayName"] = "Bad\nlabel";
        RejectCatalog(scratch, "control", invalid);
        invalid["versions"]![0]!["displayName"] = " ";
        RejectCatalog(scratch, "blank", invalid);
        CheckCatalogUpdates(data, scratch);
        Task.Run(() => CheckDepotPin(data, scratch)).GetAwaiter().GetResult();
        CheckStartupMode(scratch);
        CheckSourceFolderCaption();
        CheckIndependentFolders(scratch);
        CheckUpgradeTargets(scratch);
        CheckRequiredFields(scratch);
        CheckActionAndSeason();
        CheckAccountPreference(scratch);
        CheckGameFilePreferences(scratch);
        CheckSettingsPageLayout();
        CheckWheelMotion();
        CheckChoicePopups();
        CheckLibraryDiscovery(scratch);
        CheckLateCancellation(appUpdate: true);
        CheckLateCancellation(appUpdate: false);
        Task.Run(() => CheckDriveReuseAsync(scratch)).GetAwaiter().GetResult();
        CheckWindowGradients();
        CheckUpdateButton(scratch);
        Task.Run(() => AppUpdateChecks.RunAsync(scratch)).GetAwaiter().GetResult();
        CheckOperationMessages();
        CheckDownloaderErrorsAndLog();
        Console.WriteLine($"PASS: {_assertions} catalog and app checks passed");
    }

    private static string WriteCatalog(string scratch, string name, JsonNode catalog)
    {
        string folder = Path.Combine(scratch, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "versions.json"), catalog.ToJsonString());
        return folder;
    }

    private static void CheckLibraryDiscovery(string scratch)
    {
        string steam = Path.Combine(scratch, "Steam"), library = Path.Combine(scratch, "other library");
        string apps = Directory.CreateDirectory(Path.Combine(library, "steamapps")).FullName;
        string folder = Directory.CreateDirectory(Path.Combine(apps, "common", "DOOM Eternal")).FullName;
        string old = Directory.CreateDirectory(Path.Combine(scratch, "separate 1.1")).FullName;
        File.WriteAllText(Path.Combine(folder, "DOOMEternalx64vk.exe"), "steam game");
        File.WriteAllText(Path.Combine(old, "DOOMEternalx64vk.exe"), "old");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        string escaped = library.Replace(@"\", @"\\");
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\" { \"1\" { \"path\" \"" + escaped + "\" \"apps\" { \"782330\" \"12345\" } } }");
        string manifest = Path.Combine(apps, "appmanifest_782330.acf");
        File.WriteAllText(manifest, "\"AppState\" { \"appid\" \"782330\" \"installdir\" \"DOOM Eternal\" }");
        var paths = SteamGameFolders.Find([steam], [old, old + Path.DirectorySeparatorChar, folder, "nonexistent"]);
        Assert(paths.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals([old, folder]), "Lost Steam or manually selected installation");
        File.WriteAllText(manifest, "\"installdir\" \"..\"");
        Assert(SteamGameFolders.Find([steam], []).Length == 0, "Invalid Steam install folder accepted");
        using var form = NewCheckForm();
        var prefs = Field<UserSettings>(form, "_userSettings");
        prefs.RememberGameFolder = true;
        Call(form, "TrackFolder", old, true);
        Call(form, "TrackFolder", folder, false);
        Assert(prefs.GameFolder == old && prefs.KnownGameFolders.ToHashSet().SetEquals([old, folder]),
            "New standalone download replaced the preferred patch target");
        var testVersion = JsonNode.Parse(File.ReadAllText(Path.Combine(Environment.CurrentDirectory, "data", "versions.json")))!;
        var oneOne = testVersion["versions"]!.AsArray().First(v => v!["name"]!.GetValue<string>() == "1.1")!;
        oneOne["size"] = "3";
        var fingerprint = oneOne["detectionFiles"]![0]!;
        Assert(fingerprint["path"]!.GetValue<string>() == "DOOMEternalx64vk.exe", "1.1 needs an executable fingerprint");
        fingerprint["size"] = 3;
        fingerprint["sha1"] = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData("old"u8));
        string json = Path.Combine(WriteCatalog(scratch, "discovery-catalog", testVersion), "versions.json");
        var catalog = Call(null, "ReadVersionsJson", json, true);
        var detected = typeof(MainForm).GetMethod("IdentifyVersion", Hidden)!.Invoke(null, [old, catalog, null]);
        Assert(detected != null && Value<string>(detected, "Name") == "1.1", "Did not identify the known 1.1 copy");
        File.WriteAllText(Path.Combine(old, "DOOMEternalx64vk.exe"), "bad");
        Assert(typeof(MainForm).GetMethod("IdentifyVersion", Hidden)!.Invoke(null, [old, catalog, null]) is null,
            "An executable of the right size but wrong hash was identified as 1.1");
        File.WriteAllText(Path.Combine(old, "DOOMEternalx64vk.exe"), "old");
        var page = (TaskDialogPage)Call(form, "BuildExistingCopyPage", "1.1", new string[] { old })!;
        Assert(page.Heading?.Contains("1.1") == true && page.Buttons.Count == 3 && Equals(page.Buttons[0].Tag, old) &&
            page.Buttons[1].Tag is true && page.Buttons[2] == TaskDialogButton.Cancel,
            "The local-copy prompt did not offer open, create, and cancel without Steam sign-in");
        Assert(Call(form, "BuildExistingCopyPage", "1.1", Array.Empty<string>()) is null, "Offered a nonexistent copy");
        CheckRestoreAndConfirmation(form, old, (IList)catalog!, scratch);
        string partial = Directory.CreateDirectory(Path.Combine(scratch, "partial-1.1")).FullName;
        File.WriteAllText(Path.Combine(partial, "DOOMEternalx64vk.exe"), "old");
        string metadata = Directory.CreateDirectory(Path.Combine(partial, ".DepotDownloader")).FullName;
        File.WriteAllText(Path.Combine(metadata, "eternaldownpatcher-download.json"), JsonSerializer.Serialize(new
        {
            FormatVersion = 1, ManifestIds = Value<string[]>(detected!, "ManifestIds"), Completed = false
        }));
        Call(form, "TrackFolder", partial, false);
        var copies = (Task)Call(form, "ReadCopiesAsync", detected)!;
        WaitForUiTask(copies);
        var match = Value<IEnumerable>(copies, "Result").Cast<object>().Single(copy => Value<string>(copy, "Folder") == partial);
        Assert(Value<object?>(match, "Version") is null, "An incomplete separate download was offered as a finished copy");
    }

    private static void CheckRestoreAndConfirmation(MainForm form, string game, IList catalog, string scratch)
    {
        var versions = Field<IList>(form, "_versions");
        versions.Clear();
        foreach (var version in catalog) versions.Add(version);
        WaitForUiTask((Task)Call(form, "SelectInstallationAsync", game, false)!);
        Field<RadioButton>(form, "_upgradeRadioButton").Checked = true;
        var picker = Field<ComboBox>(form, "_versionComboBox");
        var targets = picker.Items.Cast<object>().ToArray();
        Assert(targets.Length > 0, "The restore fixture has no upgrades");

        string backup = Directory.CreateDirectory(Path.Combine(scratch, "invalid-restore")).FullName;
        File.WriteAllText(Path.Combine(backup, PatchBackup.ManifestName), "{");
        var restore = (Task)Call(form, "RestoreBackupFilesAsync", backup, game, false)!;
        try { WaitForUiTask(restore); }
        catch (JsonException) { }
        Assert(restore.IsFaulted && Value<string>(Field<object>(form, "_installedVersion"), "Name") == "1.1" &&
            picker.Enabled && picker.Items.Cast<object>().SequenceEqual(targets),
            "An invalid backup hid valid upgrades or swallowed the restore error");

        var prefs = Field<UserSettings>(form, "_userSettings");
        foreach (var (language, question) in new[] { ("en", "Continue?"), ("ru", "Продолжить?"), ("es", "¿Continuar?") })
        {
            prefs.Language = language;
            var message = (string)Call(form, "GetDownloadConfirmation", targets[0], true, false)!;
            Assert(message.EndsWith(question, StringComparison.Ordinal), $"Wrong standalone confirmation in {language}");
        }
    }

    private static void CheckLateCancellation(bool appUpdate)
    {
        var result = Dialogs.ShowProgress(null, "en", false, (_, token) =>
        {
            var staged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var dialog = Application.OpenForms.OfType<DepotDownloaderProgressForm>().Single();
            dialog.BeginInvoke(new Action(() =>
            {
                staged.SetResult();
                dialog.Controls.OfType<Button>().Single().PerformClick();
                Assert(token.IsCancellationRequested, "The test did not cancel before the UI handled completion");
            }));
            return staged.Task;
        }, out var error, appUpdate: appUpdate, operationKey: appUpdate ? null : "CheckingCopy");
        Assert(result == DialogResult.Cancel && error is null, "Late cancellation allowed an installer or folder to open");
    }

    private static void WaitForUiTask(Task task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(15))
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
        if (!task.IsCompleted) throw new TimeoutException("The asynchronous UI operation did not finish");
        task.GetAwaiter().GetResult();
    }

    private static void CheckWheelMotion()
    {
        var wheel = new WheelScrollAnimation();
        wheel.MoveTo(0, 0, 57, false);
        Assert(wheel.Duration == 200 && wheel.Sample(0, out _) == 0, "A single notch should start smoothly");
        double position = wheel.Sample(60, out double speed);
        Assert(position > 0 && position < 57 && speed > 0, "Wheel failed to accelerate");
        wheel.MoveTo(60, 57, 114, true);
        Assert(wheel.Sample(60, out double nextSpeed) == position && Math.Abs(nextSpeed - speed) < 0.00001,
            "Repeated wheel input lost position or speed");
        wheel.MoveTo(80, 114, 171, true);
        wheel.MoveTo(100, 171, 228, true);
        wheel.MoveTo(120, 228, 285, true);
        Assert(wheel.Duration == 50, "Fast scrolling did not shorten the animation");
        double turn = wheel.Sample(140, out _);
        wheel.MoveTo(140, 285, 0, true);
        Assert(wheel.Sample(140, out _) == turn && wheel.Sample(145, out _) < turn, "Wheel reversal continued forward");
        Assert(wheel.Sample(190, out double stopped) == 0 && stopped == 0, "Wheel did not settle on the first row");
        wheel.MoveTo(500, 0, 57, false);
        Assert(wheel.Duration == 200 && wheel.Sample(700, out _) == 57, "Opening a new list kept the previous speed");
    }

    private static void CheckChoicePopups()
    {
        using var main = NewCheckForm();
        main.Shown -= typeof(MainForm).GetMethod("MainForm_Shown", Hidden)!.CreateDelegate<EventHandler>(main);
        using var settings = new SettingsForm(new UserSettings { DarkMode = true });
        foreach (Form window in new Form[] { main, settings })
        {
            window.ShowInTaskbar = false;
            window.Opacity = 0;
            window.Show();
            if (window == settings) Call(settings, "ShowGeneralPage");
            var field = Field<ComboBox>(window, window == main ? "_versionComboBox" : "_languageComboBox");
            int original = field.SelectedIndex;
            field.DroppedDown = true;
            var popup = Field<ToolStripDropDown>(field, "_popup");
            var list = Field<ListBox>(field, "_choices");
            Assert(popup.Visible && list.Items.Count == field.Items.Count, "Choices were unavailable during opening");
            int next = (original + 1) % list.Items.Count;
            list.SelectedIndex = next;
            Call(list, "OnKeyDown", new KeyEventArgs(Keys.Escape));
            Assert(!field.DroppedDown && field.SelectedIndex == original, "Escape committed a selection");

            field.DroppedDown = true;
            list.SelectedIndex = next;
            Call(list, "OnKeyDown", new KeyEventArgs(Keys.Enter));
            Assert(!field.DroppedDown && field.SelectedIndex == next, "Enter failed during a quick reopen");
            field.DroppedDown = true;
            long deadline = Environment.TickCount64 + 2000;
            while (popup.Opacity < 1 && Environment.TickCount64 < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Assert(popup.Visible && popup.Opacity == 1 && list.SelectedIndex == next, "Popup failed to finish opening");
            // Exercise the real wheel message without changing the system's scroll preferences.
            var point = list.PointToScreen(new Point(5, 5));
            var wheel = Message.Create(list.Handle, 0x020A, -120 << 16, (point.Y << 16) | (point.X & 0xffff));
            Call(list, "WndProc", wheel);
            Assert(field.SelectedIndex == next && list.SelectedIndex == next, "Scrolling changed the selection");
            if (window == main && SystemInformation.MouseWheelScrollLines != 0)
                Assert(list.TopIndex > 0, "Mouse wheel did not scroll the version list");
            if (window == settings)
                Assert(list.TopIndex == 0, "The language list scrolled despite fitting all items");

            field.Enabled = false;
            Assert(!field.DroppedDown, "A disabled field left its list open");
            Assert(!Field<System.Windows.Forms.Timer>(list, "_scroll").Enabled, "Closing the popup left a scroll timer running");
            window.Hide();
        }
    }

    private static void CheckSettingsPageLayout()
    {
        foreach (bool dark in new[] { false, true })
        {
            using var dialog = new SettingsForm(new UserSettings { DarkMode = dark });
            dialog.ShowInTaskbar = false;
            dialog.Show();
            var reuse = Field<CheckBox>(dialog, "_reuseGameFiles");
            var scan = Field<CheckBox>(dialog, "_searchAllLocalDrives");
            var drives = Field<CheckedListBox>(dialog, "_excludedDrivesList");
            var page = reuse.Parent!;
            var backup = Field<CheckBox>(dialog, "_createBackupCheckBox");
            var cleanup = Field<CheckBox>(dialog, "_autoCleanBackups");
            var note = page.Controls.OfType<Label>().Single(label => label.Text == MainForm.T("en", "AutoCleanBackupsNote"));
            Assert(cleanup.Text == "Delete older backups" && !note.Visible, "Backup cleanup note should start hidden");
            cleanup.Checked = true;
            Assert(note.Visible && note.Top >= cleanup.Bottom && note.Left > cleanup.Left, "Cleanup note is misplaced");
            backup.Checked = false;
            Assert(!dialog.CreateBackup && !cleanup.Visible && !note.Visible, "Disabled backups left a cleanup explanation visible");
            backup.Checked = true;
            Assert(dialog.CreateBackup && cleanup.Checked && note.Visible, "Re-enabling backups lost the cleanup preference");
            var firstLabel = page.Controls[0];
            Assert(!drives.Visible && scan.Enabled, "Drive exclusions are visible before enabling drive search");
            scan.Checked = true;
            Assert(drives.Visible && drives.Height >= drives.ItemHeight, "Enabled drive search has no usable drive list");
            reuse.Checked = false;
            Assert(!drives.Visible && !scan.Enabled && scan.Checked, "Disabling reuse lost drive choices");

            for (int language = 0; language < 3; language++)
            {
                Call(dialog, "ShowInfoPage");
                var infoPage = Field<Panel>(dialog, "_infoPage");
                Assert(infoPage.Controls.Contains(Field<Label>(dialog, "_versionLabel")) && infoPage.Controls.OfType<Panel>()
                    .SelectMany(row => row.Controls.OfType<LinkLabel>()).Select(link => link.Text)
                    .ToHashSet().SetEquals(["GitHub", "MDSR Discord"]), "Info should show the version and both links");
                var general = Field<Button>(dialog, "_generalTabButton");
                general.PerformClick();
                var combo = Field<ComboBox>(dialog, "_languageComboBox");
                var host = combo.Parent;
                combo.Focus();
                combo.SelectedIndex = language;
                foreach (string key in new[] { "HelpText", "Contact" })
                {
                    string text = MainForm.T(dialog.SelectedLanguage, key);
                    Assert(text != key && infoPage.Controls.OfType<Label>().Any(label => label.Text == text),
                        $"Missing localized {key} on Info for {dialog.SelectedLanguage}");
                }
                Assert(combo.Focused && combo.Parent == host, "Changing language rebuilt the focused control");
                Assert(general.Parent!.Controls.Count == 3, "Expected Game Files, General and Info tabs");
                Assert(general.Text == MainForm.T(dialog.SelectedLanguage, "General"), "General tab did not follow language changes");
                var info = Field<Button>(dialog, "_infoTabButton");
                Assert(info.Right <= info.Parent!.ClientSize.Width - info.Parent.Padding.Right, "Settings tabs are clipped");
                var folder = Field<CheckBox>(dialog, "_rememberGameFolder");
                var account = Field<CheckBox>(dialog, "_rememberAccountCheckBox");
                Assert(folder.Visible && account.Visible && combo.Visible && folder.Parent == account.Parent &&
                    combo.Parent == folder.Parent && combo.Top >= account.Bottom && !reuse.Visible,
                    "General should show both startup preferences and language together");
                folder.Checked = true;
                Call(dialog, "ShowDownpatchPage");
                Assert(!folder.Visible && !account.Visible && folder.Checked, "Game Files showed or reset startup preferences");
                Assert(reuse.Parent == page && page.Controls[0] == firstLabel && page.Visible,
                    "Switching tabs rebuilt the game settings page");
                Assert(firstLabel.Text == MainForm.T(dialog.SelectedLanguage, "GameFiles"),
                    "A hidden page kept labels in the old language");
                Assert(!reuse.Checked && scan.Checked && !drives.Visible, "Switching pages reset unconfirmed choices");
                Assert(cleanup.Text == MainForm.T(dialog.SelectedLanguage, "AutoCleanBackups") &&
                    note.Text == MainForm.T(dialog.SelectedLanguage, "AutoCleanBackupsNote") && note.Visible,
                    "The cleanup option or its note did not follow language changes");
                var ok = Field<Button>(dialog, "_okButton");
                Assert(dialog.ClientRectangle.Contains(dialog.RectangleToClient(ok.RectangleToScreen(ok.ClientRectangle))),
                    "Footer action is clipped");
            }
        }
    }

    private static void CheckGameFilePreferences(string scratch)
    {
        string path = Path.Combine(scratch, "remember-game.json");
        string previous = Path.Combine(scratch, "game");
        File.WriteAllText(path, JsonSerializer.Serialize(new { RememberGameFolder = false, GameFolder = previous, KnownGameFolders = new[] { previous }, Language = "ru" }));
        var prefs = UserSettingsStore.Load(path);
        using var form = new MainForm(prefs, s => UserSettingsStore.Save(s, path));
        Assert(Field<string?>(form, "_doomRootFolder") is null, "Installation files were inspected in the form constructor");
        var discovery = (Task)Call(form, "DiscoverAtStartupAsync")!;
        WaitForUiTask(discovery);
        Assert(Field<string?>(form, "_doomRootFolder") is null && ((string[])Call(form, "KnownFolders")!).Length == 0,
            "Discovery restored a previously saved folder");
        var discovered = typeof(MainForm).GetField("_discoveredFolders", Hidden)!;
        string destination = Field<TextBox>(form, "_downpatchFolderTextBox").Text;
        discovered.SetValue(form, new[] { previous, Path.Combine(scratch, "second-copy") });
        Field<RadioButton>(form, "_patchExistingRadioButton").Checked = true;
        Assert(Field<string?>(form, "_doomRootFolder") is null, "Downpatch picked an arbitrary game from several copies");
        discovered.SetValue(form, new[] { previous });
        Field<RadioButton>(form, "_upgradeRadioButton").Checked = true;
        WaitForUiTask(Field<Task>(form, "_selectionTask"));
        Assert(Field<string?>(form, "_doomRootFolder") == previous && Field<TextBox>(form, "_downpatchFolderTextBox").Text == previous,
            "Upgrade did not select the only detected installation");
        Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked = true;
        Assert(Field<TextBox>(form, "_downpatchFolderTextBox").Text == destination,
            "Automatic game selection changed the standalone destination");
        string other = Directory.CreateDirectory(Path.Combine(scratch, "newer-choice")).FullName;
        File.WriteAllText(Path.Combine(other, "DOOMEternalx64vk.exe"), "different");
        var first = (Task)Call(form, "SelectInstallationAsync", previous, true)!;
        var last = (Task)Call(form, "SelectInstallationAsync", other, true)!;
        WaitForUiTask(Task.WhenAll(first, last));
        Assert(Field<string>(form, "_doomRootFolder") == other, "Stale inspection replaced the latest selected folder");
        string legacyPath = Path.Combine(scratch, "legacy-reuse.json");
        File.WriteAllText(legacyPath, """{"ReuseGameFiles":true}""");
        var legacy = UserSettingsStore.Load(legacyPath);
        Assert(legacy.ReuseGameFiles && !legacy.SearchAllLocalDrives, "An older profile opted into drive search");
        using var dialog = new SettingsForm(prefs);
        var clean = Field<CheckBox>(dialog, "_autoCleanBackups");
        Assert(!legacy.AutoCleanBackups && !clean.Checked, "Backup cleanup must be opt-in");
        clean.Checked = true;
        Assert(!prefs.AutoCleanBackups, "Cleanup was enabled before confirmation");
        Field<CheckBox>(dialog, "_createBackupCheckBox").Checked = false;
        Assert(!dialog.CreateBackup && prefs.CreateBackup, "Editing backups changed the profile before OK");
        var driveSearch = Field<CheckBox>(dialog, "_searchAllLocalDrives");
        Assert(driveSearch.Enabled && !driveSearch.Checked, "Drive search should be optional on a fresh profile");
        driveSearch.Checked = true;
        var excludedList = Field<CheckedListBox>(dialog, "_excludedDrivesList");
        string drive = DownloadedPayload.LocalDriveRoots().First();
        excludedList.SetItemChecked(excludedList.Items.IndexOf(drive), true);
        Assert(prefs.ExcludedDrives.Length == 0, "Editing a drive exclusion changed settings before OK");
        Assert(!prefs.SearchAllLocalDrives, "Drive search was applied before confirmation");
        Assert(Field<Button>(dialog, "_downpatchTabButton").Text == "Файлы игры", "Missing localized Game Files tab");
        Assert(Field<Button>(form, "_reuseFilesButton").Enabled, "The local source picker was disabled in standalone mode");
        var remember = Field<CheckBox>(dialog, "_rememberGameFolder");
        Assert(!remember.Checked && !new UserSettings().RememberGameFolder, "Remember game folder should default to off");
        remember.Checked = true;
        Field<CheckBox>(dialog, "_reuseGameFiles").Checked = false;
        Call(dialog, "ShowGeneralPage");
        Call(dialog, "ShowDownpatchPage");
        Assert(!driveSearch.Enabled && driveSearch.Checked, "Turning off reuse or switching tabs lost the drive-search preference");
        Assert(prefs.ReuseGameFiles, "Editing the dialog applied preferences before OK");
        Call(form, "ApplySettings", dialog);
        var restored = UserSettingsStore.Load(path);
        Assert(restored.SearchAllLocalDrives, "Drive-search preference did not persist");
        using var reopened = new SettingsForm(restored);
        Assert(!restored.CreateBackup && !reopened.CreateBackup, "Disabling backups was not saved");
        Assert(restored.AutoCleanBackups && reopened.AutoCleanBackups, "Backup cleanup preference did not persist");
        Field<CheckBox>(reopened, "_reuseGameFiles").Checked = true;
        Assert(reopened.ExcludedDrives.Contains(drive) && !DownloadedPayload.LocalDriveRoots(restored.ExcludedDrives).Contains(drive),
            "Reopening settings lost the exclusion or the scanner still included the drive");
        Field<CheckedListBox>(reopened, "_excludedDrivesList").SetItemChecked(
            Field<CheckedListBox>(reopened, "_excludedDrivesList").Items.IndexOf(drive), false);
        Assert(reopened.SearchAllLocalDrives && Field<CheckBox>(reopened, "_searchAllLocalDrives").Enabled, "Re-enabling reuse did not restore drive search");
        Assert(!restored.ReuseGameFiles && restored.RememberGameFolder && restored.GameFolder == other, "The selected folder was not saved on OK");
        using var next = new MainForm(restored, s => UserSettingsStore.Save(s, path));
        WaitForUiTask((Task)Call(next, "DiscoverAtStartupAsync")!);
        Assert(Field<string?>(next, "_doomRootFolder") == other, "Startup did not restore the explicitly saved folder");
        Field<CheckBox>(reopened, "_rememberGameFolder").Checked = false;
        Call(next, "ApplySettings", reopened);
        var cleared = UserSettingsStore.Load(path);
        Assert(cleared.ExcludedDrives.Length == 0 && DownloadedPayload.LocalDriveRoots(cleared.ExcludedDrives).Contains(drive),
            "Removing a drive exclusion did not restore it to the scan");
        Assert(!cleared.RememberGameFolder && cleared.GameFolder == "" && cleared.KnownGameFolders.Length == 0,
            "Turning off Remember game folder did not clear the stored folders");
        Assert(!Field<Button>(form, "_reuseFilesButton").Enabled, "Source picker stayed enabled with reuse disabled");
    }

    private sealed class DepotReply(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(reply(request));
    }

    private sealed class ToolbarReply(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => reply(request, token);
    }

    private static Bitmap RenderWindowBackground(Form form)
    {
        var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using var graphics = Graphics.FromImage(bitmap);
        using var paint = new PaintEventArgs(graphics, form.ClientRectangle);
        form.GetType().GetMethod("OnPaintBackground", Hidden)!.Invoke(form, [paint]);
        return bitmap;
    }

    private static void CheckWindowGradients()
    {
        foreach (bool dark in new[] { false, true })
        {
            var preferences = new UserSettings { DarkMode = dark };
            using var main = new MainForm(preferences, _ => true);
            using var settings = new SettingsForm(preferences);
            foreach (Form window in new Form[] { main, settings })
            {
                using var background = RenderWindowBackground(window);
                float left = background.GetPixel(1, 2).GetBrightness();
                float middle = background.GetPixel(background.Width / 2, 2).GetBrightness();
                float right = background.GetPixel(background.Width - 2, 2).GetBrightness();
                bool lightOnLeft = window == main && !dark;
                Assert(lightOnLeft ? left > middle && middle > right : left < middle && middle < right,
                    $"Unexpected gradient direction on {window.GetType().Name} (dark theme: {dark})");
                int blendedColumns = 0;
                for (int x = 1; x < background.Width - 1; x++)
                {
                    var shades = Enumerable.Range(0, 8).Select(y => (int)background.GetPixel(x, y).G).ToArray();
                    int spread = shades.Max() - shades.Min();
                    if (spread > 1) throw new Exception("Gradient dither introduced visible noise");
                    if (spread == 1) blendedColumns++;
                }
                Assert(blendedColumns > background.Width / 2, "Gradient is rendered in solid vertical bands");
            }
        }
    }

    private static void CheckUpdateButton(string scratch)
    {
        const string zip = "DEDownpatcher9.0-win-x64.zip";
        string release = JsonSerializer.Serialize(new
        {
            draft = false, prerelease = false, tag_name = "9.0", body = "Update test",
            assets = new[] { new { name = zip, browser_download_url = $"https://github.com/mrshadowq5/EternalDownpatcher/releases/download/9.0/{zip}", digest = "sha256:" + new string('0', 64) } }
        });
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        int queries = 0, downloads = 0;
        async Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.Host == "api.github.com")
            {
                return Interlocked.Increment(ref queries) switch
                {
                    1 => await pending.Task.WaitAsync(token),
                    2 => new HttpResponseMessage(HttpStatusCode.NotFound),
                    3 => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                    _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(release) }
                };
            }
            Interlocked.Increment(ref downloads);
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("Expected the test download to be cancelled");
        }
        MainForm OpenForm()
        {
            var window = new MainForm(new UserSettings { Language = "ru", ShowSeasonalSnow = false }, _ => true,
                () => new HttpClient(new ToolbarReply(Reply)), new AppUpdateRetry(Path.Combine(scratch, "toolbar-limit")))
                { ShowInTaskbar = false, Opacity = 0 };
            // The catalog and DepotDownloader checks use unrelated services.
            window.Shown -= typeof(MainForm).GetMethod("MainForm_Shown", Hidden)!.CreateDelegate<EventHandler>(window);
            window.Show();
            Application.DoEvents();
            return window;
        }
        using var form = OpenForm();
        var button = Field<Button>(form, "_appUpdateButton");
        var log = Field<TextBox>(form, "_consoleBox");
        void CheckIconEdges(Button icon)
        {
            Assert(icon.FlatAppearance.BorderSize == 0 && icon.BackColor == form.BackColor, "Toolbar icon has a button frame");
            using var pixels = new Bitmap(icon.Width, icon.Height);
            icon.DrawToBitmap(pixels, new Rectangle(Point.Empty, pixels.Size));
            using var backdrop = RenderWindowBackground(form);
            bool MatchesWindow(int x, int y)
            {
                Color actual = pixels.GetPixel(x, y), expected = backdrop.GetPixel(icon.Left + x, icon.Top + y);
                return Math.Abs(actual.R - expected.R) <= 1 && Math.Abs(actual.G - expected.G) <= 1 &&
                    Math.Abs(actual.B - expected.B) <= 1;
            }
            Assert(Enumerable.Range(0, pixels.Width).All(x => MatchesWindow(x, 0) && MatchesWindow(x, pixels.Height - 1)) &&
                Enumerable.Range(0, pixels.Height).All(y => MatchesWindow(0, y) && MatchesWindow(pixels.Width - 1, y)),
                "Toolbar icon painted a visible border over the gradient");
        }
        void Until(Func<bool> done)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!done() && clock.Elapsed < TimeSpan.FromSeconds(8))
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Assert(done(), "Timed out waiting for the toolbar updater");
        }
        Call(form, "RefreshSeason", new DateTime(2026, 12, 25));
        var title = Field<Label>(form, "_titleLabel");
        Assert(form.Controls.Find("seasonalSnow", true).Length == 0, "Snow toggle is still on the main toolbar");
        Assert(title.Bottom <= Field<Label>(form, "_gameFolderStatusLabel").Top, "Window title overlaps the game row");
        Assert(title.PreferredSize.Width <= title.Width && title.PreferredSize.Height <= title.Height, "Window title is clipped");
        Assert(!button.Visible && !button.Enabled, "Update icon appeared before a release was detected");
        foreach (bool dark in new[] { true, false })
        {
            Call(form, "ApplyTheme", dark);
            Assert(!button.Visible, "Changing theme exposed the idle update icon");
            CheckIconEdges(Field<Button>(form, "_themeToggleButton"));
            CheckIconEdges(Field<Button>(form, "_settingsButton"));
        }
        Call(form, "SetRunningState", true);
        button.PerformClick();
        Assert(!button.Enabled && queries == 0, "Update started during a game operation");
        Call(form, "SetRunningState", false);
        var startup = (Task)Call(form, "CheckAppUpdateAsync")!;
        button.PerformClick();
        button.PerformClick();
        Assert(queries == 1 && !button.Visible && !button.Enabled, "Toolbar exposed an update during discovery");
        pending.SetResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        Until(() => startup.IsCompleted);
        var cooldown = Field<System.Windows.Forms.Timer>(form, "_appCheckCooldown");
        Assert(!button.Visible && !button.Enabled && cooldown.Enabled && cooldown.Interval == 5000, "Missing five-second cooldown");
        button.PerformClick();
        ((Task)Call(form, "CheckAppUpdateAsync")!).GetAwaiter().GetResult();
        Assert(queries == 1, "Repeated check during cooldown sent a request");
        void CheckAgain()
        {
            Until(() => !cooldown.Enabled);
            var check = (Task)Call(form, "CheckAppUpdateAsync")!;
            Until(() => check.IsCompleted);
            check.GetAwaiter().GetResult();
        }
        string beforeCheck = log.Text;
        CheckAgain();
        Assert(queries == 2 && !button.Visible && log.Text == beforeCheck, "Empty release check changed the toolbar or log");
        CheckAgain();
        Assert(queries == 3 && !button.Visible && log.Text.Contains("503"), "Failed check offered an update");
        CheckAgain();
        foreach (bool dark in new[] { true, false })
        {
            Call(form, "ApplyTheme", dark);
            Assert(button.ForeColor == MainForm.GetThemePalette(dark).SuccessColor, "Available update icon must be green");
        }
        Assert(downloads == 0 && cooldown.Enabled && button.Visible && button.Enabled && button.AccessibleName!.Contains("9.0") &&
            !Field<System.Windows.Forms.Timer>(form, "_appUpdateTimer").Enabled,
            "Background discovery started installation or failed to offer the version");
        CheckIconEdges(button);

        bool sawConfirmation = false;
        MainForm owner = form;
        using var cancel = new System.Windows.Forms.Timer { Interval = 30 };
        cancel.Tick += (_, _) =>
        {
            foreach (var dialog in owner.OwnedForms)
            {
                if (dialog is DepotDownloaderProgressForm progress) progress.Close();
                else { sawConfirmation = true; dialog.Close(); }
            }
        };
        cancel.Start();
        button.PerformClick();
        button.PerformClick();
        Assert(downloads == 2 && queries == 4 && !sawConfirmation && button.Enabled,
            "One click must open download progress directly and allow retry after cancellation");
        using var fresh = OpenForm();
        owner = fresh;
        var freshButton = Field<Button>(fresh, "_appUpdateButton");
        Call(fresh, "SetRunningState", true);
        startup = (Task)Call(fresh, "CheckAppUpdateAsync")!;
        Until(() => startup.IsCompleted);
        freshButton.PerformClick();
        Assert(downloads == 2 && freshButton.Visible && !freshButton.Enabled, "Installing while the game job was active");
        Call(fresh, "SetRunningState", false);
        Assert(freshButton.Visible && freshButton.Enabled, "Detected update is unavailable after the game job ends");
        freshButton.PerformClick();
        Assert(downloads == 3 && queries == 5 && freshButton.Enabled && !sawConfirmation,
            "Clicking the newly enabled button did not open the download");
    }

    private static async Task CheckDriveReuseAsync(string scratch)
    {
        static ManifestFile Entry(string name, byte[] bytes) =>
            new(name, bytes.Length, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)));
        string root = Directory.CreateDirectory(Path.Combine(scratch, "drive")).FullName;
        string donor = Directory.CreateDirectory(Path.Combine(root, "unrelated", "nested")).FullName;
        string output = Directory.CreateDirectory(Path.Combine(root, "output")).FullName;
        byte[] wanted = [1, 2, 3], other = [3, 2, 1], missing = [3, 3, 3];
        File.WriteAllBytes(Path.Combine(donor, "renamed.bak"), wanted);
        File.WriteAllBytes(Path.Combine(donor, "another.bin"), other);
        File.WriteAllBytes(Path.Combine(output, "only-here"), missing);
        File.WriteAllBytes(Path.Combine(output, "replace.bin"), [0]);
        ManifestFile[] targets = [Entry("maps/a", wanted), Entry("maps/b", wanted), Entry("replace.bin", other), Entry("from-steam", missing)];
        var copied = await DownloadedPayload.ReuseFromCopiesAsync([], output, targets, default, reuseDestination: true,
            searchRoots: [Path.Combine(root, "disconnected"), root]);
        Assert(copied.Paths.SetEquals(["maps/a", "maps/b", "replace.bin"]) && copied.Bytes == 9,
            "Drive reuse must match content across arbitrary folders and exclude its own output");
        foreach (var target in targets[..3])
            Assert(DownloadedPayload.Matches(Path.Combine(output, target.Path), target, default), "Wrong local content for " + target.Path);
        Assert(!File.Exists(Path.Combine(output, "from-steam")), "Equal size alone must not replace a Steam file");
        bool scanned = false;
        var resumed = await DownloadedPayload.ReuseFromCopiesAsync([], output, targets[..3], default, reuseDestination: true,
            searchRoots: [root], scanningDrive: _ => scanned = true);
        Assert(!scanned && resumed.Paths.Count == 3, "Completed downloads should skip disk search");
        string installed = Directory.CreateDirectory(Path.Combine(scratch, "in-place")).FullName;
        string backup = Directory.CreateDirectory(Path.Combine(installed, "old backup")).FullName;
        string metadata = Directory.CreateDirectory(Path.Combine(installed, ".DepotDownloader")).FullName;
        File.WriteAllBytes(Path.Combine(backup, "renamed"), wanted);
        File.WriteAllBytes(Path.Combine(metadata, "state"), missing);
        var patched = await DownloadedPayload.ReuseFromCopiesAsync([], installed, [targets[0], targets[3]], default,
            reuseDestination: true, searchRoots: [installed], inPlace: true);
        Assert(patched.Paths.SetEquals(["maps/a"]) && File.ReadAllBytes(Path.Combine(backup, "renamed")).SequenceEqual(wanted),
            "In-place downpatch must reuse its backups while skipping downloader metadata");
        string fresh = Directory.CreateDirectory(Path.Combine(scratch, "fresh-reuse")).FullName;
        var complete = await DownloadedPayload.ReuseFromCopiesAsync([], fresh, targets[..1], default,
            searchRoots: [root, root], scanningDrive: _ => { Assert(!scanned, "Search continued after all files matched"); scanned = true; });
        Assert(scanned && complete.Paths.Count == 1, "Standalone search failed without a known installation");

        using var stop = new CancellationTokenSource();
        string interrupted = Directory.CreateDirectory(Path.Combine(scratch, "cancel-drive-reuse")).FullName;
        try
        {
            await DownloadedPayload.ReuseFromCopiesAsync([], interrupted, targets[..1], stop.Token,
                progress: update => { if (update.Copying) stop.Cancel(); }, searchRoots: [root]);
            throw new Exception("Disk search ignored cancellation");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        Assert(!File.Exists(Path.Combine(interrupted, "maps/a")) && !File.Exists(Path.Combine(interrupted, ".DepotDownloader/reuse.tmp")),
            "Cancelled disk reuse left a partial copy");
    }

    private static void RejectCatalog(string scratch, string name, JsonNode catalog)
    {
        string folder = WriteCatalog(scratch, name, catalog);
        try { Call(null, "ReadVersionsJson", Path.Combine(folder, "versions.json"), true); }
        catch (InvalidDataException) { _assertions++; return; }
        throw new Exception("The app loaded an invalid catalog: " + name);
    }

    private static object? Call(object? form, string name, params object?[] args)
    {
        try { return (form?.GetType() ?? typeof(MainForm)).GetMethod(name, Hidden)!.Invoke(form, args); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { throw error.InnerException; }
    }
    private static T Field<T>(object form, string name) => (T)form.GetType().GetField(name, Hidden)!.GetValue(form)!;
    private static T Value<T>(object item, string name) => (T)item.GetType().GetProperty(name)!.GetValue(item)!;
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _assertions++;
    }

    private static readonly Type CacheType = typeof(MainForm).Assembly.GetType("EternalDownpatcher.WinForms.VersionDataCache")!;

    private static void CheckActionAndSeason()
    {
        using MainForm form = NewCheckForm();
        var start = Field<Button>(form, "_startButton");
        var theme = Field<Button>(form, "_themeToggleButton");
        var download = Field<RadioButton>(form, "_downloadAllFilesRadioButton");
        var tokenField = typeof(MainForm).GetField("_operationCancellation", Hidden)!;
        (string RadioButton, string Action)[] modes =
        [
            ("_downloadAllFilesRadioButton", "Download"),
            ("_patchExistingRadioButton", "Downpatch"),
            ("_upgradeRadioButton", "Upgrade")
        ];
        foreach (bool dark in new[] { false, true })
        {
            Call(form, "ApplyTheme", dark);
            Color buttonBack = dark ? Color.FromArgb(28, 107, 189) : MainForm.GetThemePalette(dark).ButtonBack;
            Color cancelBack = dark ? Color.FromArgb(167, 55, 66) : buttonBack;
            foreach (var (radioButton, action) in modes)
            {
                Field<RadioButton>(form, radioButton).Checked = true;
                bool canStart = start.Enabled;
                Assert(start.Text == action && start.BackColor == buttonBack,
                    $"{action} did not use the expected background in the {(dark ? "dark" : "light")} theme");
                using var cancellation = new CancellationTokenSource();
                tokenField.SetValue(form, cancellation);
                Call(form, "SetRunningState", true);
                Call(form, "ApplyLanguage");
                Assert(start.Text == "Cancel" && start.Enabled && start.BackColor == cancelBack,
                    $"Cancel had the wrong background during {action} in the {(dark ? "dark" : "light")} theme");
                Call(form, "StartButton_Click", start, EventArgs.Empty);
                Assert(cancellation.IsCancellationRequested && !start.Enabled, "Clicking Cancel did not request cancellation exactly once");
                tokenField.SetValue(form, null);
                Call(form, "SetRunningState", false);
                Assert(start.Enabled == canStart && start.Text == action, "The start button did not return to its original state after cleanup");
            }
        }
        download.Checked = true;
        using (var cancellation = new CancellationTokenSource())
        {
            tokenField.SetValue(form, cancellation);
            Call(form, "SetRunningState", true);
            Assert(theme.Enabled, "An active download disabled the theme switch");
            Click(theme);
            WaitForUiTask(Task.Delay(450));
            Assert(!Field<bool>(form, "_isDarkTheme") && start.Enabled && start.Text == "Cancel" && !cancellation.IsCancellationRequested,
                "Switching the theme interrupted the download or did not finish");
            tokenField.SetValue(form, null);
            Call(form, "SetRunningState", false);
        }
        typeof(MainForm).GetField("_isRestoringBackup", Hidden)!.SetValue(form, true);
        Call(form, "SetRunningState", true);
        Assert(!start.Enabled, "The start button was enabled during a backup restore");
        Assert(theme.Enabled, "Restoring a backup disabled the theme switch");
        Click(theme);
        WaitForUiTask(Task.Delay(450));
        Assert(Field<bool>(form, "_isDarkTheme") && !start.Enabled, "Changing the theme enabled the start button during restore");
        typeof(MainForm).GetField("_isRestoringBackup", Hidden)!.SetValue(form, false);
        Call(form, "SetRunningState", false);

        var preferences = Field<UserSettings>(form, "_userSettings");
        using var dialog = (SettingsForm)Activator.CreateInstance(typeof(SettingsForm), Hidden, null, [preferences, form], null)!;
        Assert(Field<string>(dialog, "_currentPage") == "downpatch", "Settings opened on the wrong tab");
        Call(dialog, "ShowInfoPage");
        var title = Field<Label>(form, "_infoVersion");
        string version = "EternalDownpatcher " + typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        string spookTitle = version + " (I will eat you)";
        string festiveTitle = version + " (festive!)";
        void SetDate(int year, int month, int day) => Call(form, "RefreshSeason", new DateTime(year, month, day));

        SetDate(2026, 10, 2);
        Assert(title.Text == version, "Expected the app name and version without a seasonal caption on October 2");
        SetDate(2026, 10, 3);
        Assert(title.Text == spookTitle && !Field<System.Windows.Forms.Timer>(form, "_animationTimer").Enabled,
            "Expected the Spook caption with no snow animation on October 3");
        Call(dialog, "ShowInfoPage");
        title = Field<Label>(form, "_infoVersion");
        Assert(title.Text == spookTitle, "Reopening Info lost the Spook caption");
        SetDate(2026, 11, 7);
        Assert(title.Text == spookTitle, "The Spook caption disappeared before November 7 was over");
        SetDate(2026, 11, 8);
        Assert(title.Text == version, "The Spook caption was still showing on November 8");
        SetDate(2026, 12, 14);
        Assert(title.Text == version, "The winter caption appeared before December 15");
        using var generalSettings = new SettingsForm(preferences, form);
        Call(generalSettings, "ShowGeneralPage");
        bool HasSnowOption() => generalSettings.Controls.Find("festiveSnow", true).Length == 1;
        Assert(!HasSnowOption() && generalSettings.ShowSeasonalSnow, "Opening General before the event exposed the snow option or lost the saved preference");
        SetDate(2026, 12, 15);
        Assert(HasSnowOption(), "The snow option did not appear in the open dialog on December 15");
        Assert(title.Text == festiveTitle && preferences.ShowSeasonalSnow && Field<System.Windows.Forms.Timer>(form, "_animationTimer").Enabled,
            "Expected the festive caption and snow to start on December 15");
        SetDate(2027, 1, 7);
        Assert(title.Text == festiveTitle, "The festive caption disappeared before January 7 was over");
        var snow = (CheckBox)generalSettings.Controls.Find("festiveSnow", true).Single();
        Assert(snow.Parent == Field<Panel>(generalSettings, "_generalPage") && snow.Checked,
            "General did not load the saved seasonal snow preference");
        Assert(snow.Text.Length == 0 && !string.IsNullOrWhiteSpace(snow.AccessibleName),
            "The snowflake checkbox needs an accessible name and an icon-only caption");
        snow.Checked = false;
        Call(generalSettings, "ShowDownpatchPage");
        Call(generalSettings, "ShowGeneralPage");
        Assert(!generalSettings.ShowSeasonalSnow && preferences.ShowSeasonalSnow, "An unconfirmed festive edit was lost or applied early");
        void Click(Button button) => typeof(Button).GetMethod("OnClick", Hidden)!.Invoke(button, [EventArgs.Empty]);
        Call(form, "ApplySettings", generalSettings);
        Assert(!preferences.ShowSeasonalSnow && !Field<System.Windows.Forms.Timer>(form, "_animationTimer").Enabled,
            "Applying Festive did not turn off the snow");
        var tree = Field<Button>(form, "_tree");
        Click(tree);
        Call(tree, "Advance", 0.016);
        Assert(Math.Abs(Field<double>(tree, "_angle")) > 0 && !preferences.ShowSeasonalSnow,
            "The tree didn't move when clicked with snow turned off");
        for (int i = 0; i < 200; i++) Call(tree, "Advance", 0.016);
        Assert(Field<double>(tree, "_angle") == 0, "The tree didn't settle back upright");
        snow.Checked = true;
        Call(form, "ApplySettings", generalSettings);
        Assert(preferences.ShowSeasonalSnow && Field<System.Windows.Forms.Timer>(form, "_animationTimer").Enabled,
            "Applying Festive did not restore the snow");
        SetDate(2027, 1, 8);
        Assert(!HasSnowOption() && generalSettings.ShowSeasonalSnow, "Ending the event did not hide the snow option and preserve its preference");
        Assert(title.Text == version && !Field<System.Windows.Forms.Timer>(form, "_animationTimer").Enabled,
            "The caption or snow animation was still active on January 8");
        SetDate(2027, 10, 3);
        Call(generalSettings, "ShowDownpatchPage");
        Call(generalSettings, "ShowGeneralPage");
        Assert(!HasSnowOption(), "The snow option appeared during the autumn event");
        Assert(title.Text == spookTitle, "The Spook caption was missing the following October");
        SetDate(2027, 12, 15);
        Assert(HasSnowOption() && generalSettings.ShowSeasonalSnow, "The snow option did not return with its saved value next winter");
        Assert(title.Text == festiveTitle, "The festive caption was missing the following December");
    }

    private static void CheckAccountPreference(string scratch)
    {
        string path = Path.Combine(scratch, "account-preference.json");
        File.WriteAllText(path, """{"RememberLogin":true,"SteamLogin":"legacy","SteamPassword":"legacy-secret"}""");
        var load = typeof(UserSettingsStore).GetMethod("Load", Hidden, null, [typeof(string)], null)!;
        var save = typeof(UserSettingsStore).GetMethod("Save", Hidden, null, [typeof(UserSettings), typeof(string)], null)!;
        UserSettings Load() => (UserSettings)load.Invoke(null, [path])!;
        bool Save(UserSettings s) => (bool)save.Invoke(null, [s, path])!;
        MainForm Open() => (MainForm)Activator.CreateInstance(typeof(MainForm), Hidden, null, [Load(), (Func<UserSettings, bool>)Save], null)!;
        using (var first = Open())
        {
            var account = Field<TextBox>(first, "_steamUsernameTextBox");
            Assert(account.TextLength == 0 && !Load().RememberSteamAccount && !File.ReadAllText(path).Contains("legacy"),
                "Old settings filled in the account name, enabled remembering it, or kept old credentials");
            account.Text = "fixture-account";
            Field<TextBox>(first, "_steamPasswordTextBox").Text = "fixture-secret";
            using var settings = new SettingsForm(Load());
            var remember = Field<CheckBox>(settings, "_rememberAccountCheckBox");
            remember.Checked = true;
            Assert(!Load().RememberSteamAccount, "Enabling the option wrote to settings before OK");
            Call(settings, "ShowInfoPage");
            Call(settings, "ShowDownpatchPage");
            Assert(settings.RememberSteamAccount, "Switching tabs lost the selected account preference");
            Call(first, "ApplySettings", settings);
            account.Text = "renamed-account";
            Call(first, "SaveAccountName");
            Assert(Load().SteamAccountName == "renamed-account" && !File.ReadAllText(path).Contains("fixture-secret"),
                "Expected the saved name to change and the password to stay out of settings");
        }
        using var next = Open();
        Assert(Field<TextBox>(next, "_steamUsernameTextBox").Text == "renamed-account" && Field<TextBox>(next, "_steamPasswordTextBox").TextLength == 0,
            "After restart, expected the saved account name and an empty password field");
        using var options = new SettingsForm(Load());
        Field<CheckBox>(options, "_rememberAccountCheckBox").Checked = false;
        Assert(Load().SteamAccountName == "renamed-account", "The saved name was cleared before OK");
        Call(next, "ApplySettings", options);
        Assert(!Load().RememberSteamAccount && !File.ReadAllText(path).Contains("renamed-account"), "Turning off Remember Steam account name left the name in settings");
    }

    private static void CheckStartupMode(string scratch)
    {
        string path = Path.Combine(scratch, "mode-settings.json");
        foreach (string previous in new[] { "{}", """{"DownloadAllFiles":false}""",
            """{"DownloadAllFiles":false,"UpgradeGame":true,"Language":"ru"}""" })
        {
            File.WriteAllText(path, previous);
            var settings = UserSettingsStore.Load(path);
            int writes = 0;
            using var form = new MainForm(settings, _ => { writes++; return true; });
            Assert(Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked,
                "A previous mode overrode Download All Files on startup");
            foreach (string name in new[] { "_patchExistingRadioButton", "_upgradeRadioButton" })
            {
                var radio = Field<RadioButton>(form, name);
                radio.Checked = true;
                Assert(radio.Checked && !Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked,
                    "Could not switch modes during the session");
            }
            Assert(writes == 0, "Switching modes wrote to the settings file");
        }
    }

    private static void CheckSourceFolderCaption()
    {
        using MainForm form = NewCheckForm();
        form.ShowInTaskbar = false;
        form.Opacity = 0;
        form.Shown -= typeof(MainForm).GetMethod("MainForm_Shown", Hidden)!.CreateDelegate<EventHandler>(form);
        form.Show();
        Application.DoEvents();
        var settings = Field<UserSettings>(form, "_userSettings");
        var source = Field<Button>(form, "_reuseFilesButton");
        var sourceLabel = Field<Label>(form, "_reuseSourceLabel");
        var picker = Field<Button>(form, "_selectDestinationButton");
        var folderLabel = Field<Label>(form, "_folderLabel");
        var versionLabel = Field<Label>(form, "_versionLabel");
        var hints = Field<ToolTip>(form, "_versionToolTip");
        var output = Field<TextBox>(form, "_downpatchFolderTextBox");
        string original = output.Text;
        foreach (var (language, caption) in new[] {
            ("en", "Reuse files from…"), ("ru", "Использовать файлы из…"), ("es", "Reutilizar archivos de…") })
        {
            settings.Language = language;
            Call(form, "ApplyLanguage");
            Assert(source.Visible && source.Text == caption && sourceLabel.Text == MainForm.T(language, "AutoSource") &&
                hints.GetToolTip(source) == MainForm.T(language, "ReuseFilesFromHint") &&
                source.AccessibleDescription == hints.GetToolTip(source), "Wrong file source label or hint in " + language);
            Assert(TextRenderer.MeasureText(source.Text, source.Font).Width < source.Width &&
                source.Right == picker.Right, "Reuse button is clipped or misaligned in " + language);
            var download = Field<RadioButton>(form, "_downloadAllFilesRadioButton");
            Assert(Field<Label>(form, "_gameFolderStatusLabel").Text == "" &&
                hints.GetToolTip(download) == MainForm.T(language, "DownloadAllFilesStatus") &&
                download.AccessibleDescription == hints.GetToolTip(download),
                "The separate download explanation should be on the mode tooltip in " + language);
            Assert(picker.Visible && picker.Text == MainForm.T(language, "ChooseFolder") && !output.ReadOnly &&
                output.Parent!.Right < picker.Left && versionLabel.Text == MainForm.T(language, "GameVersion"),
                "The standalone destination is not separate from the source in " + language);
            foreach (string mode in new[] { "_patchExistingRadioButton", "_upgradeRadioButton" })
            {
                Field<RadioButton>(form, mode).Checked = true;
                string key = mode == "_upgradeRadioButton" ? "UpgradeFolder" : "DownpatchFolder";
                Assert(source.Visible && source.Enabled && source.Text == caption && picker.Visible && picker.Enabled && output.ReadOnly &&
                    picker.Text == MainForm.T(language, "ChooseFolder") && folderLabel.Text == MainForm.T(language, key),
                    "The source and installation controls should both be available in " + mode);
                var start = Field<Button>(form, "_startButton");
                Assert(sourceLabel.Visible && sourceLabel.Right < source.Left && source.Bottom < versionLabel.Top &&
                    Field<Label>(form, "_gameFolderStatusLabel").Bottom <= sourceLabel.Top &&
                    TextRenderer.MeasureText(start.Text, start.Font).Width <= start.Width,
                    "File source or action is clipped in " + language);
                Assert(versionLabel.Text == MainForm.T(language, "TargetVersion") &&
                    TextRenderer.MeasureText(versionLabel.Text, versionLabel.Font).Width <= versionLabel.Width &&
                    TextRenderer.MeasureText(picker.Text, picker.Font).Width < picker.Width,
                    "A target or picker label is missing or clipped in " + language);
                Call(form, "SetRunningState", true);
                Assert(!picker.Enabled && !source.Enabled, "Folder selection was available during a game operation");
                Call(form, "SetRunningState", false);
                settings.ReuseGameFiles = false;
                Call(form, "ApplyLanguage");
                Assert(!source.Enabled && picker.Enabled && sourceLabel.Text == MainForm.T(language, "ReuseDisabled"),
                    "Turning off file reuse blocked installation selection");
                settings.ReuseGameFiles = true;
                Call(form, "ApplyLanguage");
            }
            Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked = true;
            Assert(source.Visible && source.Text == caption && output.Text == original &&
                folderLabel.Text == MainForm.T(language, "DownloadFolder"),
                "Switching back to Download All Files changed the source label or destination in " + language);
        }
    }

    private static void CheckIndependentFolders(string scratch)
    {
        using MainForm form = NewCheckForm();
        var prefs = Field<UserSettings>(form, "_userSettings");
        var output = Field<TextBox>(form, "_downpatchFolderTextBox");
        var combo = Field<ComboBox>(form, "_versionComboBox");
        var label = Field<Label>(form, "_reuseSourceLabel");
        string target = Path.Combine(scratch, "game");
        string source = Directory.CreateDirectory(Path.Combine(scratch, "source & copy")).FullName;
        string other = Directory.CreateDirectory(Path.Combine(scratch, "other-copy")).FullName;
        string standalone = Path.Combine(scratch, "separate-copy");
        foreach (string folder in new[] { source, other })
            File.WriteAllText(Path.Combine(folder, "DOOMEternalx64vk.exe"), "source fixture");
        output.Text = standalone;
        string automatic = MainForm.T("en", "AutoSource");
        Assert(label.Text == automatic, "The default file source should be marked as automatic");
        typeof(MainForm).GetField("_discoveredFolders", Hidden)!.SetValue(form, new[] { other });
        Call(form, "UpdateReuseSource");
        string ExpectedSource(string path) => "Preferred source: " + Path.Combine("…", Path.GetFileName(scratch), Path.GetFileName(path));
        var sourceButton = Field<Button>(form, "_reuseFilesButton");
        string SourceHint() => Field<ToolTip>(form, "_versionToolTip").GetToolTip(sourceButton) ?? "";
        Assert(label.Text.StartsWith(automatic) && label.Text.EndsWith(Path.GetFileName(other)) &&
            SourceHint().Contains(other) && !SourceHint().Contains("Preferred source"),
            "An automatically found folder appeared as a manual choice");
        typeof(MainForm).GetField("_discoveredFolders", Hidden)!.SetValue(form, new[] { other, source });
        Call(form, "UpdateReuseSource");
        Assert(label.Text == automatic && SourceHint().Contains("2 game folders available for reuse.") &&
            sourceButton.AccessibleDescription == SourceHint(), "The source count should appear only in the button hint");
        void Pick(string? path, bool forReuse) => WaitForUiTask((Task)Call(form, "ChooseGameFolderAsync", path, forReuse)!);
        foreach (bool dark in new[] { true, false })
        {
            Call(form, "ApplyTheme", dark);
            using var menu = (ContextMenuStrip)Call(form, "CreateFolderMenu", true)!;
            var palette = MainForm.GetThemePalette(dark);
            Assert(SystemInformation.HighContrast || (menu.Renderer is FolderMenuRenderer &&
                menu.BackColor == palette.InputBack && menu.ForeColor == palette.InputFore),
                "The folder menu did not follow the active theme");
            var items = menu.Items.OfType<ToolStripMenuItem>().ToArray();
            Assert(items.Count(i => i.Checked) == 1 && items.First().Checked &&
                items.First().Text == MainForm.T("en", "AutoReuse") &&
                items.Count(i => i.Tag is string) == 2 && !Field<bool>(form, "_readingFolders"),
                "Known folders and automatic mode should be available before checking versions");
            if (!dark) items.Single(i => (string?)i.Tag == source).PerformClick();
        }
        Assert(output.Text == standalone && Field<string?>(form, "_doomRootFolder") is null &&
            Field<object?>(form, "_installedVersion") is null && label.Text == ExpectedSource(source) &&
            SourceHint().Contains(source) && !SourceHint().Contains("folders available"),
            "The standalone source became a game or download destination");
        Field<RadioButton>(form, "_upgradeRadioButton").Checked = true;
        Assert(output.Text == "" && !combo.Enabled, "An optional source was used as the upgrade target");
        prefs.RememberGameFolder = true;
        Pick(target, false);
        foreach (bool forReuse in new[] { true, false })
        {
            using var menu = (ContextMenuStrip)Call(form, "CreateFolderMenu", forReuse)!;
            var entries = menu.Items.OfType<ToolStripMenuItem>().ToArray();
            Assert((string?)entries.Single(i => i.Checked).Tag == (forReuse ? source : target) &&
                entries.Any(i => i.Text == MainForm.T("en", "AutoReuse")) == forReuse,
                "The source and destination menus share a selection or automatic mode");
        }
        Assert(output.Text == target && prefs.GameFolder == target && Field<string>(form, "_reuseSourceFolder") == source,
            "Selecting the game changed the file source");
        var installed = Field<IList>(form, "_versions")[2]!;
        typeof(MainForm).GetField("_installedVersion", Hidden)!.SetValue(form, installed);
        Call(form, "RefreshDownpatchVersions", false);
        foreach (var (mode, destination) in new[] { ("_patchExistingRadioButton", target), ("_upgradeRadioButton", target),
            ("_downloadAllFilesRadioButton", standalone) })
        {
            Field<RadioButton>(form, mode).Checked = true;
            combo.SelectedIndex = 1;
            object selected = combo.SelectedItem!;
            string status = Field<Label>(form, "_gameFolderStatusLabel").Text;
            Pick(other, true);
            Assert(output.Text == destination && Field<string>(form, "_doomRootFolder") == target && prefs.GameFolder == target &&
                Field<object>(form, "_installedVersion") == installed && combo.SelectedItem == selected &&
                Field<Label>(form, "_gameFolderStatusLabel").Text == status, "Changing the source changed the target in " + mode);
            Pick(source, true);
            Assert(label.Text == ExpectedSource(source) && Field<ToolTip>(form, "_versionToolTip").GetToolTip(label) == source,
                "The source is not identifiable in " + mode);
            foreach (bool backup in new[] { false, true })
            {
                var confirmation = (string)Call(form, "GetDownloadConfirmation", selected, destination == standalone, backup)!;
                Assert(confirmation.Contains(source) && confirmation.Contains(destination), "Missing source or destination in " + mode);
            }
        }
        var reading = (Task)Call(form, "ReadCopiesAsync", combo.SelectedItem)!;
        WaitForUiTask(reading);
        var folders = Value<IEnumerable>(reading, "Result").Cast<object>().Select(copy => Value<string>(copy, "Folder")).ToArray();
        var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { other };
        var ordered = (string[])Call(form, "GetReuseSources", folders, matches, target)!;
        Assert(ordered.First() == source && ordered.Contains(other) && !ordered.Contains(target),
            "The selected source must precede automatic matches and exclude the destination");
        byte[] wanted = [3, 5, 7];
        File.WriteAllBytes(Path.Combine(source, "test.bin"), wanted);
        var file = new ManifestFile("test.bin", wanted.Length, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(wanted)));
        Directory.CreateDirectory(standalone);
        var copy = Task.Run(() => DownloadedPayload.ReuseFromCopiesAsync(ordered, standalone, [file], default)).GetAwaiter().GetResult();
        Assert(copy.Bytes == wanted.Length && File.ReadAllBytes(Path.Combine(standalone, "test.bin")).SequenceEqual(wanted) &&
            File.ReadAllBytes(Path.Combine(source, "test.bin")).SequenceEqual(wanted), "Reuse did not copy the selected source intact");
        foreach (string conflict in new[] { source, Path.Combine(source, "child"), scratch })
        {
            bool blocked = false;
            try { Call(form, "ValidateReuseDestination", conflict); }
            catch (InvalidOperationException error) { blocked = error.Message == MainForm.T("en", "ReuseFolderConflict"); }
            Assert(blocked, "A destination overlapping the explicit source was allowed");
        }
        using (var menu = (ContextMenuStrip)Call(form, "CreateFolderMenu", true)!)
            menu.Items.OfType<ToolStripMenuItem>().First().PerformClick();
        Call(form, "ValidateReuseDestination", source);
        Assert(Field<string?>(form, "_reuseSourceFolder") is null && label.Text == automatic && SourceHint().Contains(" game folders available for reuse.") &&
            Field<ToolTip>(form, "_versionToolTip").GetToolTip(label) == SourceHint() &&
            prefs.GameFolder == target && output.Text == standalone, "Automatic search changed the selected installation or destination");

        // Exercise the same background comparison and UI callbacks used by all three operations.
        _ = form.Handle;
        var all = Value<Array>(reading, "Result");
        var fixtures = Array.CreateInstance(all.GetType().GetElementType()!, 2);
        fixtures.SetValue(all.GetValue(Array.IndexOf(folders, source)), 0);
        fixtures.SetValue(all.GetValue(Array.IndexOf(folders, other)), 1);
        File.WriteAllBytes(Path.Combine(other, "test.bin"), wanted);
        File.WriteAllBytes(Path.Combine(other, "extra.bin"), wanted);
        var cache = new SteamManifestCache(scratch, [], null);
        var log = Field<TextBox>(form, "_consoleBox");
        var active = new List<string>();
        label.TextChanged += (_, _) => active.Add(label.Text);
        // The marshalling window belongs to this UI thread and is shared by the following checks.
        var context = SynchronizationContext.Current as WindowsFormsSynchronizationContext ?? new WindowsFormsSynchronizationContext();
        foreach (var (mode, language) in new[] { ("_downloadAllFilesRadioButton", "en"),
            ("_patchExistingRadioButton", "ru"), ("_upgradeRadioButton", "es") })
        {
            prefs.Language = language;
            Field<RadioButton>(form, mode).Checked = true;
            Call(form, "ApplyLanguage");
            string destination = Directory.CreateDirectory(Path.Combine(scratch, "reuse-ui-" + language)).FullName;
            string original = output.Text;
            active.Clear(); log.Clear();
            // DoEvents can remove the WinForms context between operations without an Application.Run loop.
            var previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                var reuse = (Task)Call(form, "ReuseLocalFilesAsync", fixtures, cache, destination,
                    new[] { file, file with { Path = "extra.bin" } }, CancellationToken.None,
                    new HashSet<string>(), mode != "_downloadAllFilesRadioButton", false, false)!;
                WaitForUiTask(reuse);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
            string size = string.Format(MainForm.T(language, "SizeBytes"), 6);
            string checking = string.Format(MainForm.T(language, "CheckingSource"), MainForm.T(language, "UnknownVersion"), size, other);
            string copied = string.Format(MainForm.T(language, "CopiedFromSource"), 2, size, other);
            Assert(log.Text.Contains(checking) && log.Text.IndexOf(copied, StringComparison.Ordinal) >
                log.Text.IndexOf(checking, StringComparison.Ordinal) && !log.Text.Contains(source),
                $"The source log did not distinguish potential and copied data in {mode}. Expected {checking} then {copied}. Got {log.Text}");
            Assert(active.Any(text => text.EndsWith(Path.GetFileName(other))) && label.Text == MainForm.T(language, "AutoSource") &&
                output.Text == original && Field<string?>(form, "_reuseSourceFolder") is null &&
                File.ReadAllBytes(Path.Combine(destination, "extra.bin")).SequenceEqual(wanted),
                "The active source was missing, became permanent or changed the destination in " + mode);
        }
    }

    private static void CheckUpgradeTargets(string scratch)
    {
        using MainForm form = NewCheckForm();
        var versions = Field<IList>(form, "_versions").Cast<object>().ToArray();
        var combo = Field<ComboBox>(form, "_versionComboBox");
        var upgrade = Field<RadioButton>(form, "_upgradeRadioButton");
        var start = Field<Button>(form, "_startButton");
        var fields = Field<Label>(form, "_requiredFieldsLabel");
        var password = Field<TextBox>(form, "_steamPasswordTextBox");
        Field<TextBox>(form, "_steamUsernameTextBox").Text = "fixture-user";
        password.Text = "fixture-password";
        upgrade.Checked = true;
        Assert(!start.Enabled && fields.Text.Length == 0 &&
            !(bool)Call(form, "UpdateRequiredFieldsStatus", false)!,
            "Upgrade without a game folder must remain blocked without a misleading fields warning");
        password.Clear();
        Assert(fields.Text == "", "Upgrade displayed a missing password warning before submission");
        password.Text = "fixture-password";
        Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked = true;
        typeof(MainForm).GetField("_doomRootFolder", Hidden)!.SetValue(form, scratch);
        var installed = typeof(MainForm).GetField("_installedVersion", Hidden)!;
        installed.SetValue(form, versions[1]);
        var log = Field<TextBox>(form, "_consoleBox");
        string beforeSwitch = log.Text;
        upgrade.Checked = true;
        Field<RadioButton>(form, "_patchExistingRadioButton").Checked = true;
        Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked = true;
        Assert(log.Text == beforeSwitch, "Switching download modes changed the output log");
        upgrade.Checked = true;
        var prefs = Field<UserSettings>(form, "_userSettings");
        var modePanel = Field<Panel>(form, "_downloadModePanel");
        var modes = modePanel.Controls.OfType<RadioButton>().OrderBy(button => button.Left).ToArray();
        Assert(modes.Length == 3 && modes[0].Left == 0 && Math.Abs(modes[^1].Right - modePanel.ClientSize.Width) <= 1 &&
            modes[0].Right < modes[1].Left && modes[1].Right < modes[2].Left, "Download modes overlap or leave unused space");
        Assert(!form.Controls.OfType<CheckBox>().Any(), "Validation should be automatic in every download mode");
        foreach (var language in new[] { "ru", "es", "en" })
        {
            prefs.Language = language;
            Call(form, "ApplyLanguage");
            foreach (RadioButton button in modePanel.Controls)
            {
                int width = TextRenderer.MeasureText(button.Text, button.Font).Width;
                Assert(button.Width >= width + button.LogicalToDeviceUnits(40), $"Mode label clipped in {language}: {button.Text}");
            }
            Assert(start.Text == upgrade.Text && upgrade.Text == MainForm.T(language, "Upgrade"),
                "Upgrade button and mode use different actions");
            var picker = Field<Button>(form, "_selectDestinationButton");
            Assert(picker.Text == MainForm.T(language, "ChangeFolder") &&
                TextRenderer.MeasureText(picker.Text, picker.Font).Width < picker.Width, "Cannot change the installation in " + language);
            foreach (int index in new[] { 1, 0 })
            {
                combo.SelectedIndex = index;
                string summary = string.Format(MainForm.T(language, "VersionChange"), versions[1], combo.SelectedItem);
                Assert(Field<Label>(form, "_gameFolderStatusLabel").Text == summary &&
                    ((string)Call(form, "GetDownloadConfirmation", combo.SelectedItem, false, true)!).Contains(summary),
                    "The upgrade summary did not follow the selected version in " + language);
            }
        }
        Assert(fields.Text == MainForm.T("en", "Ready"), "Available Upgrade did not restore the ready status");
        Assert(combo.Enabled && combo.Items.Cast<object>().SequenceEqual(versions.Skip(2)) && start.Text == "Upgrade" && start.Enabled,
            "Upgrade did not offer just newer catalog entries");
        Field<RadioButton>(form, "_patchExistingRadioButton").Checked = true;
        Assert(combo.Items.Cast<object>().SequenceEqual(versions.Take(1)), "Downpatch lost its older targets");
        var status = Field<Label>(form, "_gameFolderStatusLabel");
        const string gamePath = @"C:\SteamLibrary\steamapps\common\DOOMEternal";
        typeof(MainForm).GetField("_doomRootFolder", Hidden)!.SetValue(form, gamePath);
        Call(form, "ApplyLanguage");
        Assert(status.Text == "Installed version 1.1   →   Target version 1.0" &&
            Field<TextBox>(form, "_downpatchFolderTextBox").Text == gamePath &&
            Field<ToolTip>(form, "_versionToolTip").GetToolTip(status) == gamePath &&
            ((string)Call(form, "GetDownloadConfirmation", combo.SelectedItem, false, true)!).Contains(status.Text),
            "Downpatch should show the version change separately from the installation path");
        typeof(MainForm).GetField("_doomRootFolder", Hidden)!.SetValue(form, scratch);
        installed.SetValue(form, versions[^1]);
        upgrade.Checked = true;
        Assert(!combo.Enabled && combo.Items.Count == 0 && !start.Enabled, "Upgrade accepted an already-current game");
        Assert(fields.Text.Length == 0 && status.Text == MainForm.T("en", "NoNewerVersion"),
            "Fully updated game displayed a missing-fields warning");
        installed.SetValue(form, null);
        Call(form, "RefreshDownpatchVersions", true);
        Call(form, "ApplyLanguage");
        Assert(fields.Text.Length == 0 && status.Text == MainForm.T("en", "UpgradeUnknown"),
            "Unknown installation displayed a missing-fields warning");
        Assert(!combo.Enabled && combo.Items.Count == 0, "Upgrade accepted an unrecognized source");
        Call(form, "SetRunningState", true);
        Call(form, "SetRunningState", false);
        Assert(!combo.Enabled, "Finishing an operation enabled an empty Upgrade list");
        Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked = true;
        Assert(combo.Enabled && combo.Items.Count == versions.Length, "Upgrade restricted standalone targets");
    }

    private static void CheckRequiredFields(string scratch)
    {
        using MainForm form = NewCheckForm();
        var username = Field<TextBox>(form, "_steamUsernameTextBox");
        var password = Field<TextBox>(form, "_steamPasswordTextBox");
        var output = Field<TextBox>(form, "_downpatchFolderTextBox");
        var version = Field<ComboBox>(form, "_versionComboBox");
        var status = Field<Label>(form, "_requiredFieldsLabel");
        var settings = Field<UserSettings>(form, "_userSettings");

        const string warning = "* Required fields missing";
        var log = Field<TextBox>(form, "_consoleBox");
        string SubmitIncompleteForm()
        {
            int previousLength = log.TextLength;
            Call(form, "StartButton_Click", null, EventArgs.Empty);
            return log.Text[previousLength..].TrimEnd();
        }

        Assert(status.Text == "", "A required-fields warning appeared on startup");
        string startupLog = log.Text;
        username.Text = "fixture-user";
        Assert(status.Text == "", "Typing the username triggered a premature warning");
        password.Text = "  ";
        Assert(status.Text == "" && !(bool)Call(form, "UpdateRequiredFieldsStatus", false)!,
            "Whitespace should be invalid without a warning before submission");
        Assert(log.Text == startupLog, "Typing in the form added a validation message to the log");
        Assert(SubmitIncompleteForm().EndsWith("* Missing: Steam password") && status.Text == warning && !log.Text.Contains(username.Text),
            "Submitting the form should log the missing field without printing the account name");
        password.Text = "fixture-password";
        Assert(status.Text == "Ready", "The download still showed a warning after both Steam fields were filled in");
        version.SelectedIndex = -1;
        Assert(status.Text == warning, "Clearing the game version did not bring back the warning");
        version.SelectedIndex = 0;
        output.Clear();
        Assert(status.Text == warning, "Clearing the download folder did not bring back the warning");
        settings.Language = "ru";
        Call(form, "ApplyLanguage");
        Assert(status.Text == "* Не заполнены обязательные поля", "The required-fields warning did not switch to Russian");
        output.Text = scratch;
        Assert(status.Text == "Готово", "Putting the folder back did not mark the form ready");
        settings.Language = "es";
        Call(form, "ApplyLanguage");
        Assert(status.Text == "Listo", "The ready message did not switch to Spanish");
        password.Clear();
        Assert(status.Text == "* Faltan campos obligatorios", "Clearing the password did not show the warning in Spanish");
        password.Text = "fixture-password";
        settings.Language = "en";
        Field<RadioButton>(form, "_patchExistingRadioButton").Checked = true;
        Assert(status.Text == "" && SubmitIncompleteForm().EndsWith("* Missing: DOOM Eternal root folder") && status.Text == warning,
            "Downpatch should ask for the game folder after the Steam fields are filled in");
        Assert(output.ReadOnly && output.Text == "" && Field<Label>(form, "_folderLabel").Text == "Game folder to downpatch",
            "Downpatch with backups should only show the installation folder");
        Field<RadioButton>(form, "_upgradeRadioButton").Checked = true;
        Assert(output.ReadOnly && output.Text == "", "Upgrade still requested a separate patch folder");
        Field<RadioButton>(form, "_patchExistingRadioButton").Checked = true;
        settings.CreateBackup = false;
        Call(form, "ApplyLanguage");
        Assert(Field<Label>(form, "_folderLabel").Text == "Game folder to downpatch (no backup)",
            "Direct updates must identify both the installation and the missing backup");
        Assert(status.Text == "" && SubmitIncompleteForm().EndsWith("* Missing: DOOM Eternal root folder") && status.Text == warning,
            "A direct update should ask for just the missing game folder");
        Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked = true;
        Assert(!output.ReadOnly && output.Text == scratch, "Mode switch lost the standalone download folder");
        output.Clear();
        Assert(status.Text == "" && SubmitIncompleteForm().EndsWith("* Missing: download folder") && status.Text == warning,
            "An empty standalone folder should still be required");
        output.Text = scratch;
        Call(form, "SetRunningState", true);
        var signedIn = typeof(MainForm).GetField("_steamAccessConfirmed", Hidden)!;
        foreach (var (language, pending, confirmed) in new[]
        {
            ("en", "Signing in…", "Signed in to Steam"), ("ru", "Вход в Steam…", "Вход выполнен"),
            ("es", "Iniciando sesión…", "Sesión iniciada")
        })
        {
            settings.Language = language;
            signedIn.SetValue(form, false);
            Call(form, "ApplyLanguage");
            Assert(status.Text == pending, "Waiting for Steam was displayed as ready in " + language);
            signedIn.SetValue(form, true);
            Call(form, "ApplyLanguage");
            Assert(status.Text == confirmed, "Confirmed Steam sign-in was not displayed in " + language);
        }
        signedIn.SetValue(form, false);
        Call(form, "SetRunningState", false);
        Call(form, "ApplyLanguage");
        Assert(status.Text == "Listo", "The form kept a Steam sign-in status after the operation");
    }

    private static void CheckOperationMessages()
    {
        using var form = NewCheckForm();
        var prefs = Field<UserSettings>(form, "_userSettings");
        var elapsed = new TimeSpan(0, 0, 18, 26, 7);
        string Done(bool standalone, bool upgrade, TimeSpan time) =>
            (string)Call(form, "CompletionMessage", standalone, upgrade, "4.1", time)!;
        Assert(Done(true, false, elapsed) == "Download All Files completed in 18m 26s 007ms.",
            "The completion text lost the operation name or milliseconds");
        Assert(Done(false, false, TimeSpan.Zero) == "Downpatch completed in 0m 00s 000ms.",
            "Unexpected time for a sub-millisecond operation");
        Assert(Done(false, true, new TimeSpan(1, 2, 3, 4, 567)) == "Upgrade to 4.1 completed in 26h 3m 04s 567ms.",
            "The upgrade message lost the version or wrapped after 24 hours");
        foreach (var (language, time) in new[] { ("en", "18m 26s 007ms"), ("ru", "18 мин 26 с 007 мс"), ("es", "18 min 26 s 007 ms") })
        {
            prefs.Language = language;
            string duration = (string)Call(form, "FormatElapsed", elapsed)!;
            Assert(duration == time && Done(true, false, elapsed).Contains(time) && Done(false, false, elapsed).Contains(time) &&
                Done(false, true, elapsed).Contains(time) && string.Format(MainForm.T(language, "BackupRestored"), duration).Contains(time),
                "Missing localized time in a success message for " + language);
        }

        prefs.Language = "en";
        var activity = new List<string>();
        string? Filter(string text, bool manifestOnly = false) =>
            (string?)Call(form, "FormatDepotOutput", text, manifestOnly, (Action<string>)activity.Add);
        foreach (string routine in new[] { "Logging 'fixture' into Steam3...", "Done!", "Processing depot 782332",
            "Got depot key for 782332 result: OK", "Got manifest request code for depot 782332 from app 782330, manifest 42, result: 123",
            "Manifest 42 (05/22/2020 16:08:31)", @"Pre-allocating C:\fixture\game.bin", @"50.25% C:\fixture\game.bin",
            "Depot 782332 - Downloaded 100 bytes (120 bytes uncompressed)" })
            Assert(Filter(routine) is null, "Routine output leaked into the log: " + routine);
        Assert(activity.SequenceEqual(["game.bin"]), "File progress should appear in the status row");
        Assert(Filter("Total downloaded: 0 bytes (0 bytes uncompressed) from 1 depots", true) is null,
            "Sign-in appeared to be a zero-byte game download");
        Assert(Filter("Total downloaded: 7974775232 bytes (10276550025 bytes uncompressed) from 8 depots") ==
            $"Downloaded from Steam · {7.974775232:F2} GB", "The transfer summary should report network bytes");
        foreach (string diagnostic in new[] { "Got depot key for 782332 result: AccessDenied", "Connection timeout downloading chunk",
            "Connecting to Steam3... Failed", "Steam Guard confirmation required", "Unexpected response" })
            Assert(Filter(diagnostic)?.Contains(diagnostic) == true, "Missing diagnostic: " + diagnostic);
    }

    private static void CheckDownloaderErrorsAndLog()
    {
        const string password = "fixture-pass-134";
        const string emailCode = "G134X", deviceCode = "G134Y";
        var assembly = typeof(MainForm).Assembly;
        var create = assembly.GetType("EternalDownpatcher.WinForms.DepotDownloadCommand")!.GetMethod("Create")!;
        var start = (System.Diagnostics.ProcessStartInfo)create.Invoke(null, [Environment.ProcessPath!, new[] { 782332 },
            new[] { "1" }, null, true, "fixture", true, Environment.CurrentDirectory, false])!;
        Assert(!start.UseShellExecute && !start.ArgumentList.Contains("-password") && start.RedirectStandardInput,
            "Expected the downloader to take the password through standard input");
        var signIn = DepotDownloadCommand.Create(Environment.ProcessPath!, [782332], ["1"], null, false,
            "fixture", true, Environment.CurrentDirectory, manifestOnly: true);
        Assert(signIn.ArgumentList.Contains("-manifest-only") && signIn.ArgumentList.Contains("-username") &&
            signIn.ArgumentList.Contains("-remember-password") && !signIn.ArgumentList.Contains("-password") &&
            signIn.WorkingDirectory == start.WorkingDirectory, "Early sign-in must use only metadata and the same account storage as downloading");
        Assert(start.ArgumentList.Contains("-validate") && !signIn.ArgumentList.Contains("-validate"),
            "DepotDownloader validation must follow the download request and skip manifest-only sign-in");
        start.ArgumentList.Clear();
        if (string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(Checks).Assembly.Location);
        start.ArgumentList.Add("--fixture-auth");
        var run = assembly.GetType("EternalDownpatcher.WinForms.DepotDownloaderRunner")!.GetMethod("RunAsync")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var answers = new Queue<string>([emailCode, deviceCode]);
        Func<CancellationToken, Task<string?>> input = _ => Task.FromResult<string?>(answers.Dequeue());
        var job = (Task<int>)run.Invoke(null, [start, password, input, (Action<string>)log.Enqueue, timeout.Token])!;
        Assert(job.GetAwaiter().GetResult() == 17, "Expected the downloader's exit code 17");
        string text = string.Join("\n", log);
        Assert(answers.Count == 0, "The runner missed a Steam Guard prompt without a trailing newline");
        Assert(text.Contains("test echo [[redacted]] [[redacted]] [[redacted]]", StringComparison.Ordinal) &&
            !text.Contains(password, StringComparison.Ordinal) && !text.Contains(emailCode, StringComparison.Ordinal) &&
            !text.Contains(deviceCode, StringComparison.Ordinal),
            "Expected the log to redact the echoed password and both Steam Guard codes");
    }

    private static void CheckDepotPin(string data, string scratch)
    {
        const string tag = "DepotDownloader_3.4.0";
        string cache = Path.Combine(scratch, "depot-policy");
        var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(data, "versions.json")))!;
        catalog.AsObject().Remove("depotDownloaderTag");
        string initial = DownloadCatalog(cache, data, catalog.ToJsonString());
        Assert(DepotDownloaderSetup.ReadPinnedTag(initial) is null, "Old catalogs should follow the latest release");
        catalog["depotDownloaderTag"] = tag;
        string folder = DownloadCatalog(cache, data, catalog.ToJsonString());
        Assert(folder != initial && DepotDownloaderSetup.ReadPinnedTag(folder) == tag, "A tag-only catalog change was lost");

        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("DepotDownloader.exe").Open())) writer.Write("test executable");

        bool missing = false;
        using var client = new HttpClient(new DepotReply(request =>
        {
            string url = request.RequestUri!.AbsoluteUri;
            string root = DepotDownloaderSetup.RepositoryUrl + "/releases/";
            if (url == root + "tag/" + tag)
                return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request };
            if (url == root + "download/" + tag + "/DepotDownloader-windows-x64.zip")
                return new HttpResponseMessage(missing ? HttpStatusCode.NotFound : HttpStatusCode.OK)
                    { Content = new ByteArrayContent(archive.ToArray()) };
            throw new Exception($"Unexpected DepotDownloader URL {url}");
        }));
        var release = DepotDownloaderSetup.GetReleaseAsync(client, folder, false, default).GetAwaiter().GetResult();
        Assert(release.Pinned && DepotDownloaderSetup.HasUpdate("DepotDownloader_3.5.0", release) &&
            DepotDownloaderSetup.HasUpdate("DepotDownloader_3.3.0", release) &&
            !DepotDownloaderSetup.HasUpdate(tag, release) && !DepotDownloaderSetup.HasUpdate("3.4.0", release),
            "The pinned release must allow downgrades and avoid repeat prompts");
        string root = Directory.CreateDirectory(Path.Combine(scratch, "depot-install")).FullName;
        string installed = DepotDownloaderSetup.PrepareAsync(root, client, null, default, _ => Task.FromResult(folder))
            .GetAwaiter().GetResult();
        Assert(DepotDownloaderSetup.GetInstalledVersion(installed) == tag, "First setup did not install the pinned release");
        File.WriteAllText(installed, "keep current version");
        missing = true;
        bool failed = false;
        try { DepotDownloaderSetup.InstallAsync(root, release, client, null, default).GetAwaiter().GetResult(); }
        catch (HttpRequestException) { failed = true; }
        Assert(failed && File.ReadAllText(installed) == "keep current version", "A missing asset replaced the current downloader");

        catalog["depotDownloaderTag"] = "latest";
        string unpinned = DownloadCatalog(cache, data, catalog.ToJsonString());
        Assert(DepotDownloaderSetup.ReadPinnedTag(unpinned) is null &&
            !DepotDownloaderSetup.HasUpdate("DepotDownloader_3.5.0", release with { Pinned = false }),
            "The latest policy offered an unwanted downgrade");
        catalog["depotDownloaderTag"] = "../invalid";
        File.WriteAllText(Path.Combine(unpinned, "versions.json"), catalog.ToJsonString());
        bool rejected = false;
        try { DepotDownloaderSetup.ReadPinnedTag(unpinned); } catch (InvalidDataException) { rejected = true; }
        Assert(rejected, "Unsafe DepotDownloader tag accepted");
    }

    private static void CheckCatalogUpdates(string data, string scratch)
    {
        string cache = Path.Combine(scratch, "archive-cache");
        JsonNode baseline = JsonNode.Parse(File.ReadAllText(Path.Combine(data, "versions.json")))!;
        int originalCount = baseline["versions"]!.AsArray().Count;
        string current = DownloadCatalog(cache, data, baseline.ToJsonString());
        Assert(CurrentCache(cache) == current, "The app didn't switch to the downloaded catalog");

        using MainForm form = NewCheckForm();
        Field<IList>(form, "_versions").Clear();
        Call(form, "ApplyVersionData", current);
        var oldCatalog = baseline.DeepClone();
        oldCatalog["versions"]!.AsArray().First(v => v!["name"]!.GetValue<string>() == "1.1")!.AsObject().Remove("detectionFiles");
        string older = WriteCatalog(scratch, "without-fingerprint", oldCatalog);
        Assert((bool)Call(form, "ApplyVersionData", older)!, "Could not load a legacy catalog");
        var retained = Field<IList>(form, "_versions").Cast<object>().Single(v => Value<string>(v, "Name") == "1.1");
        Assert(Value<Array>(retained, "DetectionFiles").Length == 1, "An older catalog erased the 1.1 fingerprint");
        Call(form, "ApplyVersionData", current);
        var combo = Field<ComboBox>(form, "_versionComboBox");
        Field<RadioButton>(form, "_downloadAllFilesRadioButton").Checked = true;
        combo.SelectedItem = combo.Items.Cast<object>().Single(v => Value<string>(v, "Name") == "Build 24785517");

        // Add a made-up build to a copy of the catalog for this test
        JsonNode extended = baseline.DeepClone();
        var future = new JsonObject
        {
            ["name"] = "Build 99900001",
            ["displayName"] = "Future revision (Build 99900001)",
            ["size"] = "999999",
            ["manifestIds"] = new JsonArray(Enumerable.Range(0, 8)
                .Select(i => (JsonNode?)JsonValue.Create((900000000000000000L + i).ToString())).ToArray()),
            ["requiresCompleteFileList"] = true,
            ["buildId"] = "99900001"
        };
        extended["versions"]!.AsArray().Add(future);
        current = DownloadCatalog(cache, data, extended.ToJsonString());
        Assert((bool)Call(form, "ApplyVersionData", current)!, "The app rejected a catalog that added a Build entry");
        Assert(combo.Items.Count == originalCount + 1, "The new Build entry is missing from the list");
        Assert(Value<string>(Call(form, "GetSelectedVersion")!, "Name") == "Build 24785517", "Adding a version changed the current selection");
        combo.SelectedIndex = combo.Items.Count - 1;
        Assert(Value<string>(Call(form, "GetSelectedVersion")!, "BuildId") == "99900001", "The new label selected the wrong Build ID");
        Assert(Value<string[]>(Call(form, "GetSelectedVersion")!, "ManifestIds").SequenceEqual(
            future["manifestIds"]!.AsArray().Select(x => x!.GetValue<string>())), "The new label selected the wrong set of Steam manifests");

        future["displayName"] = "Renamed future revision";
        current = DownloadCatalog(cache, data, extended.ToJsonString());
        Call(form, "ApplyVersionData", current);
        Assert(combo.Text == "Renamed future revision", "The renamed build didn't appear in the version list");
        Assert(Value<string>(Call(form, "GetSelectedVersion")!, "Name") == "Build 99900001", "Renaming the build changed its selected ID");
        Assert(Value<string[]>(Call(form, "GetSelectedVersion")!, "ManifestIds").SequenceEqual(
            future["manifestIds"]!.AsArray().Select(x => x!.GetValue<string>())), "Renaming the build changed its Steam manifests");
        using (MainForm restarted = NewCheckForm())
        {
            Field<IList>(restarted, "_versions").Clear();
            Call(restarted, "ApplyVersionData", data);
            Call(restarted, "ApplyVersionData", CurrentCache(cache));
            var reloaded = Field<IList>(restarted, "_versions");
            Assert(reloaded.Count == originalCount + 1, "Reloading the catalog lost the new version");
            Assert(Value<string>(reloaded[reloaded.Count - 1]!, "DisplayName") == "Renamed future revision", "Reloading the catalog brought back the old build name");
        }

        // A numbered build with an incremental file list needs that list in the archive
        JsonNode numeric = future.DeepClone();
        numeric["name"] = "7.0";
        numeric["displayName"] = "7.0 test release";
        numeric["size"] = "999998";
        numeric.AsObject().Remove("buildId");
        numeric["requiresCompleteFileList"] = false;
        numeric["manifestIds"] = new JsonArray(Enumerable.Range(0, 8)
            .Select(i => (JsonNode?)JsonValue.Create((910000000000000000L + i).ToString())).ToArray());
        extended["versions"]!.AsArray().Add(numeric);
        RejectArchive(cache, data, extended.ToJsonString(), null, "The app accepted a new version with a missing file list");
        var extra = new Dictionary<string, string> { ["7.0.txt"] = "DOOMEternalx64vk.exe\n" };
        current = DownloadCatalog(cache, data, extended.ToJsonString(), extra);
        Assert((bool)Call(form, "ApplyVersionData", current)!, "The app failed to load the new numbered version with its file list");
        Assert(combo.Items.Count == originalCount + 2, "The version list is missing one of the two new builds");
        Assert(File.ReadAllText(Path.Combine(Field<string>(form, "_versionDataFolder"), "7.0.txt")) == extra["7.0.txt"], "The new version points to the wrong file list");
        combo.SelectedIndex = combo.Items.Count - 1;
        Assert(Value<string[]>(Call(form, "GetSelectedVersion")!, "ManifestIds").SequenceEqual(
            numeric["manifestIds"]!.AsArray().Select(x => x!.GetValue<string>())), "Selecting the numbered version returned the wrong manifests");
        Assert(DownloadCatalog(cache, data, extended.ToJsonString(), extra) == current, "An unchanged archive replaced the cached catalog");

        JsonNode unlabeled = extended.DeepClone();
        foreach (JsonNode? entry in unlabeled["versions"]!.AsArray()) entry!.AsObject().Remove("displayName");
        current = DownloadCatalog(cache, data, unlabeled.ToJsonString(), extra);
        using (MainForm restarted = NewCheckForm())
        {
            Field<IList>(restarted, "_versions").Clear();
            Call(restarted, "ApplyVersionData", data);
            Call(restarted, "ApplyVersionData", CurrentCache(cache));
            object futureAfterRestart = Field<IList>(restarted, "_versions").Cast<object>()
                .Single(v => Value<string>(v, "Name") == "Build 99900001");
            Assert(Value<string>(futureAfterRestart, "DisplayName") == "Renamed future revision",
                "The older catalog erased a downloaded label after restart");
        }

        future["displayName"] = "Build 99900001";
        current = DownloadCatalog(cache, data, extended.ToJsonString(), extra);
        Call(form, "ApplyVersionData", current);
        object explicitlyReset = Field<IList>(form, "_versions").Cast<object>()
            .Single(v => Value<string>(v, "Name") == "Build 99900001");
        Assert(Value<string>(explicitlyReset, "DisplayName") == "Build 99900001", "The app kept the cached label after the catalog supplied a new one");
        future["displayName"] = "Renamed future revision";
        current = DownloadCatalog(cache, data, extended.ToJsonString(), extra);
        Call(form, "ApplyVersionData", current);

        JsonNode invalid = extended.DeepClone();
        invalid["versions"]!.AsArray().Last()!["displayName"] = "Renamed future revision";
        RejectArchive(cache, data, invalid.ToJsonString(), extra, "A catalog with duplicate names replaced the cached copy");
        invalid = extended.DeepClone();
        invalid["versions"]!.AsArray().Last()!["manifestIds"]!.AsArray().RemoveAt(0);
        RejectArchive(cache, data, invalid.ToJsonString(), extra, "A catalog with missing manifest IDs replaced the cached copy");
        RejectArchive(cache, data, "{ invalid JSON", extra, "Invalid JSON replaced the cached catalog");
        using (var offline = new HttpClient(new ArchiveHandler([], HttpStatusCode.ServiceUnavailable)))
        {
            bool failed = false;
            try { RefreshCache(cache, offline, CancellationToken.None); }
            catch (HttpRequestException) { failed = true; }
            Assert(failed && CurrentCache(cache) == current, "A network error changed the cached catalog");
        }
        using (var client = new HttpClient(new ArchiveHandler(Archive(data, extended.ToJsonString(), extra))))
        {
            bool cancelled = false;
            try { RefreshCache(cache, client, new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            Assert(cancelled && CurrentCache(cache) == current, "Cancelling the update changed the cached catalog");
        }

        // Reject the older catalog while the cache still points to the newer one
        RejectArchive(cache, data, baseline.ToJsonString(), null, "An older archive replaced newer versions on disk");
        Assert((bool)Call(form, "ApplyVersionData", CurrentCache(cache))!, "The cached catalog has the wrong number of builds");
        Assert(Field<IList>(form, "_versions").Count == originalCount + 2, "Trying an older update made one of the two new builds disappear");
        Assert(!Directory.EnumerateDirectories(cache, "staging-*").Any(), "An update left a temporary staging folder behind");
    }

    private static MainForm NewCheckForm() => (MainForm)Activator.CreateInstance(typeof(MainForm), Hidden, null,
        [new UserSettings(), (Func<UserSettings, bool>)(_ => true)], null)!;

    private static string DownloadCatalog(string cache, string data, string json, Dictionary<string, string>? extra = null)
    {
        using var client = new HttpClient(new ArchiveHandler(Archive(data, json, extra)));
        return RefreshCache(cache, client, CancellationToken.None);
    }

    private static string RefreshCache(string cache, HttpClient client, CancellationToken token) =>
        ((Task<string>)CacheType.GetMethod("RefreshAsync", Hidden)!.Invoke(null, [cache, client, token])!).GetAwaiter().GetResult();

    private static string? CurrentCache(string cache) => (string?)CacheType.GetMethod("FindCurrentFolder", Hidden)!.Invoke(null, [cache]);

    private static void RejectArchive(string cache, string data, string json, Dictionary<string, string>? extra, string message)
    {
        string? before = CurrentCache(cache);
        bool rejected = false;
        try { DownloadCatalog(cache, data, json, extra); }
        catch (Exception error) when (error is InvalidDataException or JsonException) { rejected = true; }
        Assert(rejected && CurrentCache(cache) == before, message);
    }

    private static byte[] Archive(string data, string json, Dictionary<string, string>? extra)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry("EternalDownpatcher-main/data/" + name).Open());
                writer.Write(content);
            }
            Add("versions.json", json);
            foreach (string file in Directory.EnumerateFiles(data, "*.txt")) Add(Path.GetFileName(file), File.ReadAllText(file));
            if (extra is not null) foreach (var pair in extra) Add(pair.Key, pair.Value);
        }
        return bytes.ToArray();
    }

    private sealed class ArchiveHandler(byte[] archive, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.RequestUri?.AbsoluteUri != "https://codeload.github.com/mrshadowq5/EternalDownpatcher/zip/refs/heads/main")
                throw new InvalidOperationException("Unexpected catalog URL.");
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(archive) });
        }
    }
}
