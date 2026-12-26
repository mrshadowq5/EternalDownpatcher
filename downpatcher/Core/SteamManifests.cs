using System.Security.Cryptography;
using Microsoft.Win32;
using System.Buffers.Binary;
using System.Text;

namespace EternalDownpatcher.WinForms;

internal sealed record ManifestSelection(string[] Files, ManifestFile[] TargetFiles, bool ComparedSource, long SelectedBytes, long TargetBytes);

internal sealed class SteamManifestCache
{
    internal static readonly int[] DepotIds = [782332, 782333, 782334, 782335, 782336, 782337, 782338, 782339];
    internal static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EternalDownpatcher", "manifests");
    private readonly string _root;
    private readonly string[] _searchFolders;
    private readonly Func<IReadOnlyList<ManifestRequest>, string, CancellationToken, Task>? _fetch;
    private readonly Dictionary<ManifestRequest, SteamManifest> _loaded = [];

    internal SteamManifestCache(string root, IEnumerable<string> searchFolders,
        Func<IReadOnlyList<ManifestRequest>, string, CancellationToken, Task>? fetch)
    {
        _root = Path.GetFullPath(root); _fetch = fetch;
        _searchFolders = new[] { _root }.Concat(searchFolders).Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static IEnumerable<string> FindExistingFolders(string? game, string output)
    {
        List<string> paths = [Path.Combine(output, ".DepotDownloader")];
        if (game is not null)
        {
            paths.Add(Path.Combine(game, ".DepotDownloader"));
            DirectoryInfo? common = Directory.GetParent(game);
            if (common?.Name.Equals("common", StringComparison.OrdinalIgnoreCase) == true && common.Parent?.Parent is DirectoryInfo library)
                paths.Add(Path.Combine(library.FullName, "depotcache"));
        }
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string steamPath && !string.IsNullOrWhiteSpace(steamPath))
                paths.Add(Path.Combine(steamPath, "depotcache"));
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return paths;
    }

    internal Task ConfirmSteamAccessAsync(IReadOnlyList<string> ids, CancellationToken token)
    {
        ValidateSnapshot(ids);
        // Request the base depot in a fresh directory, even when every manifest is cached.
        // DepotDownloader signs in before serving this manifest-only request.
        return FetchAsync([new ManifestRequest(DepotIds[0], ids[0])], token);
    }

    internal async Task<SteamManifest[]> SnapshotAsync(IReadOnlyList<string> ids, CancellationToken token)
    {
        string[] normalized = ids.Select(id => id?.Trim() ?? "").ToArray();
        ValidateSnapshot(normalized);
        ManifestRequest[] requests = DepotIds.Select((depot, index) => new ManifestRequest(depot, normalized[index])).ToArray();
        foreach (ManifestRequest request in requests)
        {
            token.ThrowIfCancellationRequested();
            if (_loaded.ContainsKey(request)) continue;
            SteamManifest? manifest = await Task.Run(() => Find(request, token), token);
            if (manifest is not null) _loaded[request] = manifest;
        }
        ManifestRequest[] missing = requests.Where(request => !_loaded.ContainsKey(request)).ToArray();
        if (missing.Length > 0) await FetchAsync(missing, token);
        return requests.Select(request => _loaded[request]).ToArray();
    }

