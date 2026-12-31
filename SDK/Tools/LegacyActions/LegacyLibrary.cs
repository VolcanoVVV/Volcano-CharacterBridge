using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BundleDumperInternal.AssetsTools.NET;
using BundleDumperInternal.AssetsTools.NET.Extra;

// Offline, data-only legacy bridge. The author must supply a trusted, original
// CB action library. Preserve encoded tracks, stream payloads and Unity version.
// Never open a game installation or load a bundle as executable code here.
internal sealed class LegacyLibrary : IDisposable
{
    private const string UnityRevision = "2022.3.43f1";
    private const int MaxBytes = 64 * 1024 * 1024;
    private readonly AssetsManager manager = new();
    private readonly AssetBundleFile bundle;
    private readonly AssetsFileInstance data;
    private readonly AssetBundleDirectoryInfo assets, resource;
    private readonly AssetFileInfo container, catalog;
    private readonly AssetTypeValueField root, info;
    private readonly Dictionary<long, AssetTypeValueField> fields = new();
    private readonly Dictionary<string, long> motions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> sounds = new(StringComparer.Ordinal);
    private readonly Dictionary<int, JsonObject> rows = new();
    private readonly Dictionary<int, HashSet<long>> keep = new();
    private readonly Dictionary<long, byte[]> streams = new();
    private readonly JsonObject book;

