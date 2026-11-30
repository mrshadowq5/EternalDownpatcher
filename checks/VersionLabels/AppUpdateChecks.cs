using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EternalDownpatcher.WinForms;

internal static class AppUpdateChecks
{
    private sealed class Reply(byte[] data) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
    }

    internal static async Task CheckReleaseArchiveAsync(string archive)
    {
        string version = MainForm.AppVersion;
        string name = $"DEDownpatcher{version}-win-x64.zip";
        if (Path.GetFileName(archive) != name) throw new InvalidDataException($"Expected release asset {name}");
        byte[] zip = await File.ReadAllBytesAsync(archive);
        string digest = Convert.ToHexString(SHA256.HashData(zip));
        var release = new AppRelease(version, new Uri("https://example.invalid/" + name), digest, "");
        using var client = new HttpClient(new Reply(zip));
        string install = AppContext.BaseDirectory;
        string stage = await AppUpdater.PrepareAsync(install, release, client, new Progress<DepotSetupProgress>(), default);
        try
        {
            string payload = Path.Combine(stage, "payload");
            MainForm.ValidateVersionDataFolder(Path.Combine(payload, "data"));
            foreach (string source in Directory.EnumerateFiles("assets", "*", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles("data", "*", SearchOption.AllDirectories)).Append("LICENSE"))
            {
                if (!File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(Path.Combine(payload, source))))
                    throw new InvalidDataException($"Release content differs from source: {source}");
            }
            Console.WriteLine($"PASS: {name} verified by the updater; SHA-256 {digest}");
        }
        finally { AppUpdater.Clean(install, stage); }
    }

    internal static async Task RunAsync(string scratch)
    {
        string install = Directory.CreateDirectory(Path.Combine(scratch, "app-update")).FullName;
        string number = MainForm.AppVersion;
        string name = $"DEDownpatcher{number}-win-x64.zip";
        var url = new Uri($"https://github.com/mrshadowq5/EternalDownpatcher/releases/download/{number}/{name}");
        string archive = Path.Combine(scratch, "release.zip");
        if (AppUpdater.SupportsAutomaticUpdate(install))
            throw new Exception("Offered an update to an incomplete installation");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            foreach (string extension in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
            {
                string file = "EternalDownpatcher" + extension;
                File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(install, file));
                zip.CreateEntryFromFile(Path.Combine(install, file), file);
            }
            using var data = new StreamWriter(zip.CreateEntry("data/versions.json").Open());
            data.Write("new catalog");
        }
        byte[] bytes = File.ReadAllBytes(archive);
        if (!AppUpdater.SupportsAutomaticUpdate(install))
            throw new Exception("The packaged installation cannot update itself");
        string bundledRuntime = Path.Combine(install, "coreclr.dll");
        File.WriteAllBytes(bundledRuntime, []);
        if (AppUpdater.SupportsAutomaticUpdate(install))
            throw new Exception("Offered the framework-dependent update to a self-contained installation");
        File.Delete(bundledRuntime);
        string digest = Convert.ToHexString(SHA256.HashData(bytes));
        HttpClient Metadata(bool beta) => new(new Reply(JsonSerializer.SerializeToUtf8Bytes(new
        {
            draft = false, prerelease = beta, tag_name = number, body = "Release notes",
            assets = new[] { new { name, browser_download_url = url.AbsoluteUri, digest = "sha256:" + digest } }
        })));
        using var stable = Metadata(false);
        using var beta = Metadata(true);
        var release = await AppUpdater.CheckAsync(stable, "1.3.4.0", default) ?? throw new Exception("Missed the new stable release");
        if (await AppUpdater.CheckAsync(beta, "1.3.4.0", default) is not null ||
            await AppUpdater.CheckAsync(stable, number, default) is not null)
            throw new Exception("Offered a beta or the already installed release");
        using var download = new HttpClient(new Reply(bytes));
        var status = new Progress<DepotSetupProgress>();
        try
        {
            await AppUpdater.PrepareAsync(install, release with { Sha256 = new string('0', 64) }, download, status, default);
            throw new Exception("Accepted an archive with a wrong digest");
        }
        catch (InvalidDataException) { }
        Directory.CreateDirectory(Path.Combine(install, "data"));
        File.WriteAllText(Path.Combine(install, "data/versions.json"), "old catalog");
        string stage = await AppUpdater.PrepareAsync(install, release, download, status, default);
        using (var locked = File.Open(Path.Combine(install, "EternalDownpatcher.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { AppUpdater.Install(install, stage); throw new Exception("Replaced a locked application"); }
            catch (IOException) { }
        }
        if (File.ReadAllText(Path.Combine(install, "data/versions.json")) != "old catalog")
            throw new Exception("Failed update left a partially updated installation");
        AppUpdater.Clean(install, stage);
        stage = await AppUpdater.PrepareAsync(install, release, download, status, default);
        File.WriteAllText(Path.Combine(install, "user-data.txt"), "keep");
        AppUpdater.Install(install, stage);
        if (File.ReadAllText(Path.Combine(install, "data/versions.json")) != "new catalog" ||
            File.ReadAllText(Path.Combine(install, "user-data.txt")) != "keep")
            throw new Exception("Update did not preserve the installation correctly");
        AppUpdater.Clean(install, stage);
        Console.WriteLine("PASS: stable release selection, archive verification, update installation and rollback");
    }
}