    // Donor versions are only hints. Never request additional depots from Steam to rank them.
    internal IReadOnlyDictionary<string, ManifestFile>? GetLocalFiles(IReadOnlyList<string> ids, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            ValidateSnapshot(ids);
            var snapshot = new SteamManifest[DepotIds.Length];
            for (int i = 0; i < snapshot.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var request = new ManifestRequest(DepotIds[i], ids[i]);
                if (!_loaded.TryGetValue(request, out var manifest))
                {
                    manifest = Find(request, token);
                    if (manifest is null) return null;
                    _loaded[request] = manifest;
                }
                snapshot[i] = manifest;
            }
            return ManifestRollbackPlanner.Merge(snapshot);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException) { return null; }
    }

    private async Task FetchAsync(IReadOnlyList<ManifestRequest> requests, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_fetch is null)
            throw new FileNotFoundException("Missing local Steam manifests: " + string.Join(", ", requests.Select(FileName)));
        PathSafety.RejectLinks(_root); Directory.CreateDirectory(_root);
        string staging = Path.Combine(_root, "download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            // DepotDownloader accepts each depot only once per batch, even if we need two of its manifests
            await _fetch(requests, staging, token);
            foreach (ManifestRequest request in requests)
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(staging, ".DepotDownloader", FileName(request));
                SteamManifest parsed = await Task.Run(() => SteamManifestReader.Load(path, request, token), token);
                byte[] bytes = await File.ReadAllBytesAsync(path, token);
                await SaveAsync(request, bytes, token);
                _loaded[request] = parsed;
            }
        }
        finally { Cleanup(staging); }
    }

    private SteamManifest? Find(ManifestRequest request, CancellationToken token)
    {
        foreach (string folder in _searchFolders)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(folder, FileName(request));
            try { if (File.Exists(path)) return SteamManifestReader.Load(path, request, token); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { }
        }
        return null;
    }
    private async Task SaveAsync(ManifestRequest request, byte[] bytes, CancellationToken token)
    {
        string path = PathSafety.Resolve(_root, FileName(request));
        string checksum = PathSafety.Resolve(_root, FileName(request) + ".sha");
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string checksumTemporary = temporary + ".sha";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, token);
            await File.WriteAllBytesAsync(checksumTemporary, SHA1.HashData(bytes), token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, true);
            File.Move(checksumTemporary, checksum, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            if (File.Exists(checksumTemporary)) File.Delete(checksumTemporary);
        }
    }
    private void Cleanup(string staging)
    {
        try
        {
            if (!PathSafety.Contains(_root, staging) || Path.GetFileName(staging) is not string name ||
                !name.StartsWith("download-", StringComparison.Ordinal) || name.Length != 41) return;
            PathSafety.RejectLinks(staging);
            foreach (string path in Directory.EnumerateFileSystemEntries(staging, "*", SearchOption.AllDirectories)) PathSafety.RejectLinks(path);
            Directory.Delete(staging, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }
    private static string FileName(ManifestRequest request) => $"{request.DepotId}_{request.ManifestId}.manifest";
    internal static void ValidateSnapshot(IReadOnlyList<string> ids)
    {
        if (ids.Count != DepotIds.Length || ids.Any(id => !ulong.TryParse(id, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out ulong value) || value == 0))
            throw new ArgumentException("Eight valid manifest IDs are required.");
    }
}

internal static class ManifestRollbackPlanner
{
    internal static async Task<ManifestSelection> PrepareAsync(SteamManifestCache cache, string[]? sourceIds, string[] targetIds,
        string? game, string[] requiredPaths, Action<string> sourceUnavailable, CancellationToken token,
        bool deferRetainedHashes = false)
    {
        SteamManifest[] target = await cache.SnapshotAsync(targetIds, token);
        SteamManifest[]? source = null;
        if (sourceIds is not null)
        {
            try { source = await cache.SnapshotAsync(sourceIds, token); }
            catch (Exception error) when (!token.IsCancellationRequested && error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            { sourceUnavailable(error.Message); }
        }
        return await Task.Run(() => Compare(source, target, game, requiredPaths, token, deferRetainedHashes), token);
    }

    internal static ManifestSelection Compare(SteamManifest[]? source, SteamManifest[] target, string? game,
        string[] requiredPaths, CancellationToken token = default, bool deferRetainedHashes = false)
    {
        Dictionary<string, ManifestFile> desired = Merge(target), current = source is null ? new(StringComparer.OrdinalIgnoreCase) : Merge(source);
        HashSet<string> required = requiredPaths.Select(SteamManifestReader.NormalizePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> selected = new(StringComparer.OrdinalIgnoreCase);
        foreach (ManifestFile file in desired.Values)
        {
            token.ThrowIfCancellationRequested();
            bool changed = required.Contains(file.Path) || source is null || !current.TryGetValue(file.Path, out ManifestFile? old) || old.Size != file.Size || old.Sha1 != file.Sha1;
            if (!changed && game is not null)
            {
                string path = PathSafety.Resolve(game, file.Path);
                if (deferRetainedHashes)
                {
                    var local = new FileInfo(path);
                    changed = !local.Exists || local.Length != file.Size;
                }
                else
                    changed = !DownloadedPayload.Matches(path, file, token);
            }
            if (changed) selected.Add(file.Path);
        }
        foreach (string path in required)
        {
            if (!desired.ContainsKey(path)) throw new InvalidDataException($"Required file missing from target manifests: {path}");
            selected.Add(path);
        }
        string[] files = selected.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        return new(files, desired.Values.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToArray(), source is not null,
            files.Sum(path => desired[path].Size), desired.Values.Sum(file => file.Size));
    }

    internal static Dictionary<string, ManifestFile> Merge(SteamManifest[] manifests)
    {
        if (manifests.Length != SteamManifestCache.DepotIds.Length ||
            manifests.Where((manifest, index) => manifest.DepotId != SteamManifestCache.DepotIds[index]).Any())
            throw new InvalidDataException("A complete ordered set of eight depot manifests is required.");
        Dictionary<string, ManifestFile> files = new(StringComparer.OrdinalIgnoreCase);
        foreach (SteamManifest manifest in manifests)
            foreach (ManifestFile file in manifest.Files)
            {
                string path = SteamManifestReader.NormalizePath(file.Path);
                if (file.Size < 0 || file.Sha1.Length != 40 || file.Sha1.Any(character => !Uri.IsHexDigit(character)))
                    throw new InvalidDataException("Invalid manifest file identity.");
                // When depots share a path, use the last depot just like DepotDownloader does
                files[path] = file with { Path = path, Sha1 = file.Sha1.ToUpperInvariant() };
            }
        if (files.Count == 0) throw new InvalidDataException("The target manifests contain no files.");
        return files;
    }
}

#region SteamManifestReader


internal sealed record ManifestFile(string Path, long Size, string Sha1);
internal sealed record ManifestRequest(int DepotId, string ManifestId);
internal sealed record SteamManifest(int DepotId, string ManifestId, ManifestFile[] Files);

// Read just the file details from SteamKit manifests and leave chunk downloads to DepotDownloader
internal static class SteamManifestReader
{
    internal const int MaxBytes = 64 * 1024 * 1024;
    private const uint PayloadMagic = 0x71F617D0, MetadataMagic = 0x1F4812BE,
        SignatureMagic = 0x1B81B817, EndMagic = 0x32C415AB;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(index =>
    {
        uint value = (uint)index;
        for (int bit = 0; bit < 8; bit++) value = (value >> 1) ^ ((value & 1) == 0 ? 0 : 0xedb88320u);
        return value;
    }).ToArray();

    internal static SteamManifest Load(string path, ManifestRequest expected, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); PathSafety.RejectLinks(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length < 28 || input.Length > MaxBytes) throw new InvalidDataException("Invalid manifest size.");
        byte[] bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
        string checksum = path + ".sha";
        if (File.Exists(checksum))
        {
            PathSafety.RejectLinks(checksum);
            if (new FileInfo(checksum).Length != 20 || !SHA1.HashData(bytes).AsSpan().SequenceEqual(File.ReadAllBytes(checksum)))
                throw new InvalidDataException("Manifest checksum mismatch.");
        }
        return Parse(bytes, expected, token);
    }

    internal static SteamManifest Parse(ReadOnlySpan<byte> data, ManifestRequest expected, CancellationToken token = default)
    {
        if (data.Length < 28 || data.Length > MaxBytes) throw new InvalidDataException("Invalid manifest size.");
        ReadOnlySpan<byte> payload = default, metadata = default;
        bool signature = false, ended = false, hasPayload = false, hasMetadata = false;
        while (!data.IsEmpty)
        {
            if (data.Length < 4) throw new InvalidDataException("Truncated manifest envelope.");
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data); data = data[4..];
            if (magic == EndMagic) { ended = data.IsEmpty; break; }
            if (data.Length < 4) throw new InvalidDataException("Truncated manifest section.");
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data); data = data[4..];
            if (length > (uint)data.Length) throw new InvalidDataException("Invalid manifest section length.");
            var section = data[..(int)length]; data = data[(int)length..];
            if (magic == PayloadMagic && !hasPayload) { payload = section; hasPayload = true; }
            else if (magic == MetadataMagic && !hasMetadata) { metadata = section; hasMetadata = true; }
            else if (magic == SignatureMagic && !signature) signature = true;
            else throw new InvalidDataException("Unsupported or repeated manifest section.");
        }
        if (!ended || !hasPayload || !hasMetadata || metadata.IsEmpty || !signature) throw new InvalidDataException("Incomplete manifest envelope.");
        int depot = 0; ulong manifest = 0; bool encrypted = false, hasCrc = false; uint expectedCrc = 0;
        var reader = new ProtoReader(metadata);
        while (reader.Read(out int field, out int wire, out ulong number, out _))
        {
            if (field is 1 or 2 or 4 or 9 && wire != 0) throw new InvalidDataException("Invalid manifest metadata.");
            if (field == 1) { if (number > int.MaxValue) throw new InvalidDataException("Invalid depot ID."); depot = (int)number; }
            if (field == 2) manifest = number;
            if (field == 4) encrypted = number != 0;
            if (field == 9) { if (number > uint.MaxValue) throw new InvalidDataException("Invalid manifest CRC."); expectedCrc = (uint)number; hasCrc = true; }
        }
        if (depot != expected.DepotId || manifest.ToString(System.Globalization.CultureInfo.InvariantCulture) != expected.ManifestId || encrypted)
            throw new InvalidDataException("Wrong depot/manifest ID or encrypted file names.");
        Span<byte> lengthBytes = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(lengthBytes, payload.Length);
        if (!hasCrc || Crc32(lengthBytes, payload) != expectedCrc) throw new InvalidDataException("Manifest payload CRC mismatch.");
        List<ManifestFile> files = []; HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        reader = new ProtoReader(payload);
        while (reader.Read(out int field, out int wire, out _, out var mapping))
        {
            token.ThrowIfCancellationRequested();
            if (field != 1) continue;
            if (wire != 2 || files.Count >= 100000) throw new InvalidDataException("Invalid manifest file list.");
            ManifestFile? file = ReadFile(mapping);
            if (file is null) continue;
            if (!names.Add(file.Path)) throw new InvalidDataException("Duplicate file in a depot manifest.");
            files.Add(file);
        }
        return new(depot, expected.ManifestId, files.ToArray());
    }

    private static ManifestFile? ReadFile(ReadOnlySpan<byte> bytes)
    {
        string? name = null, hash = null; ulong size = 0, flags = 0; string? link = null;
        var fields = new ProtoReader(bytes);
        while (fields.Read(out int field, out int wire, out ulong number, out var value))
        {
            if (field is 1 or 5 or 7 && wire != 2 || field is 2 or 3 && wire != 0)
                throw new InvalidDataException("Invalid manifest file metadata.");
            if (field == 1) name = Utf8.GetString(value);
            if (field == 2) size = number;
            if (field == 3) flags = number;
            if (field == 5) { if (value.Length is not 0 and not 20) throw new InvalidDataException("Invalid file SHA-1."); hash = value.IsEmpty ? null : Convert.ToHexString(value); }
            if (field == 7) link = Utf8.GetString(value);
        }
        if (!string.IsNullOrEmpty(link)) throw new InvalidDataException("Linked game files are unsupported.");
        if ((flags & 64) != 0) return null;
        if (name is null || hash is null || size > long.MaxValue) throw new InvalidDataException("Incomplete manifest file identity.");
        return new(NormalizePath(name), (long)size, hash);
    }

    internal static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || Path.IsPathRooted(path)) throw new InvalidDataException("Invalid game-relative file name.");
        string normalized = path.Replace('\\', '/'); string[] parts = normalized.Split('/');
        if (parts[0].Equals(".DepotDownloader", StringComparison.OrdinalIgnoreCase) || parts.Any(part =>
            part is "" or "." or ".." || part.Length > 255 || part.EndsWith('.') || part.EndsWith(' ') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new InvalidDataException("Invalid game-relative file name.");
        return normalized;
    }

    internal static uint Crc32(ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> payload)
    {
        uint value = uint.MaxValue;
        foreach (byte b in prefix) value = CrcTable[(value ^ b) & 255] ^ (value >> 8);
        foreach (byte b in payload) value = CrcTable[(value ^ b) & 255] ^ (value >> 8);
        return ~value;
    }

    private ref struct ProtoReader(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _remaining = data;
        internal bool Read(out int field, out int wire, out ulong number, out ReadOnlySpan<byte> bytes)
        {
            field = wire = 0; number = 0; bytes = default;
            if (_remaining.IsEmpty) return false;
            ulong key = Varint();
            if (key >> 3 is 0 or > 536870911) throw new InvalidDataException("Invalid protobuf tag.");
            field = (int)(key >> 3); wire = (int)(key & 7);
            if (wire == 0) number = Varint();
            else if (wire == 2) { ulong length = Varint(); if (length > (ulong)_remaining.Length) throw new InvalidDataException("Truncated protobuf field."); bytes = Take((int)length); }
            else if (wire is 1 or 5) bytes = Take(wire == 1 ? 8 : 4);
            else throw new InvalidDataException("Unsupported protobuf wire type.");
            return true;
        }
        private ReadOnlySpan<byte> Take(int count)
        {
            if (_remaining.Length < count) throw new InvalidDataException("Truncated protobuf field.");
            var result = _remaining[..count]; _remaining = _remaining[count..]; return result;
        }
        private ulong Varint()
        {
            ulong result = 0;
            for (int shift = 0; shift <= 63; shift += 7)
            {
                byte b = Take(1)[0];
                if (shift == 63 && b > 1) throw new InvalidDataException("Protobuf integer overflow.");
                result |= (ulong)(b & 127) << shift;
                if ((b & 128) == 0) return result;
            }
            throw new InvalidDataException("Invalid protobuf integer.");
        }
    }
}

#endregion
