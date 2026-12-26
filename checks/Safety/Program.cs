using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EternalDownpatcher.WinForms;

internal static class Checks
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "fixtures-" + Guid.NewGuid().ToString("N"));
    private static int _assertions;
    private static string[] Ids => Enumerable.Range(1, 8).Select(id => id.ToString()).ToArray();

    private static async Task Main(string[] args)
    {
        if (args is ["crash-apply", string game, string payload, string backup])
        {
            PatchBackup.Apply(payload, game, backup, default, count => { if (count == 1) Environment.Exit(23); }, ["a.bin", "new/b.bin"]);
            Environment.Exit(24);
        }
        if (args is ["crash-direct", string directGame, string writeMode])
        {
            var plan = new GameDownloadPlan(false, false, "unused", directGame, Ids, ["game.bin", "extra.bin"]);
            await GameDownloadOperation.ExecuteAsync(plan, (folder, _, _) =>
            {
                if (writeMode == "changed") Write(folder, "extra.bin", "EDIT");
                Environment.Exit(25);
                return Task.CompletedTask;
            }, (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default);
            throw new Exception("The test process kept running after the simulated crash");
        }
        Directory.CreateDirectory(Root);
        await CheckSteamSignIn();
        await CheckExistingCopy();
        await CheckSelection();
        await CheckStagedRollback();
        CheckBackupChain();
        await CheckAutomaticPatching();
        CheckCorruptBackup();
        CheckModifiedGame();
        CheckMissingExecutable();
        CheckCancellation();
        CheckApplyFailure();
        CheckInterruptedRestore();
        CheckProcessCrash();
        CheckDirectCrash();
        CheckIncompleteMetadata();
        CheckLegacy();
        CheckLocking();
        await CheckDownloadModes();
        await CheckEarlyDirectFailure();
        await CheckStandaloneOutput();
        await CheckReusedFiles();
        await CheckSeveralCopies();
        await CheckAutomaticSources();
        await CheckDriveSearchCache();
        await CheckSelectiveUpgrade(true);
        await CheckSelectiveUpgrade(false);
        await CheckLocalFileProgress();
        await CheckOverlappingDownloads();
        await CheckIncompleteDownload();
        Console.WriteLine($"PASS: {_assertions} file and backup checks passed");
    }

    private static string Folder(string name)
    {
        string path = Path.Combine(Root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private static async Task CheckSeveralCopies()
    {
        string main = Folder("steam-install"), old = Folder("copy-1.1"), output = Folder("standalone-1.1");
        Write(old, "maps/a", "old map");
        Write(old, "sound/b", "wrong");
        Write(main, "sound/b", "right");
        Write(main, "maps/a", "new map");
        ManifestFile[] targets = [FileEntry("maps/a", "old map"), FileEntry("sound/b", "right"), FileEntry("absent", "net")];
        var reused = await DownloadedPayload.ReuseFromCopiesAsync([old, main, old], output, targets, default);
        Assert(reused.Paths.SetEquals(["maps/a", "sound/b"]) && reused.Bytes == 12, "Did not combine validated files from both versions");
        Assert(Read(output, "maps/a") == "old map" && Read(output, "sound/b") == "right", "Incorrect file from another version");
        Assert(Read(old, "sound/b") == "wrong" && Read(main, "maps/a") == "new map", "Source install was modified");
        Assert(!File.Exists(Path.Combine(output, "absent")), "Missing Steam file unexpectedly present");
    }

    private static async Task CheckAutomaticSources()
    {
        string steam = Folder("auto-steam"), alternate = Folder("auto-copy"), partial = Folder("auto-partial");
        Write(steam, "a", "A"); Write(steam, "b", "B"); Write(steam, "large", "short");
        Write(alternate, "large", "0123456789"); Write(alternate, "a", "A");
        Write(partial, "large", "0123456789");
        ManifestFile[] targets = [FileEntry("a", "A"), FileEntry("b", "B"), FileEntry("large", "0123456789"), FileEntry("net", "missing")];
        List<(string Path, long Bytes)> checkedSources = [];
        List<(string Path, int Count, long Bytes)> copied = [];
        var options = new LocalSourceOptions(Checking: (path, size) => checkedSources.Add((path, size)),
            Copied: (path, count, size) => copied.Add((path, count, size)));
        var exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { partial };
        var result = await DownloadedPayload.ReuseFromCopiesAsync([steam, partial, alternate, alternate], Folder("auto-out"),
            targets, default, matchingSources: exact, options: options);
        Assert(checkedSources.SequenceEqual([(alternate, 11L), (steam, 1L)]),
            "Auto did not prioritize the most useful bytes and rescore after each source");
        Assert(copied.SequenceEqual([(alternate, 2, 11L), (steam, 1, 1L)]) && result.Bytes == 12 &&
            result.Paths.SetEquals(["a", "b", "large"]), "Wrong per-source totals or files left for Steam");

        checkedSources.Clear();
        await DownloadedPayload.ReuseFromCopiesAsync([alternate, partial, steam], Folder("auto-manual"), targets, default,
            matchingSources: exact, options: options with { PreferredFolder = steam });
        Assert(checkedSources.SequenceEqual([(steam, 2L), (partial, 10L)]),
            "Manual priority or exact-version tie breaker was lost");

        checkedSources.Clear();
        string resumed = Folder("auto-resumed");
        Write(resumed, "large", "0123456789");
        (int Count, long Bytes) kept = default;
        result = await DownloadedPayload.ReuseFromCopiesAsync([alternate, steam], resumed, targets, default,
            reuseDestination: true, options: options with { Kept = (count, size) => kept = (count, size) });
        Assert(kept == (1, 10L) && result.Bytes == 12 && checkedSources.SequenceEqual([(steam, 2L)]),
            "Verified destination files skewed source selection or were counted twice");
        checkedSources.Clear();
        await DownloadedPayload.ReuseFromCopiesAsync([alternate, steam], resumed, targets[..3], default,
            reuseDestination: true, options: options with { LookupFiles = _ => throw new Exception("Unnecessary lookup") });
        Assert(checkedSources.Count == 0, "A complete destination still triggered a source scan");

        // The large file in Steam is the right length but from a different build.
        Write(steam, "large", "XXXXXXXXXX");
        var older = ManifestRollbackPlanner.Merge(Snapshot(targets[0], targets[1], FileEntry("large", "XXXXXXXXXX")));
        var cached = options with { LookupFiles = path => path == steam ? older : null };
        checkedSources.Clear();
        result = await DownloadedPayload.ReuseFromCopiesAsync([steam, alternate], Folder("auto-cached"), targets, default, options: cached);
        Assert(checkedSources.SequenceEqual([(alternate, 11L), (steam, 1L)]) && result.Bytes == 12,
            "Auto treated different same-length content in a cached manifest as a match");

        // Stale metadata must never admit corrupted bytes or hide a locally repaired file.
        Write(alternate, "large", "XXXXXXXXXX"); Write(steam, "large", "0123456789");
        checkedSources.Clear(); copied.Clear();
        string mixed = Folder("auto-mixed");
        result = await DownloadedPayload.ReuseFromCopiesAsync([steam, alternate], mixed, [targets[2]], default,
            matchingSources: new HashSet<string> { alternate }, options: cached);
        Assert(copied.SequenceEqual([(alternate, 0, 0L), (steam, 1, 10L)]) && Read(mixed, "large") == "0123456789" &&
            result.Bytes == 10 && !File.Exists(Path.Combine(mixed, ".DepotDownloader", "reuse.tmp")),
            "A bad exact copy or stale source manifest defeated verified fallback");
        using var stop = new CancellationTokenSource();
        await RejectAsync<OperationCanceledException>(() => DownloadedPayload.ReuseFromCopiesAsync([steam, alternate],
            Folder("auto-cancel"), targets, stop.Token, options: options with { LookupFiles = _ => { stop.Cancel(); return null; } }),
            "Cancellation while comparing local sources was ignored");
    }

    private static async Task CheckSelectiveUpgrade(bool backup)
    {
        string game = Folder($"upgrade-game-{backup}"), staging = Folder($"upgrade-staging-{backup}");
        string donor = Folder($"upgrade-source-{backup}");
        const string exe = "DOOMEternalx64vk.exe";
        Write(game, exe, "old"); Write(game, "keep", "same"); Write(game, "partial", "wrong");
        Write(game, "mod", "custom"); Write(donor, exe, "new"); Write(donor, "partial", "right");
        var old = Snapshot(FileEntry(exe, "old"), FileEntry("keep", "same"), FileEntry("partial", "wrong"));
        var newer = Snapshot(FileEntry(exe, "new"), FileEntry("keep", "same"), FileEntry("partial", "right"), FileEntry("added", "Steam"));
        var selection = ManifestRollbackPlanner.Compare(old, newer, game, [exe]);
        Assert(selection.Files.ToHashSet().SetEquals([exe, "partial", "added"]), "Upgrade selected an unchanged file");
        var plan = new GameDownloadPlan(false, backup, staging, game, Ids, selection.Files);
        var result = await GameDownloadOperation.ExecuteAsync(plan, async (folder, verify, token) =>
        {
            Assert(verify == !backup, "Upgrade must request extra validation only for the live installation");
            var targets = selection.TargetFiles.Where(f => selection.Files.Contains(f.Path)).ToArray();
            var reused = await DownloadedPayload.ReuseFromCopiesAsync([donor], folder, targets, token, reuseDestination: true);
            Assert(reused.Paths.SetEquals([exe, "partial"]), "Upgrade failed to reuse both changed files");
            var left = targets.Where(f => !reused.Paths.Contains(f.Path)).Select(f => f.Path).ToArray();
            Assert(left.SequenceEqual(["added"]), "Upgrade requested the wrong files from Steam");
            Write(folder, "added", "Steam");
            var resumed = await DownloadedPayload.ReuseFromCopiesAsync([], folder, targets, token, reuseDestination: true);
            Assert(resumed.Paths.Count == targets.Length, "A complete upgrade still needed a download on resume");
        }, (folder, token) => backup ? DownloadedPayload.VerifyAsync(folder, selection, token) :
            DownloadedPayload.VerifyInstallationAsync(folder, selection, token), () => { }, _ => { }, _ => { }, default);
        await DownloadedPayload.VerifyInstallationAsync(game, selection, default);
        Assert(Read(game, "mod") == "custom" && Read(donor, exe) == "new", "Upgrade changed unrelated files or a donor installation");
        if (backup)
        {
            PatchBackup.Restore(result.BackupFolder!, game);
            Assert(Read(game, exe) == "old" && Read(game, "partial") == "wrong" && !File.Exists(Path.Combine(game, "added")),
                "Restoring the upgrade backup did not recover the original game");
        }
    }

    private static async Task CheckDriveSearchCache()
    {
        string drive = Folder("cache-drive"), old = Path.Combine(drive, "old");
        Write(old, "one.old", "GOOD");
        Write(old, "two.old", "DATA");
        ManifestFile[] targets = [FileEntry("one", "GOOD"), FileEntry("two", "DATA")];
        var remembered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cold = await DownloadedPayload.ReuseFromCopiesAsync([], Folder("cache-cold"), targets, default,
            searchRoots: [drive], foundFolder: path => remembered.Add(path));
        Assert(cold.Paths.Count == 2 && remembered.SetEquals([old]), "Search did not learn the donor directory");
        var visited = new List<string>();
        var warm = await DownloadedPayload.ReuseFromCopiesAsync([], Folder("cache-warm"), targets, default,
            searchRoots: [drive], scanningDrive: visited.Add, rememberedFolders: remembered);
        Assert(warm.Paths.Count == 2 && visited.SequenceEqual([old]), "A complete cached donor triggered a full scan");

        Write(old, "two.old", "EDIT");
        Write(Path.Combine(old, "moved"), "renamed", "DATA");
        visited.Clear();
        string output = Folder("cache-repair");
        var repaired = await DownloadedPayload.ReuseFromCopiesAsync([], output, targets, default,
            searchRoots: [drive], scanningDrive: visited.Add, rememberedFolders: remembered.ToArray(),
            foundFolder: path => remembered.Add(path));
        Assert(repaired.Paths.Count == 2 && Read(output, "two") == "DATA" && visited.SequenceEqual([old, drive])
            && remembered.Contains(Path.Combine(old, "moved")), "Changed donor did not fall back to a newly discovered folder");
        var excluded = await DownloadedPayload.ReuseFromCopiesAsync([], Folder("cache-excluded"), targets, default,
            searchRoots: [], rememberedFolders: remembered);
        Assert(excluded.Paths.Count == 0, "A remembered folder bypassed drive exclusions");
    }

    private static async Task CheckLocalFileProgress()
    {
        string source = Folder("reuse-progress-source"), output = Folder("reuse-progress-output");
        const string relative = "large.bin";
        var data = new byte[2 * 1024 * 1024 + 19];
        new Random(11).NextBytes(data);
        File.WriteAllBytes(Path.Combine(source, relative), data);
        ManifestFile target = new(relative, data.Length, Convert.ToHexString(SHA1.HashData(data)));
        var events = new List<LocalFileProgress>();
        var copied = await DownloadedPayload.ReuseFromCopiesAsync([source], output, [target], default, events.Add);
        Assert(copied.Bytes == data.Length && File.ReadAllBytes(Path.Combine(output, relative)).SequenceEqual(data),
            "Progress reporting changed the reused payload");
        Assert(events.All(e => e.Path == relative && e.Size == data.Length) &&
            events.TakeWhile(e => !e.Copying).Count() == events.Count(e => !e.Copying),
            "Wrong path, size or phase order for local progress");
        var matching = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { source };
        string singlePass = Folder("reuse-single-pass");
        events.Clear();
        var result = await DownloadedPayload.ReuseFromCopiesAsync([source], singlePass, [target], default, events.Add,
            matchingSources: matching);
        Assert(result.Bytes == data.Length && events.Count > 0 && events.All(e => e.Copying)
            && File.ReadAllBytes(Path.Combine(singlePass, relative)).SequenceEqual(data), "Matching donor required two passes or copied incorrect bytes");
        string mismatch = Folder("reuse-single-pass-invalid");
        File.WriteAllText(Path.Combine(mismatch, relative), "keep");
        var wrongHash = target with { Sha1 = new string('0', 40) };
        result = await DownloadedPayload.ReuseFromCopiesAsync([source], mismatch, [wrongHash], default,
            reuseDestination: true, matchingSources: matching);
        Assert(result.Paths.Count == 0 && File.ReadAllText(Path.Combine(mismatch, relative)) == "keep"
            && !File.Exists(Path.Combine(mismatch, ".DepotDownloader", "reuse.tmp")), "Invalid donor overwrote destination");
        events.Clear();
        await DownloadedPayload.ReuseFromCopiesAsync([source], Folder("reuse-two-pass"), [target], default, events.Add);
        foreach (bool copying in new[] { false, true })
        {
            long[] bytes = events.Where(e => e.Copying == copying).Select(e => e.Bytes).ToArray();
            Assert(bytes.Length > 2 && bytes.First() == 0 && bytes.Last() == data.Length &&
                bytes.SequenceEqual(bytes.Order()) && bytes.Any(n => n > 0 && n < data.Length),
                "A large file did not produce incremental progress");
            string cancelled = Folder("reuse-cancel-" + copying);
            using var stop = new CancellationTokenSource();
            await RejectAsync<OperationCanceledException>(() => DownloadedPayload.ReuseFromCopiesAsync([source], cancelled,
                [target], stop.Token, e => { if (e.Copying == copying && e.Bytes > 0) stop.Cancel(); }),
                "Cancellation during local I/O was ignored");
            Assert(!File.Exists(Path.Combine(cancelled, relative)) && !File.Exists(Path.Combine(cancelled, ".DepotDownloader", "reuse.tmp")),
                "Cancelled work left a partial file");
            var resumed = await DownloadedPayload.ReuseFromCopiesAsync([source], cancelled, [target], default);
            Assert(resumed.Bytes == data.Length, "Could not resume a cancelled local copy");
        }
    }

    private static async Task CheckReusedFiles()
    {
        string source = Folder("reuse-source"), output = Folder("reuse-output");
        Write(source, "data/good", "match");
        Write(source, "wrong", "0123");
        Write(source, "resume", "done");
        Write(output, "resume", "keep");
        ManifestFile[] files = [FileEntry("data/good", "match"), FileEntry("wrong", "1234"),
            FileEntry("missing", "absent"), FileEntry("resume", "done")];
        var result = await DownloadedPayload.ReuseFromInstallationAsync(source, output, files, default);
        Assert(result.Bytes == 5 && result.Paths.SetEquals(["data/good"]), "Wrong list of files excluded from Steam");
        Assert(Read(output, "data/good") == "match" && Read(output, "resume") == "keep", "Incorrect local copy or resume");
        Assert(!File.Exists(Path.Combine(output, "wrong")) && !File.Exists(Path.Combine(output, "missing")),
            "A missing file or equal-length hash mismatch was accepted");
        await RejectAsync<InvalidOperationException>(() => DownloadedPayload.ReuseFromInstallationAsync(source, source, files, default),
            "Reused files into the source installation");
        await RejectAsync<OperationCanceledException>(() => DownloadedPayload.ReuseFromInstallationAsync(source, output, files, new(true)),
            "Ignored cancellation when reusing installed files");
    }
    private static void Write(string folder, string path, string value)
    {
        string full = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, value);
    }
    private static string Read(string folder, string path) => File.ReadAllText(Path.Combine(folder, path));
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _assertions++;
    }
    private static void Reject<T>(Action action, string message) where T : Exception
    {
        try { action(); }
        catch (T) { _assertions++; return; }
        throw new Exception(message);
    }
    private static async Task RejectAsync<T>(Func<Task> action, string message) where T : Exception
    {
        try { await action(); }
        catch (T) { _assertions++; return; }
        throw new Exception(message);
    }
    private static ManifestFile FileEntry(string path, string value) => new(path, Encoding.UTF8.GetByteCount(value),
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(value))));
    private static SteamManifest[] Snapshot(params ManifestFile[] files) => SteamManifestCache.DepotIds
        .Select((id, index) => new SteamManifest(id, (index + 1).ToString(), index == 0 ? files : [])).ToArray();

    private static async Task CheckExistingCopy()
    {
        string game = Folder("existing-copy"), root = Folder("offline-manifests");
        const string exe = "DOOMEternalx64vk.exe";
        Write(game, exe, "EXE!");
        Write(game, "data.bin", "GOOD");
        var target = Snapshot(FileEntry(exe, "EXE!"), FileEntry("data.bin", "GOOD"));
        foreach (var depot in target)
        {
            using var payload = new MemoryStream();
            using var records = new BinaryWriter(payload);
            foreach (var file in depot.Files)
            {
                using var mapping = new MemoryStream();
                using var fields = new BinaryWriter(mapping);
                fields.Write((byte)10); fields.Write(file.Path);
                fields.Write((byte)16); fields.Write7BitEncodedInt64(file.Size);
                fields.Write((byte)42); fields.Write((byte)20); fields.Write(Convert.FromHexString(file.Sha1));
                records.Write((byte)10); records.Write7BitEncodedInt((int)mapping.Length); records.Write(mapping.ToArray());
            }
            WriteManifest(root, new ManifestRequest(depot.DepotId, depot.ManifestId), payload.ToArray());
        }
        SteamManifestCache LocalOnly() => new(root, [], (_, _, _) => throw new Exception("Ranking requested a download"));
        Assert(LocalOnly().GetLocalFiles(Ids, default)?["data.bin"].Sha1 == target[0].Files[1].Sha1,
            "A complete local manifest set was unavailable for ranking");
        Task Check(CancellationToken token = default) => GameDownloadOperation.VerifyExistingCopyAsync(
            game, Ids, new SteamManifestCache(root, [], null), token);
        await Check();
        await RejectAsync<OperationCanceledException>(() => Check(new(true)), "Ignored offline cancellation");
        Write(game, "data.bin", "BAD!");
        await RejectAsync<InvalidDataException>(() => Check(), "Opened a damaged copy with a valid executable");
        Assert(Read(game, "data.bin") == "BAD!", "The offline check modified the installation");
        File.Delete(Path.Combine(game, "data.bin"));
        await RejectAsync<FileNotFoundException>(() => Check(), "Opened a copy missing a game file");
        Write(game, "data.bin", "GOOD");
        File.Delete(Path.Combine(root, $"{target[^1].DepotId}_{target[^1].ManifestId}.manifest"));
        Assert(LocalOnly().GetLocalFiles(Ids, default) is null, "Incomplete manifests were trusted when ranking folders");
        await RejectAsync<FileNotFoundException>(() => Check(), "Opened a copy without all eight manifests");
        Assert(!Directory.EnumerateDirectories(root).Any(), "Offline verification created a download folder");
    }

    private static void WriteManifest(string directory, ManifestRequest request, byte[] payload)
    {
        using var metadata = new MemoryStream();
        using var fields = new BinaryWriter(metadata);
        fields.Write((byte)8); fields.Write7BitEncodedInt(request.DepotId);
        fields.Write((byte)16); fields.Write7BitEncodedInt64(long.Parse(request.ManifestId));
        fields.Write((byte)72); fields.Write7BitEncodedInt64(SteamManifestReader.Crc32(BitConverter.GetBytes(payload.Length), payload));
        using var manifest = new BinaryWriter(File.Create(Path.Combine(directory, $"{request.DepotId}_{request.ManifestId}.manifest")));
        manifest.Write(0x71F617D0u); manifest.Write(payload.Length); manifest.Write(payload);
        manifest.Write(0x1F4812BEu); manifest.Write((int)metadata.Length); manifest.Write(metadata.ToArray());
        manifest.Write(0x1B81B817u); manifest.Write(0); // Signature section
        manifest.Write(0x32C415ABu);
    }

    private static async Task CheckSteamSignIn()
    {
        string cacheRoot = Folder("steam-sign-in");
        var batches = new List<ManifestRequest[]>();
        var cache = new SteamManifestCache(cacheRoot, [], (requests, staging, token) =>
        {
            batches.Add(requests.ToArray());
            string directory = Directory.CreateDirectory(Path.Combine(staging, ".DepotDownloader")).FullName;
            foreach (var request in requests) WriteManifest(directory, request, []);
            return Task.CompletedTask;
        });

        await cache.ConfirmSteamAccessAsync(Ids, default);
        await cache.SnapshotAsync(Ids, default);
        Assert(batches.Count == 2 && batches[0].Length == 1 && batches[0][0].DepotId == SteamManifestCache.DepotIds[0] &&
            batches[1].Select(request => request.DepotId).SequenceEqual(SteamManifestCache.DepotIds.Skip(1)),
            "Planning should reuse the base manifest obtained during sign-in");
        await cache.ConfirmSteamAccessAsync(Ids, default);
        Assert(batches.Count == 3 && batches[2].SequenceEqual(batches[0]),
            "Cached manifests must not count as a new Steam sign-in");

        var denied = new SteamManifestCache(cacheRoot, [], (_, _, _) => throw new InvalidOperationException("fixture: access denied"));
        await RejectAsync<InvalidOperationException>(() => denied.ConfirmSteamAccessAsync(Ids, default),
            "Cached manifests masked an unsuccessful login");
        var skipped = new SteamManifestCache(cacheRoot, [], (_, _, _) => Task.CompletedTask);
        await RejectAsync<IOException>(() => skipped.ConfirmSteamAccessAsync(Ids, default),
            "A successful exit without the requested manifest was accepted");
        using var stop = new CancellationTokenSource();
        var cancelled = new SteamManifestCache(cacheRoot, [], (_, _, token) =>
        {
            stop.Cancel();
            return Task.FromCanceled(token);
        });
        await RejectAsync<OperationCanceledException>(() => cancelled.ConfirmSteamAccessAsync(Ids, stop.Token),
            "Cancelling sign-in must stop the operation");
        Assert(!Directory.EnumerateDirectories(cacheRoot).Any(), "Sign-in left staging files after completion or cancellation");
    }

    private static async Task CheckSelection()
    {
        string game = Folder("selection"), payload = Folder("selection-payload");
        Write(game, "good.bin", "GOOD");
        Write(game, "bad.bin", "BAD!");
        Write(game, "short.bin", "x");
        Write(payload, "DOOMEternalx64vk.exe", "EXE!");
        SteamManifest[] target = Snapshot(FileEntry("DOOMEternalx64vk.exe", "EXE!"), FileEntry("good.bin", "GOOD"),
            FileEntry("bad.bin", "GOOD"), FileEntry("short.bin", "GOOD"), FileEntry("missing.bin", "GOOD"));
        ManifestSelection selection = ManifestRollbackPlanner.Compare(target, target, game, ["DOOMEternalx64vk.exe"]);
        Assert(selection.Files.Contains("bad.bin"), "bad.bin was skipped even though its contents changed");
        Assert(selection.Files.Contains("short.bin") && selection.Files.Contains("missing.bin"), "The download list should include both short.bin and missing.bin");
        Assert(!selection.Files.Contains("good.bin"), "good.bin already matches the manifest, but it was queued for download");
        Assert(selection.SelectedBytes == 16, "Expected 16 bytes in the repair download");
        foreach (string file in new[] { "bad.bin", "short.bin", "missing.bin" }) Write(payload, file, "GOOD");
        await DownloadedPayload.VerifyAsync(payload, selection, default);
        await DownloadedPayload.VerifyRetainedAsync(game, selection, default);
        Write(game, "good.bin", "BAD!");
        await RejectAsync<InvalidDataException>(() => DownloadedPayload.VerifyRetainedAsync(game, selection, default),
            "Verification missed the change to good.bin during the download");
        await RejectAsync<InvalidDataException>(() => DownloadedPayload.VerifyInstallationAsync(game, selection, default),
            "Full verification accepted a missing or damaged game file");
        ManifestSelection full = ManifestRollbackPlanner.Compare(null, target, null, ["DOOMEternalx64vk.exe"]);
        Assert(full.Files.Length == 5, "Expected all five files in the separate download");
        using CancellationTokenSource cancel = new();
        cancel.Cancel();
        Reject<OperationCanceledException>(() => ManifestRollbackPlanner.Compare(target, target, game, [], cancel.Token),
            "The planner kept going after cancellation");
    }

    private static async Task CheckStagedRollback()
    {
        string game = Folder("staged-rollback"), output = Folder("staged-payload");
        Write(game, "game.exe", "NEW");
        Write(game, "healthy", "GOOD");
        Write(game, "damaged", "BAD!");
        Write(game, "removed", "KEEP");
        var target = Snapshot(FileEntry("game.exe", "OLD"), FileEntry("healthy", "GOOD"),
            FileEntry("damaged", "GOOD"), FileEntry("removed", "KEEP"), FileEntry("missing", "DATA"));
        var selection = ManifestRollbackPlanner.Compare(target, target, game, ["game.exe"], deferRetainedHashes: true);
        Assert(selection.Files.SequenceEqual(new[] { "game.exe", "missing" }), "The initial rollback plan read same-size files or skipped a missing file");
        var stamps = new Dictionary<string, PatchBackup.FileStamp>(StringComparer.OrdinalIgnoreCase);
        var applied = selection.Files.ToList();
        var plan = new GameDownloadPlan(false, true, output, game, Ids, applied);
        var result = await GameDownloadOperation.ExecuteAsync(plan, (folder, validate, _) =>
        {
            Assert(!validate, "A fresh patch workspace requested an extra validation pass");
            Write(folder, "game.exe", "OLD");
            Write(folder, "missing", "DATA");
            File.Delete(Path.Combine(game, "removed"));
            return Task.CompletedTask;
        }, async (folder, token) =>
        {
            var repairs = await DownloadedPayload.VerifyStagedRollbackAsync(game, folder, selection, files =>
            {
                Assert(files.SequenceEqual(new[] { "damaged", "removed" }), "Rollback requested unrelated or missed damaged files");
                Write(folder, "damaged", "GOOD");
                Write(folder, "removed", "KEEP");
                return Task.CompletedTask;
            }, token, stamps: stamps);
            applied.AddRange(repairs);
        }, () => { }, _ => { }, _ => { }, default, stamps);
        Assert(applied.All(path => stamps.ContainsKey(PathSafety.Resolve(output, path))), "Missing verified stamp after repair");
        Assert(result.AppliedFiles == 4 && Read(game, "damaged") == "GOOD" && Read(game, "removed") == "KEEP",
            "Late repairs did not reach the installation");
        var none = await DownloadedPayload.VerifyStagedRollbackAsync(game, output, selection,
            _ => throw new Exception("Clean retained files triggered a second download"), default);
        Assert(none.Length == 0, "A clean installation required repairs");
        PatchBackup.Restore(result.BackupFolder!, game);
        Assert(Read(game, "damaged") == "BAD!" && Read(game, "game.exe") == "NEW" &&
            !File.Exists(Path.Combine(game, "missing")) && !File.Exists(Path.Combine(game, "removed")),
            "The backup did not cover the late repairs");

        await RejectAsync<InvalidDataException>(() => DownloadedPayload.VerifyStagedRollbackAsync(game, output, selection, _ =>
        {
            Write(game, "healthy", "EDIT");
            return Task.CompletedTask;
        }, default), "Rollback ignored a concurrent change during the repair download");
        Write(game, "healthy", "GOOD");
        await RejectAsync<InvalidDataException>(() => DownloadedPayload.VerifyStagedRollbackAsync(game, output, selection, _ =>
        {
            Write(output, "damaged", "FAIL");
            return Task.CompletedTask;
        }, default), "A damaged repair payload passed verification");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await RejectAsync<OperationCanceledException>(() => DownloadedPayload.VerifyStagedRollbackAsync(game, output, selection,
            _ => throw new Exception("Cancelled rollback requested a repair"), cancel.Token), "Cancelled verification continued");
    }

    private static async Task CheckAutomaticPatching()
    {
        string game = Folder("DOWNPATCH_FILES");
        Write(game, "base/game.bin", "original");
        string unrelated = Path.Combine(game, "EternalDownpatcher_Backup_20000101_010101_abcd1234");
        Write(unrelated, "private.txt", "keep");
        Write(unrelated, PatchBackup.ManifestName, "{");
        string workspace = "";
        async Task<string> Patch(string value, bool clean = true, bool fail = false)
        {
            var plan = new GameDownloadPlan(false, true, null, game, Ids, ["base/game.bin"], clean);
            var result = await GameDownloadOperation.ExecuteAsync(plan, (path, _, _) =>
            {
                workspace = path;
                PathSafety.RequireSeparate(path, game);
                Write(path, "base/game.bin", value);
                return Task.CompletedTask;
            }, (_, _) => fail ? throw new InvalidDataException("bad payload") : Task.CompletedTask,
                () => { }, _ => { }, _ => { }, default);
            Assert(!Directory.Exists(workspace), "Automatic patch workspace survived the download");
            return result.BackupFolder!;
        }

        string first = await Patch("one"), second = await Patch("two");
        Assert(Directory.Exists(first) && Directory.Exists(second), "Cleanup ran before three backups existed");
        await RejectAsync<InvalidDataException>(() => Patch("broken", fail: true), "Invalid patch passed");
        Assert(!Directory.Exists(workspace) && Directory.Exists(first) && Directory.Exists(second) &&
            Read(game, "base/game.bin") == "two", "Failed verification changed the game or left temporary files");
        await RejectAsync<OperationCanceledException>(() => GameDownloadOperation.ExecuteAsync(
            new GameDownloadPlan(false, true, null, game, Ids, ["base/game.bin"], true),
            (path, _, _) =>
            {
                workspace = path;
                Write(path, "partial.bin", "partial");
                throw new OperationCanceledException();
            }, (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "Cancellation was ignored");
        Assert(!Directory.Exists(workspace) && Directory.Exists(first) && Directory.Exists(second) &&
            Read(game, "base/game.bin") == "two", "Cancellation left temporary files or affected backups");
        string third = await Patch("three");
        Assert(!Directory.Exists(first) && !Directory.Exists(second) && Directory.Exists(third) &&
            Read(unrelated, "private.txt") == "keep", "Cleanup removed the wrong backups");
        Assert(PatchBackup.Restore(third, game) && Read(game, "base/game.bin") == "two",
            "The newest backup could not be restored after cleanup");
        Assert(JsonNode.Parse(Read(game, PatchBackup.ChainName))!["CurrentBackupId"] is null,
            "Restoring the last backup left a dangling parent");

        first = await Patch("four", false);
        second = await Patch("five", false);
        string kept = await Patch("six", false);
        Assert(Directory.Exists(first) && Directory.Exists(second), "Cleanup ran despite the option being off");
        Write(first, "extra.txt", "personal");
        string latest = await Patch("seven");
        Assert(Directory.Exists(second) && Read(first, "extra.txt") == "personal" &&
            Read(game, "base/game.bin") == "seven", "Unexpected content was deleted or the patch was undone");
        File.Delete(Path.Combine(first, "extra.txt"));
        string last = await Patch("eight");
        Assert(!Directory.Exists(first) && !Directory.Exists(second) && Directory.Exists(kept)
            && Directory.Exists(latest) && Directory.Exists(last) && Directory.Exists(third),
            "Cleanup should prune exactly the two oldest active backups");
        Assert(PatchBackup.Restore(last, game) && PatchBackup.Restore(latest, game) && PatchBackup.Restore(kept, game) &&
            Read(game, "base/game.bin") == "five", "The retained backup chain broke");
    }

    private static void CheckBackupChain()
    {
        string game = Folder("chain"), first = Folder("chain-first"), second = Folder("chain-second");
        Write(game, "a.bin", "latest-a"); Write(game, "b.bin", "latest-b");
        Write(first, "a.bin", "middle-a"); Write(second, "b.bin", "old-b");
        string backupA = Path.Combine(game, "backup-a"), backupB = Path.Combine(game, "backup-b");
        PatchBackup.Apply(first, game, backupA, default, includedFiles: ["a.bin"]);
        PatchBackup.Apply(second, game, backupB, default, includedFiles: ["b.bin"]);
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backupA, game), "The app accepted the older backup before the newer one was restored");
        Assert(Read(game, "a.bin") == "middle-a" && Read(game, "b.bin") == "old-b", "Rejecting the out-of-order backup changed a game file");
        Assert(PatchBackup.Restore(backupB, game), "The newest backup failed to restore");
        Assert(Read(game, "a.bin") == "middle-a" && Read(game, "b.bin") == "latest-b", "Restoring the second backup left the wrong contents in a.bin or b.bin");
        Assert(PatchBackup.Restore(backupA, game), "The first backup failed to restore after the second was undone");
        Assert(Read(game, "a.bin") == "latest-a" && Read(game, "b.bin") == "latest-b", "Restoring both backups did not bring back both original files");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backupA, game), "The same backup was restored twice");
        string other = Folder("other-installation"); Write(other, "a.bin", "middle-a");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backupA, other), "Restore accepted a backup from another installation");
        Assert(Read(other, "a.bin") == "middle-a", "Trying the wrong backup changed a.bin in the other installation");
    }

    private static void CheckCorruptBackup()
    {
        string game = Folder("corruption"), payload = Folder("corruption-payload");
        Write(game, "a.bin", "GOOD"); Write(game, "b.bin", "GOOD");
        Write(payload, "a.bin", "NEXT"); Write(payload, "b.bin", "NEXT");
        string backup = Path.Combine(game, "backup");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: ["a.bin", "b.bin"]);
        Write(backup, "files/a.bin", "BAD!");
        Reject<InvalidDataException>(() => PatchBackup.Restore(backup, game), "Restore accepted a damaged backup file because its size still matched");
        Assert(Read(game, "a.bin") == "NEXT" && Read(game, "b.bin") == "NEXT", "Restore changed a game file before it caught the damaged backup");
        Write(backup, "files/a.bin", "GOOD");
        Assert(PatchBackup.Restore(backup, game), "Restore still failed after the backup file was repaired");
    }

    private static void CheckModifiedGame()
    {
        string game = Folder("modified-game"), payload = Folder("modified-game-payload");
        Write(game, "a.bin", "GOOD"); Write(payload, "a.bin", "NEXT");
        string backup = Path.Combine(game, "backup");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: ["a.bin"]);
        Write(game, "a.bin", "MOD!");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "Restore accepted a game file edited after the patch");
        Assert(Read(game, "a.bin") == "MOD!", "The player's edit to a.bin was lost");
        File.Delete(Path.Combine(game, "a.bin"));
        Assert(PatchBackup.Restore(backup, game) && Read(game, "a.bin") == "GOOD", "Restore did not bring back the missing a.bin from the backup");
    }

    private static void CheckMissingExecutable()
    {
        const string exe = "DOOMEternalx64vk.exe";
        string game = Folder("missing-exe"), other = Folder("other-exe"), payload = Folder("exe-payload");
        string backup = Path.Combine(game, "backup"), foreign = Path.Combine(other, "backup");
        Assert(!PatchBackup.IsRestoreTarget(game), "An unrelated empty folder was accepted as a game");
        Write(game, exe, "GOOD"); Write(other, exe, "DIFF"); Write(payload, exe, "NEXT");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: [exe]);
        PatchBackup.Apply(payload, other, foreign, default, includedFiles: [exe]);
        File.Delete(Path.Combine(game, exe));
        Assert(PatchBackup.IsRestoreTarget(game) && PatchBackup.IsRestoreTarget(game, backup),
            "The restore picker blocked recovery of a missing executable");
        Assert(!PatchBackup.IsRestoreTarget(game, foreign) && !PatchBackup.IsRestoreTarget(game, payload),
            "The restore picker allowed an unrelated or legacy backup for a missing executable");
        Write(backup, "files/" + exe, "BAD!");
        Reject<InvalidDataException>(() => PatchBackup.Restore(backup, game), "A corrupted executable was restored");
        Assert(!File.Exists(Path.Combine(game, exe)), "The corrupted executable was copied into the game");
        Write(backup, "files/" + exe, "GOOD");
        Assert(PatchBackup.Restore(backup, game) && Read(game, exe) == "GOOD", "Failed to recover the original executable");
        File.Delete(Path.Combine(game, exe));
        Assert(!PatchBackup.IsRestoreTarget(game, backup), "An already restored backup was offered again");
    }

    private static void CheckCancellation()
    {
        string game = Folder("cancel"), payload = Folder("cancel-payload");
        Write(game, "a.bin", "original"); Write(payload, "a.bin", "patched"); Write(payload, "new/b.bin", "new file");
        string abandoned = Path.Combine(game, "abandoned-backup");
        using (CancellationTokenSource beforePatch = new())
        {
            Reject<OperationCanceledException>(() => PatchBackup.Apply(payload, game, abandoned, beforePatch.Token,
                includedFiles: ["a.bin"], log: line =>
                {
                    if (line.StartsWith("Backup:") && File.Exists(Path.Combine(abandoned, "files", "a.bin"))) beforePatch.Cancel();
                }), "The patch continued after cancelling a completed backup before applying it");
        }
        Assert(!Directory.Exists(abandoned) && Read(game, "a.bin") == "original",
            "Cancellation before the first replacement left a backup folder or changed the game");
        string backup = Path.Combine(game, "backup");
        using CancellationTokenSource cancel = new();
        Reject<OperationCanceledException>(() => PatchBackup.Apply(payload, game, backup, cancel.Token,
            count => { if (count == 2) cancel.Cancel(); }, ["a.bin", "new/b.bin"]), "The cancelled patch returned without reporting cancellation");
        Assert(Read(game, "a.bin") == "original", "Cancelling the patch left the replacement a.bin installed");
        Assert(!File.Exists(Path.Combine(game, "new/b.bin")) && !Directory.Exists(Path.Combine(game, "new")),
            "Cancelling the patch left its new file or folder behind");
        string next = Path.Combine(game, "next-backup");
        Assert(PatchBackup.Apply(payload, game, next, default, includedFiles: ["a.bin"]) == 1, "Could not patch a.bin again after cancellation");
    }

    private static void CheckApplyFailure()
    {
        string game = Folder("apply-failure"), payload = Folder("apply-failure-payload");
        Write(game, "a.bin", "old-a"); Write(game, "b.bin", "old-b");
        Write(payload, "a.bin", "new-a"); Write(payload, "b.bin", "new-b");
        string backup = Path.Combine(game, "backup");
        Reject<InvalidDataException>(() => PatchBackup.Apply(payload, game, backup, default,
            count => { if (count == 1) Write(payload, "b.bin", "BAD!!"); }, ["a.bin", "b.bin"]),
            "The patch accepted a downloaded file that had changed");
        Assert(Read(game, "a.bin") == "old-a" && Read(game, "b.bin") == "old-b", "A file replaced before the download check failed was not restored");
        Write(payload, "b.bin", "new-b");
        string readOnlyPath = Path.Combine(game, "b.bin");
        File.SetAttributes(readOnlyPath, File.GetAttributes(readOnlyPath) | FileAttributes.ReadOnly);
        bool rejected = false;
        try { PatchBackup.Apply(payload, game, Path.Combine(game, "readonly-backup"), default, includedFiles: ["a.bin", "b.bin"]); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { rejected = true; }
        finally { File.SetAttributes(readOnlyPath, File.GetAttributes(readOnlyPath) & ~FileAttributes.ReadOnly); }
        Assert(rejected, "Patching a read-only destination did not raise a write error");
        Assert(Read(game, "a.bin") == "old-a" && Read(game, "b.bin") == "old-b", "Rollback left the wrong files after a write to a read-only file failed");
        Assert(PatchBackup.Apply(payload, game, Path.Combine(game, "retry-backup"), default, includedFiles: ["a.bin", "b.bin"]) == 2,
            "Could not retry the patch after the failed write was rolled back");
    }

    private static void CheckInterruptedRestore()
    {
        string game = Folder("restore-interrupted"), payload = Folder("restore-interrupted-payload");
        Write(game, "a.bin", "old-a"); Write(game, "b.bin", "old-b");
        Write(payload, "a.bin", "new-a"); Write(payload, "b.bin", "new-b");
        string backup = Path.Combine(game, "backup");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: ["a.bin", "b.bin"]);
        Reject<IOException>(() => PatchBackup.Restore(backup, game, progress =>
        { if (progress.CompletedFiles == 1) throw new IOException("Simulated interruption"); }), "The interrupted restore returned as if it had finished");
        Reject<InvalidOperationException>(() => PatchBackup.Apply(payload, game, Path.Combine(game, "blocked"), default,
            includedFiles: ["a.bin"]), "A new patch started before the restore finished");
        Assert(PatchBackup.Restore(backup, game), "Could not resume the interrupted restore");
        Assert(Read(game, "a.bin") == "old-a" && Read(game, "b.bin") == "old-b", "Retrying the restore left a.bin or b.bin with the wrong contents");
    }

    private static void CheckProcessCrash()
    {
        string game = Folder("crash"), payload = Folder("crash-payload");
        Write(game, "a.bin", "old-a"); Write(payload, "a.bin", "new-a"); Write(payload, "new/b.bin", "new-b");
        string backup = Path.Combine(game, "backup");
        Assert(RunChild("crash-apply", game, payload, backup) == 23 && Read(game, "a.bin") == "new-a",
            "The test process did not stop just after replacing the first file");
        Reject<InvalidOperationException>(() => PatchBackup.Apply(payload, game, Path.Combine(game, "blocked"), default,
            includedFiles: ["a.bin"]), "A second patch started while the crashed patch still needed recovery");
        Assert(PatchBackup.Restore(backup, game), "Could not use the saved backup to restore after the crash");
        Assert(Read(game, "a.bin") == "old-a" && !File.Exists(Path.Combine(game, "new/b.bin")), "The original file was missing or the patch's new file remained after recovery");
    }

    private static int RunChild(params string[] arguments)
    {
        ProcessStartInfo info = new(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(Checks).Assembly.Location);
        foreach (string arg in arguments) info.ArgumentList.Add(arg);
        using Process process = Process.Start(info)!;
        if (!process.WaitForExit(30000)) { process.Kill(true); throw new Exception("The test process was still running after 30 seconds"); }
        return process.ExitCode;
    }

    private static void CheckDirectCrash()
    {
        foreach (string mode in new[] { "unchanged", "changed" })
        {
            string game = Folder("crash-direct-" + mode), payload = Folder("crash-direct-payload-" + mode);
            string backup = Path.Combine(game, "EternalDownpatcher_Backup_crash");
            Write(game, "game.bin", "OLD"); Write(payload, "game.bin", "NEW"); Write(game, "extra.bin", "KEEP");
            PatchBackup.Apply(payload, game, backup, default, includedFiles: ["game.bin"]);
            Assert(RunChild("crash-direct", game, mode) == 25 && GameDownloadOperation.HasPending(game), "The interrupted direct update did not leave its pending record");
            if (mode == "unchanged")
            {
                Assert(PatchBackup.Restore(backup, game) && Read(game, "game.bin") == "OLD", "Could not recover the original game file after a crash before the first write");
                Assert(!GameDownloadOperation.HasPending(game), "The update was still marked as pending after recovery");
            }
            else Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "Restore accepted a changed file that the backup did not cover");
        }
    }

    private static void CheckIncompleteMetadata()
    {
        string game = Folder("incomplete"), payload = Folder("incomplete-payload");
        Write(game, "a.bin", "GOOD"); Write(payload, "a.bin", "NEXT");
        string backup = Path.Combine(game, "backup");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: ["a.bin"]);
        string manifestPath = Path.Combine(backup, PatchBackup.ManifestName);
        JsonNode manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["Ready"] = false;
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        Reject<InvalidDataException>(() => PatchBackup.Restore(backup, game), "Restore accepted an unfinished format 2 backup");
        Assert(!PatchBackup.RequiresLegacyConfirmation(backup), "The app offered the old-backup option for an unfinished format 2 backup");
        manifest["Ready"] = true; manifest["Files"]![0]!["Path"] = "../escape.bin";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "Restore accepted a path outside the game folder");
        Assert(Read(game, "a.bin") == "NEXT", "An invalid backup record caused a.bin to change");
        File.WriteAllText(manifestPath, "null");
        Assert(!PatchBackup.RequiresLegacyConfirmation(backup), "A null manifest was accepted as legacy");
        Reject<InvalidDataException>(() => PatchBackup.Restore(backup, game), "A null manifest was restored");
        using (var stream = File.OpenWrite(manifestPath)) stream.SetLength(16 * 1024 * 1024 + 1);
        Assert(!PatchBackup.RequiresLegacyConfirmation(backup), "An oversized manifest was accepted as legacy");
        Reject<InvalidDataException>(() => PatchBackup.Restore(backup, game), "An oversized manifest was restored");
        Assert(Read(game, "a.bin") == "NEXT", "Malformed metadata changed the game");
    }

    private static void CheckLegacy()
    {
        string game = Folder("legacy-game"), backup = Folder("legacy-backup");
        Write(game, "a.bin", "NEXT"); Write(game, "added.bin", "added"); Write(backup, "files/a.bin", "GOOD");
        Write(backup, PatchBackup.ManifestName, JsonSerializer.Serialize(new PatchBackup.Manifest(1,
            [new("a.bin", true), new("added.bin", false)], [])));
        Assert(PatchBackup.RequiresLegacyConfirmation(backup), "The app skipped the warning for a format 1 backup");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "A format 1 backup was restored without confirmation");
        Assert(Read(game, "a.bin") == "NEXT", "Trying an unconfirmed old backup changed a.bin");
        Assert(!PatchBackup.Restore(backup, game, allowLegacy: true), "Restore reported an old backup as fully verified");
        Assert(Read(game, "a.bin") == "GOOD" && !File.Exists(Path.Combine(game, "added.bin")), "Format 1 restore did not restore a.bin and remove added.bin as recorded");
        string plain = Folder("legacy-plain"); Write(plain, "a.bin", "PLAIN");
        Assert(PatchBackup.RequiresLegacyConfirmation(plain), "The app skipped the warning for a backup without a manifest");
        Assert(!PatchBackup.Restore(plain, game, allowLegacy: true) && Read(game, "a.bin") == "PLAIN", "The confirmed backup without a manifest did not restore as expected");
        string payload = Folder("legacy-new-payload"); Write(payload, "a.bin", "NEW");
        PatchBackup.Apply(payload, game, Path.Combine(game, "new-backup"), default, includedFiles: ["a.bin"]);
        Reject<InvalidOperationException>(() => PatchBackup.Restore(plain, game, allowLegacy: true), "An old backup was accepted while a newer backup was still active");
    }

    private static void CheckLocking()
    {
        string game = Folder("lock-game"), payload = Folder("lock-payload");
        Write(game, "a.bin", "GOOD"); Write(payload, "a.bin", "NEXT");
        using (IDisposable operation = PatchBackup.BeginDirectUpdate(game))
        {
            Reject<IOException>(() => PatchBackup.Apply(payload, game, Path.Combine(game, "backup"), default,
                includedFiles: ["a.bin"]), "A patch started while a direct update held the game folder");
            Reject<IOException>(() => PatchBackup.BeginDirectUpdate(game), "Two direct updates acquired the same game folder");
        }
        Assert(PatchBackup.Apply(payload, game, Path.Combine(game, "backup"), default, includedFiles: ["a.bin"]) == 1,
            "The game folder was still locked after the update closed");
    }

    private static async Task CheckEarlyDirectFailure()
    {
        string noBackup = Folder("early-direct-without-backup");
        Write(noBackup, "game.bin", "OLD");
        var noBackupPlan = new GameDownloadPlan(false, false, null, noBackup, Ids, ["game.bin"]);
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(noBackupPlan,
            (_, _, _) => throw new IOException("Download failed before writing any file"), (_, _) => Task.CompletedTask,
            () => { }, _ => { }, _ => { }, default), "The direct update swallowed the download failure");
        Assert(!GameDownloadOperation.HasPending(noBackup), "An unchanged game without a backup was locked to the failed download");
        await GameDownloadOperation.ExecuteAsync(noBackupPlan with { ManifestIds = Ids.Reverse().ToArray() },
            (folder, _, _) => { Write(folder, "game.bin", "NEW"); return Task.CompletedTask; }, (_, _) => Task.CompletedTask,
            () => { }, _ => { }, _ => { }, default);
        Assert(!GameDownloadOperation.HasPending(noBackup) && Read(noBackup, "game.bin") == "NEW",
            "The direct update could not switch targets after a failure that left the game unchanged");
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(noBackupPlan,
            (folder, _, _) => { Write(folder, "game.bin", "MID"); throw new IOException("Download failed after editing the game"); },
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "The interrupted direct update reported success");
        Assert(GameDownloadOperation.HasPending(noBackup), "A same-size change in a game without a backup cleared the pending target");

        string game = Folder("early-direct"), payload = Folder("early-payload");
        string backup = Path.Combine(game, "EternalDownpatcher_Backup_early");
        Write(game, "game.bin", "OLD"); Write(payload, "game.bin", "NEW");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: ["game.bin"]);
        var plan = new GameDownloadPlan(false, false, "unused", game, Ids, ["a.bin"]);
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(plan, (folder, _, _) =>
        {
            Write(folder, ".DepotDownloader/cache.bin", "downloader metadata");
            throw new IOException("Sign-in failed before writing any game file");
        }, (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "The direct update swallowed the sign-in failure");
        Assert(GameDownloadOperation.ReadPending(game) is null, "The failed sign-in left a target version marked as pending");
        Assert(PatchBackup.Restore(backup, game) && Read(game, "game.bin") == "OLD", "The previous backup failed to restore after a sign-in error");
        string previousChain = Read(game, PatchBackup.ChainName);
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(plan, (_, _, _) => throw new IOException("No changes"),
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "An early failure was swallowed");
        Assert(Read(game, PatchBackup.ChainName) == previousChain, "A failed direct update discarded an existing empty chain");

        backup = Path.Combine(game, "EternalDownpatcher_Backup_again");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: ["game.bin"]);
        Write(game, "unrelated.bin", "ABCD");
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(plan, (folder, _, _) =>
        {
            Write(folder, "unrelated.bin", "EFGH");
            throw new IOException("Failure after writing a file outside the backup");
        }, (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "An incomplete download returned as if it had finished");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "Restore missed a same-size edit outside the backup");
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(plan, (_, _, _) => throw new IOException("Retry failed early"),
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "The retried download did not report its failure");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "Retrying the download made partially updated files pass the restore check");
        Assert(GameDownloadOperation.ReadPending(game)!.SequenceEqual(Ids), "The interrupted direct update lost its target manifests");
    }

    private static async Task CheckStandaloneOutput()
    {
        string folder = Folder("protected-standalone");
        Write(folder, "mods/keep.bin", "personal file");
        var plan = new GameDownloadPlan(true, false, folder, null, Ids);
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(plan, (_, _, _) => throw new Exception("Unexpected download"),
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "The download accepted an output folder with a file in its mods subfolder");
        Assert(Read(folder, "mods/keep.bin") == "personal file" && !GameDownloadOperation.CanUseOutput(folder, Ids, true),
            "Rejecting the folder changed its files or left a download record");
        folder = Folder("resumed-standalone");
        await RejectAsync<OperationCanceledException>(() => GameDownloadOperation.ExecuteAsync(plan with { OutputFolder = folder },
            (path, _, _) => { Write(path, "game.bin", "GOOD"); throw new OperationCanceledException(); },
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "The interrupted separate copy reported success");
        Assert(GameDownloadOperation.CanUseOutput(folder, Ids, true) && GameDownloadOperation.HasIncompleteStandaloneDownload(folder),
            "The interrupted copy was marked ready or could not be resumed");
        await GameDownloadOperation.ExecuteAsync(plan with { OutputFolder = folder }, (path, _, _) =>
        { Write(path, "game.bin", "GOOD"); return Task.CompletedTask; }, (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default);
        Assert(!GameDownloadOperation.HasIncompleteStandaloneDownload(folder), "The verified copy was still marked incomplete");
        Write(folder, "steam_appid.txt", "000000");
        Assert(GameDownloadOperation.HasIncompleteStandaloneDownload(folder), "A wrong Steam app ID was accepted");
        File.Delete(Path.Combine(folder, "steam_appid.txt"));
        Assert(GameDownloadOperation.HasIncompleteStandaloneDownload(folder), "A missing Steam app ID was accepted");
        Write(folder, "steam_appid.txt", "782330");
        Assert(GameDownloadOperation.CanUseOutput(folder, Ids, true), "Could not reuse the folder to resume the same game version");
        Assert(!GameDownloadOperation.CanUseOutput(folder, Ids.Reverse().ToArray(), true), "The same download folder was accepted for another game version");
        var selection = ManifestRollbackPlanner.Compare(null, Snapshot(FileEntry("game.bin", "GOOD")), null, []);
        Write(folder, "steam_appid.txt", "782330");
        Write(folder, "eternaldownpatcher-version.json", "receipt");
        GameDownloadOperation.VerifyStandaloneContents(folder, selection, "eternaldownpatcher-version.json", default);
        Write(folder, "mods/unexpected.dll", "keep");
        Reject<InvalidDataException>(() => GameDownloadOperation.VerifyStandaloneContents(folder, selection,
            "eternaldownpatcher-version.json", default), "Verification accepted an extra file in the resumed download");
        Assert(Read(folder, "mods/unexpected.dll") == "keep", "The download removed an unexpected file");
        var repeat = plan with { OutputFolder = folder, StandaloneSelection = selection };
        await RejectAsync<InvalidDataException>(() => GameDownloadOperation.ExecuteAsync(repeat,
            (_, _, _) => throw new Exception("Download ran before checking the folder"), (_, _) => Task.CompletedTask,
            () => { }, _ => { }, _ => { }, default), "An extra file was accepted during preparation");
        Assert(!GameDownloadOperation.HasIncompleteStandaloneDownload(folder) && Read(folder, "mods/unexpected.dll") == "keep",
            "Rejecting an extra file invalidated a previously complete copy");
        File.Delete(Path.Combine(folder, "mods", "unexpected.dll"));
        var direct = new GameDownloadPlan(false, false, null, folder, Ids.Reverse().ToArray(), ["game.bin"]);
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(direct, (_, _, _) => throw new IOException("No changes"),
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "Direct failure was swallowed");
        Assert(GameDownloadOperation.CanUseOutput(folder, Ids, true) && !GameDownloadOperation.HasPending(folder),
            "A failed direct update blocked the original standalone download");
        await GameDownloadOperation.ExecuteAsync(repeat, (_, validate, _) =>
        {
            Assert(validate && GameDownloadOperation.HasIncompleteStandaloneDownload(folder),
                "The resumed download did not enter the incomplete state before writing");
            return Task.CompletedTask;
        }, (path, token) => DownloadedPayload.VerifyInstallationAsync(path, selection, token),
            () => { }, _ => { }, _ => { }, default);
        Assert(!GameDownloadOperation.HasIncompleteStandaloneDownload(folder), "The successful retry remained incomplete");

        string legacy = Folder("legacy-standalone");
        Write(legacy, ".DepotDownloader/eternaldownpatcher-download.json", JsonSerializer.Serialize(new { FormatVersion = 1, ManifestIds = Ids }));
        Assert(GameDownloadOperation.HasIncompleteStandaloneDownload(legacy), "A legacy download without its completion marker was marked ready");
        Write(legacy, "steam_appid.txt", "782330");
        Assert(!GameDownloadOperation.HasIncompleteStandaloneDownload(legacy), "A completed download from an older release was marked incomplete");
    }

    private static async Task CheckOverlappingDownloads()
    {
        foreach (bool standalone in new[] { true, false })
        {
            string folder = Folder("shared-output-" + standalone), game = Folder("shared-game-" + standalone);
            var plan = new GameDownloadPlan(standalone, true, folder, game, Ids, ["game.bin"]);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task first = GameDownloadOperation.ExecuteAsync(plan, async (path, _, _) =>
            {
                Write(path, "game.bin", "GOOD");
                started.SetResult();
                await finish.Task;
            }, (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default);
            try
            {
                await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(plan,
                    (_, _, _) => throw new Exception("Second writer entered"), (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default),
                    "A second download started writing to a folder already in use");
            }
            finally { finish.TrySetResult(); }
            await first;
            Assert(GameDownloadOperation.CanUseOutput(folder, Ids, standalone), "Could not resume in the folder for this download mode");
            Assert(!GameDownloadOperation.CanUseOutput(folder, Ids, !standalone), "The app accepted the same folder for two different download modes");
            Assert(GameDownloadOperation.CanUseOutput(folder, Ids.Reverse().ToArray(), standalone) == !standalone,
                "The app reused the wrong kind of folder for a different target version");
            Assert(standalone ? Read(folder, "steam_appid.txt") == "782330" : Read(game, "game.bin") == "GOOD",
                "The first download did not finish in its locked output folder");
        }
        string foreign = Folder("foreign-patch-output"), target = Folder("protected-game");
        Write(foreign, "game.bin", "personal");
        var staged = new GameDownloadPlan(false, true, foreign, target, Ids, ["game.bin"]);
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(staged,
            (_, _, _) => throw new Exception("Not our folder"), (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default),
            "The app reused a nonempty patch folder with no download record");
        Assert(Read(foreign, "game.bin") == "personal" && !Directory.Exists(Path.Combine(foreign, ".DepotDownloader")),
            "Rejecting the unrelated folder changed its contents");
        var unknown = staged with { CreateBackup = false, FilesToApply = null };
        await RejectAsync<InvalidDataException>(() => GameDownloadOperation.ExecuteAsync(unknown,
            (_, _, _) => throw new Exception("No target metadata"), (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default),
            "A direct update started without target metadata");
        Assert(!Directory.EnumerateFileSystemEntries(target).Any(), "The game folder changed before the direct update could start");
    }

    private static async Task CheckIncompleteDownload()
    {
        string folder = Folder("incomplete-full");
        var plan = new GameDownloadPlan(true, false, folder, null, Ids);
        var selection = ManifestRollbackPlanner.Compare(null, Snapshot(FileEntry("game.bin", "GOOD"), FileEntry("base/sound.bin", "SOUND")), null, []);
        Task Verify(string path, CancellationToken token) => DownloadedPayload.VerifyInstallationAsync(path, selection, token);
        await RejectAsync<IOException>(() => GameDownloadOperation.ExecuteAsync(plan, (path, validate, _) =>
        {
            Assert(!validate, "An empty standalone folder requested an extra validation pass");
            Write(path, "game.bin", "GOOD");
            return Task.CompletedTask;
        }, Verify, () => { }, _ => { }, _ => { }, default), "Verification accepted a successful download that was missing a file");
        Assert(!File.Exists(Path.Combine(folder, "steam_appid.txt")), "The app created steam_appid.txt before the download was complete");
        await GameDownloadOperation.ExecuteAsync(plan, (path, validate, _) =>
        {
            Assert(validate, "A resumed standalone download skipped validation");
            Write(path, "base/sound.bin", "SOUND");
            return Task.CompletedTask;
        }, Verify, () => { }, _ => { }, _ => { }, default);
        Assert(Read(folder, "steam_appid.txt") == "782330", "The retry did not write the expected Steam app ID");
        await GameDownloadOperation.ExecuteAsync(plan, (_, validate, _) =>
        {
            Assert(validate, "Reusing a completed download skipped validation");
            return Task.CompletedTask;
        }, Verify, () => { }, _ => { }, _ => { }, default);
    }

    private static async Task CheckDownloadModes()
    {
        string game = Folder("direct-game"), payload = Folder("direct-payload");
        Write(game, "a.bin", "GOOD"); Write(payload, "a.bin", "NEXT");
        string backup = Path.Combine(game, "backup");
        PatchBackup.Apply(payload, game, backup, default, includedFiles: ["a.bin"]);
        var direct = new GameDownloadPlan(false, false, "unused", game, Ids, ["a.bin"]);
        await RejectAsync<OperationCanceledException>(() => GameDownloadOperation.ExecuteAsync(direct,
            (folder, validate, token) => { Assert(folder == game && validate, "The direct update used the wrong folder or skipped validation");
                Write(folder, "a.bin", "HALF"); throw new OperationCanceledException(); },
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default), "The interrupted direct update returned without reporting cancellation");
        Assert(GameDownloadOperation.ReadPending(game)!.SequenceEqual(Ids), "The cancelled direct update lost its target manifests");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "Restore accepted an old backup over a partially updated game");
        await RejectAsync<InvalidOperationException>(() => GameDownloadOperation.ExecuteAsync(direct with { ManifestIds = Ids.Reverse().ToArray() },
            (_, _, _) => throw new Exception("Download should not run"), (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default),
            "A direct update resumed with a different target version");
        await GameDownloadOperation.ExecuteAsync(direct, (folder, _, _) => { Write(folder, "a.bin", "DONE"); return Task.CompletedTask; },
            (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default);
        Assert(GameDownloadOperation.ReadPending(game) is null && Read(game, "a.bin") == "DONE", "The completed update was still marked as pending");
        Reject<InvalidOperationException>(() => PatchBackup.Restore(backup, game), "The old backup was still usable after a completed direct update");
        string standalone = Folder("standalone");
        var full = new GameDownloadPlan(true, true, standalone, game, Ids);
        await GameDownloadOperation.ExecuteAsync(full, (folder, _, _) => { Write(folder, "game.exe", "standalone"); return Task.CompletedTask; },
            (_, _) => Task.CompletedTask, () => throw new Exception("A separate download tried to check the selected Steam installation"), _ => { }, _ => { }, default);
        Assert(Read(game, "a.bin") == "DONE" && Read(standalone, "game.exe") == "standalone", "The separate download wrote outside its output folder");
        Assert(GameDownloadOperation.CanUseOutput(standalone, Ids, true), "The separate download lost the record it needs to resume");
        string missing = Path.Combine(Root, "missing-game");
        await RejectAsync<DirectoryNotFoundException>(() => GameDownloadOperation.ExecuteAsync(direct with { GameFolder = missing },
            (_, _, _) => Task.CompletedTask, (_, _) => Task.CompletedTask, () => { }, _ => { }, _ => { }, default),
            "A direct update accepted a missing game folder");
        Assert(!Directory.Exists(missing), "The app created the missing game folder after rejecting it");
    }
}
