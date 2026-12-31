using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Loaders;
using SPTarkov.Server.Core.Models.Spt.Bundles;
using SPTarkov.Server.Core.Services.Server;
using Path = System.IO.Path;

namespace CharacterBridge.Server;

// Dance is optional. A server with no role database can still host actions.
// SPT 5 resolves ModPath + "/bundles/" + FileName locally and uses that same
// key for downloads. Use its public loader and hash service without modifying
// the mod directory or generating a bundles.json in it.
[Injectable(InjectionType.Transient, OnLoadOrder.SaveCallbacks - 1)]
public sealed class ActionRegistration(BundleLoader loader, BundleHashCacheService cache) : IOnLoad
{
    private const string Prefix = "characterbridge/actions/";
    private static readonly Regex Name = new(
        @"\A(?:dance-[a-z0-9][a-z0-9_-]{0,73}|cb-actions-[a-z0-9][a-z0-9_-]{0,47})\.bundle\z",
        RegexOptions.CultureInvariant);

    public async Task OnLoadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string root = Path.GetDirectoryName(typeof(ActionRegistration).Assembly.Location)!;
        string modPath = Path.GetRelativePath(Directory.GetCurrentDirectory(), root).Replace('\\', '/');
        string[] files;
        try
        {
            if (!modPath.StartsWith("user/mods/", StringComparison.Ordinal) ||
                modPath.Split('/').Any(part => part is "." or ".." or ""))
                throw new InvalidDataException("Unexpected SPT mod location");
            string folder = Directory.GetCurrentDirectory();
            foreach (string segment in (modPath + "/bundles/characterbridge/actions").Split('/'))
            {
                folder = Path.Combine(folder, segment);
                if (!Directory.Exists(folder)) return;
                RequirePlain(folder);
            }
            files = Directory.GetFiles(folder, "*.bundle", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.WriteLine($"[CharacterBridge.Server] CB711 actions unavailable: {ex.Message}");
            return;
        }

        int count = 0;
        foreach (string file in files)
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileName(file);
            try
            {
                if (!Name.IsMatch(name)) throw new InvalidDataException("Expected dance-<slug>.bundle or a legacy cb-actions library");
                string key = Prefix + name;
                if (loader.GetBundle(key) != null) throw new InvalidDataException("Bundle already registered. Keep one copy");
                RequirePlain(file);
                // Keep writers out between the header check and SPT's CRC read.
                using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                CheckHeader(stream, name.StartsWith("cb-actions-", StringComparison.Ordinal));
                var digest = await cache.GetOrCalculateHashAsync(file, token);
                token.ThrowIfCancellationRequested();
                if (digest == null || digest.Size != stream.Length || digest.ModifiedUtcTicks != File.GetLastWriteTimeUtc(file).Ticks)
                    throw new InvalidDataException("Bundle changed during indexing");
                var info = new BundleInfo
                {
                    ModPath = modPath,
                    Bundle = new BundleManifestEntry { Key = key, DependencyKeys = [] },
                    Crc = digest.Crc, Size = digest.Size, ModifiedUtcTicks = digest.ModifiedUtcTicks
                };
                loader.AddBundle(key, info);
                if (!ReferenceEquals(loader.GetBundle(key), info)) throw new InvalidDataException("Bundle key conflict");
                count++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.WriteLine($"[CharacterBridge.Server] CB712 skipped {name}: {ex.Message}");
            }
        }
        Console.WriteLine($"[CharacterBridge.Server] Action bundles registered {count}/{files.Length}");
    }

    private static void RequirePlain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked action input");
    }

    // Cheap transport checks only. Unity verifies the actual catalog, track,
    // skeleton and optional face channels before an action appears in the UI.
    private static void CheckHeader(Stream stream, bool legacy)
    {
        Span<byte> bytes = stackalloc byte[64];
        stream.ReadExactly(bytes);
        if (!bytes.StartsWith("UnityFS\0"u8)) throw new InvalidDataException("Not a UnityFS action bundle");
        var version = bytes[12..];
        int end = version.IndexOf((byte)0);
        if (end < 1) throw new InvalidDataException("Missing UnityFS version");
        var revision = version[(end + 1)..];
        ReadOnlySpan<byte> current = "6000.5.7f1\0"u8;
        ReadOnlySpan<byte> prior = "2022.3.43f1\0"u8;
        int length = revision.StartsWith(current) ? current.Length :
            legacy && revision.StartsWith(prior) ? prior.Length : 0;
        if (length == 0 || revision.Length < length + 8 ||
            BinaryPrimitives.ReadInt64BigEndian(revision[length..]) != stream.Length)
            throw new InvalidDataException("Unsupported Unity revision or truncated action bundle");
    }
}