    private static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidDataException(error);
    }

    private static long Pointer(AssetTypeValueField value)
    {
        Require(value["m_FileID"].AsInt == 0, "Unexpected external pointer");
        return value["m_PathID"].AsLong;
    }

    private LegacyLibrary(string path)
    {
        try
        {
            Require(new FileInfo(path).Length is > 64 and <= MaxBytes, "Archive size outside supported range");
            var loaded = manager.LoadBundleFile(path, true);
            bundle = loaded.file;
            var dirs = bundle.BlockAndDirInfo.DirectoryInfos;
            Require(dirs.Count == 2 && dirs[0].IsSerialized && !dirs[1].IsSerialized &&
                    Regex.IsMatch(dirs[0].Name, @"\ACAB-[0-9a-f]{32}\z") && dirs[1].Name == dirs[0].Name + ".resource" &&
                    dirs.All(d => d.DecompressedSize is > 0 and <= MaxBytes), "Expected one CAB and one stream");
            (assets, resource) = (dirs[0], dirs[1]);
            data = manager.LoadAssetsFileFromBundle(loaded, 0, false);
            var meta = data.file.Metadata;
            Require(meta.UnityVersion == UnityRevision && meta.TypeTreeEnabled && meta.TargetPlatform == 19 &&
                    meta.Externals.Count == 0 && meta.ScriptTypes.Count == 0, "Not a supported self-contained Windows action library");
            var objects = data.file.AssetInfos;
            var extents = new List<(long Offset, int Size)>();
            Require(objects.Count is > 2 and <= 1018 && objects.All(x => x.TypeId is 49 or 83 or 142),
                    "Only TextAsset, AudioClip and AssetBundle permitted. Use the source exporter for props.");
            container = objects.Single(x => x.TypeId == 142);
            foreach (var entry in objects) fields.Add(entry.PathId, manager.GetBaseField(data, entry));
            root = fields[container.PathId];
            Require(root["m_Name"].AsString == Path.GetFileName(path) &&
                    root["m_AssetBundleName"].AsString == Path.GetFileName(path) &&
                    root["m_Dependencies"]["Array"].Children.Count == 0 &&
                    root["m_SceneHashes"]["Array"].Children.Count == 0 &&
                    !root["m_IsStreamedSceneAssetBundle"].AsBool &&
                    Pointer(root["m_MainAsset"]["asset"]) == 0 && root["m_MainAsset"]["preloadSize"].AsInt == 0,
                    "Unexpected bundle identity, main asset or dependencies");
            var preloads = root["m_PreloadTable"]["Array"].Children;
            var entries = root["m_Container"]["Array"].Children;
            Require(preloads.Count == objects.Count - 1 && entries.Count == preloads.Count, "Not a flat container");
            var listed = new HashSet<long>();
            foreach (var entry in entries)
            {
                var reference = entry["second"];
                int start = reference["preloadIndex"].AsInt;
                long target = Pointer(reference["asset"]);
                Require(reference["preloadSize"].AsInt == 1 && start >= 0 && start < preloads.Count &&
                        Pointer(preloads[start]) == target && fields.ContainsKey(target) &&
                        target != container.PathId && listed.Add(target), "Unexpected preload graph");
            }
            catalog = objects.Single(x => x.TypeId == 49 && fields[x.PathId]["m_Name"].AsString == "Emotes");
            info = fields[catalog.PathId];
            book = JsonNode.Parse(info["m_Script"].AsString).AsObject();
            var items = book["items"].AsArray();
            Require(items.Count is > 0 and <= 254 && book["profile"].GetValue<string>() == "*", "Expected a shared catalog");
            foreach (var entry in objects)
            {
                var field = fields[entry.PathId];
                if (entry.TypeId == 49 && entry.PathId != catalog.PathId)
                {
                    using var r = new BinaryReader(new MemoryStream(field["m_Script"].AsByteArray, false));
                    Require(r.ReadUInt32() == 0x31424354 && r.ReadByte() == 1, "Expected one TCB1 channel per TextAsset");
                    motions.Add(r.ReadString(), entry.PathId);
                }
                if (entry.TypeId != 83) continue;
                var source = field["m_Resource"];
                Require(source["m_Source"].AsString == $"archive:/{assets.Name}/{resource.Name}", "External audio stream");
                var offset = checked((long)source["m_Offset"].AsULong);
                var length = checked((int)source["m_Size"].AsULong);
                Require(length > 0 && offset <= resource.DecompressedSize - length, "Invalid audio extent");
                bundle.DataReader.Position = checked(resource.Offset + offset);
                var payload = bundle.DataReader.ReadBytes(length);
                Require(payload.Length == length && payload.AsSpan().StartsWith("FSB5"u8), "Unexpected compressed stream");
                extents.Add((offset, length));
                streams.Add(entry.PathId, payload);
                sounds.Add(field["m_Name"].AsString, entry.PathId);
            }
            long end = 0;
            foreach (var extent in extents.OrderBy(x => x.Offset))
            {
                Require(extent.Offset == end, "Overlapping or incomplete stream ranges");
                end += extent.Size;
            }
            Require(end == resource.DecompressedSize, "Unaccounted stream bytes");
            var clips = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in items)
            {
                var item = raw.AsObject();
                int id = item["id"].GetValue<int>();
                string clip = item["clip"].GetValue<string>();
                Require(id is >= 1 and <= 254 && !string.IsNullOrWhiteSpace(clip) && clips.Add(clip) &&
                        clip != "SideBeat" && (item["props"]?.AsArray()?.Count ?? 0) == 0, "Invalid catalog entry");
                rows.Add(id, item);
                var needed = new HashSet<long> { catalog.PathId, container.PathId, motions[clip] };
                if (motions.TryGetValue(clip + "_Face", out var face)) needed.Add(face);
                foreach (string key in new[] { "audio", "intro" })
                {
                    if (string.IsNullOrEmpty(item[key]?.GetValue<string>())) continue;
                    string digest = item[key + "Hash"].GetValue<string>();
                    Require(Regex.IsMatch(digest, @"\A[0-9a-f]{64}\z"), "Missing source digest");
                    needed.Add(sounds["Sound_" + digest]);
                }
                Require(needed.Any(streams.ContainsKey), "Expected an existing audio binding");
                keep.Add(id, needed);
            }
            Require(keep.Values.SelectMany(x => x).ToHashSet().SetEquals(fields.Keys), "Unreferenced objects");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Save(int id, string destination, string digest)
    {
        string name = Path.GetFileName(destination);
        // Per-module CAB identities allow the original and all outputs to
        // coexist during the Unity comparison, without pretending this is a
        // Unity 6 re-export or changing the original SDK's build revision.
        string cab = "CAB-" + Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(digest + "/" + name)), 0, 16).ToLowerInvariant();
        var selected = keep[id];
        var selectedBook = new JsonObject
        {
            ["profile"] = book["profile"].DeepClone(),
            ["items"] = new JsonArray(rows[id].DeepClone())
        };
        info["m_Script"].AsString = selectedBook.ToJsonString();
        catalog.SetNewData(info);
        root["m_Name"].AsString = root["m_AssetBundleName"].AsString = name;
        var containerArray = root["m_Container"]["Array"];
        var preloadArray = root["m_PreloadTable"]["Array"];
        // A supported legacy CB entry has one pointer, to itself. Both
        // arrays must be filtered together before rewriting preload indices.
        var links = containerArray.Children.Where(x => selected.Contains(Pointer(x["second"]["asset"]))).ToList();
        var preloads = links.Select(x => preloadArray.Children[x["second"]["preloadIndex"].AsInt]).ToList();
        for (int i = 0; i < links.Count; i++) links[i]["second"]["preloadIndex"].AsInt = i;
        containerArray.Children = links;
        preloadArray.Children = preloads;
        containerArray.AsArray = new AssetTypeArrayInfo(links.Count);
        preloadArray.AsArray = new AssetTypeArrayInfo(preloads.Count);
        container.SetNewData(root);
        assets.Name = cab;
        resource.Name = cab + ".resource";
        using var output = new MemoryStream();
        foreach (var entry in data.file.AssetInfos)
        {
            if (!selected.Contains(entry.PathId)) { entry.SetRemoved(); continue; }
            if (entry.TypeId != 83) continue;
            var audio = fields[entry.PathId];
            var loc = audio["m_Resource"];
            loc["m_Source"].AsString = $"archive:/{cab}/{resource.Name}";
            loc["m_Offset"].AsULong = checked((ulong)output.Position);
            output.Write(streams[entry.PathId]);
            entry.SetNewData(audio);
        }
        resource.SetNewData(output.ToArray());
        assets.SetNewData(data.file);
        using var expanded = new MemoryStream();
        using var writer = new AssetsFileWriter(expanded);
        bundle.Write(writer, 0);
        writer.Flush();
        // Pack reads from the beginning of the uncompressed bundle and will
        // close its reader. Keep the asset writer on its own backing stream.
        using var unpacked = new MemoryStream(expanded.ToArray(), false);
        var rebuilt = new AssetBundleFile();
        rebuilt.Read(new AssetsFileReader(unpacked));
        try
        {
            using var zip = File.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var final = new AssetsFileWriter(zip);
            rebuilt.Pack(final, AssetBundleCompressionType.LZ4, true, null);
        }
        finally { rebuilt.Close(); }
        using var check = new LegacyLibrary(destination);
        Require(check.rows.Count == 1 && JsonNode.DeepEquals(check.rows[id], rows[id]) &&
                selected.SetEquals(check.fields.Keys) && check.assets.Name == cab, "Split catalog or container mismatch");
        Require(check.streams.Count == streams.Keys.Count(selected.Contains), "Changed number of streams");
        foreach (long key in selected)
        {
            if (key == container.PathId || key == catalog.PathId) continue;
            if (streams.TryGetValue(key, out var original))
                Require(check.streams[key].AsSpan().SequenceEqual(original), "Changed encoded audio");
            else
                Require(check.fields[key]["m_Script"].AsByteArray.AsSpan().SequenceEqual(fields[key]["m_Script"].AsByteArray), "Changed motion");
        }
        Console.WriteLine($"CB ARCHIVE PASS {id} objects={selected.Count} streams={check.streams.Count} bytes={output.Length}");
    }

    public void Dispose() => manager.UnloadAll(true);

    public static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Expected source and new output folder");
        string file = Path.GetFullPath(args[0]), folder = Path.GetFullPath(args[1]);
        string stem = Path.GetFileNameWithoutExtension(file);
        Require(!Directory.Exists(folder) && !File.Exists(folder) &&
                Regex.IsMatch(stem, @"\Acb-actions-[a-z0-9][a-z0-9_-]{0,43}\z"), "Invalid destination or legacy name");
        using var locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        string hash = Convert.ToHexString(SHA256.HashData(locked));
        int[] ids;
        using (var scan = new LegacyLibrary(file)) ids = scan.rows.Keys.Order().ToArray();
        Directory.CreateDirectory(folder);
        foreach (int id in ids)
        {
            // Reopen the unmodified input for each write so discarded objects,
            // array offsets and CAB names can never leak between actions.
            using var copy = new LegacyLibrary(file);
            copy.Save(id, Path.Combine(folder, FormattableString.Invariant($"{stem}-{id:D3}.bundle")), hash);
        }
    }
}
