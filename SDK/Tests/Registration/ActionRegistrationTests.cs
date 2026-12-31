using System.Buffers.Binary;
using System.Reflection;
using CharacterBridge.Server;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Callbacks;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Loaders;
using SPTarkov.Server.Core.Services.Server;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;
using Path = System.IO.Path;

internal static class ActionRegistrationTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    internal static async Task Run(string mod)
    {
        Check(Path.GetDirectoryName(typeof(ActionRegistration).Assembly.Location) == mod, "Wrong action module");
        Check(typeof(ActionRegistration).IsAssignableTo(typeof(IOnLoad)) &&
              typeof(ActionRegistration).GetCustomAttribute<Injectable>() != null, "Inactive startup service");
        const string prefix = "characterbridge/actions/";
        const string relative = "user/mods/CharacterBridge.Server";
        var directory = Path.Combine(mod, "bundles", prefix);
        Check(!Directory.Exists(directory) && !Directory.Exists(Path.Combine(mod, "Roles")), "Need an empty action fixture");
        var json = new JsonUtil([new SptJsonConverterRegistrator()]);
        var hash = new HashUtil(null!);
        var cache = new BundleHashCacheService(json, hash, new FileUtil());
        BundleLoader Fresh() => new(null!, json, cache);
        async Task<BundleLoader> Restart(params string[] files)
        {
            var loader = Fresh();
            await new ActionRegistration(loader, cache).OnLoadAsync(default);
            Check(loader.GetBundles().Count == files.Length, "Unexpected action count");
            foreach (string file in files)
            {
                string key = prefix + file;
                var info = loader.GetBundle(key) ?? throw new InvalidDataException(key);
                string path = Path.Combine(directory, file);
                Check(info.ModPath == relative && info.FileName == key && info.Dependencies.Count == 0 &&
                      info.Size == new FileInfo(path).Length && info.Crc == await hash.GenerateCrc32ForFileAsync(path, default),
                      "Bundle metadata " + key);
            }
            return loader;
        }

        // Synthetic headers exercise the transport boundary only. Actual
        // Unity validation is a separate builder/readback test.
        void Fixture(string name, string revision, int declared = 128)
        {
            var path = Path.Combine(directory, name);
            using var writer = File.Open(path, FileMode.CreateNew);
            Span<byte> data = stackalloc byte[128];
            data.Clear();
            var header = System.Text.Encoding.ASCII.GetBytes("UnityFS\0\0\0\0\x08" + "5.x.x\0" + revision + "\0");
            header.CopyTo(data);
            BinaryPrimitives.WriteInt64BigEndian(data[header.Length..], declared);
            writer.Write(data);
        }
        const string a = "dance-fixture-a.bundle", b = "dance-fixture-b.bundle", old = "cb-actions-fixture.bundle";
        await Restart();
        Directory.CreateDirectory(directory);
        Fixture(a, "6000.5.7f1");
        await Restart(a);
        Fixture(b, "6000.5.7f1");
        await Restart(a, b);
        string pathA = Path.Combine(directory, a);
        File.Move(pathA, pathA + ".inactive");
        await Restart(b);
        File.Move(pathA + ".inactive", pathA);
        // Preserve length while replacing the contents, as extracting a
        // rebuilt module over an older copy can do.
        var before = (await Restart(a, b)).GetBundle(prefix + a)!.Crc;
        var original = File.GetLastWriteTimeUtc(pathA);
        using (var update = File.OpenWrite(pathA))
        {
            update.Position = update.Length - 1;
            update.WriteByte(1);
        }
        File.SetLastWriteTimeUtc(pathA, original.AddMinutes(-1));
        Check((await Restart(a, b)).GetBundle(prefix + a)!.Crc != before, "Stale same-size module after replacement");
        Fixture(old, "2022.3.43f1");
        Fixture("dance-old.bundle", "2022.3.43f1");
        Fixture("dance-cut.bundle", "6000.5.7f1", 129);
        Fixture("unknown.bundle", "6000.5.7f1");
        File.WriteAllText(Path.Combine(directory, "dance-bad.bundle"), "Not an asset bundle");
        Directory.CreateDirectory(Path.Combine(directory, "other"));
        Fixture("other/dance-nested.bundle", "6000.5.7f1");
        var last = await Restart(a, b, old);
        var previous = last.GetBundle(prefix + a);
        await new ActionRegistration(last, cache).OnLoadAsync(default);
        Check(ReferenceEquals(previous, last.GetBundle(prefix + a)) && last.GetBundles().Count == 3, "Duplicate replaced");
        var cancelled = Fresh();
        try
        {
            await new ActionRegistration(cancelled, cache).OnLoadAsync(new CancellationToken(true));
            throw new InvalidDataException("Cancellation was ignored");
        }
        catch (OperationCanceledException) { Check(cancelled.GetBundles().Count == 0, "Partial index"); }
        var examples = Path.GetFullPath("../examples");
        var additional = Directory.Exists(examples) ? Directory.GetFiles(examples).Select(x => Path.GetFileName(x)).ToArray() : [];
        foreach (string file in additional) File.Copy(Path.Combine(examples, file), Path.Combine(directory, file));
        var catalog = await Restart([a, b, old, .. additional]);
        Check(!File.Exists(Path.Combine(mod, "bundles.json")) && !Directory.Exists("user/profiles"), "Unexpected state written");
        var callbacks = new BundleCallbacks(new HttpResponseUtil(json, null!), catalog);
        File.WriteAllText("../manifest.json", await callbacks.GetBundles("/singleplayer/bundles", null!, default));
        Console.WriteLine($"ACTION SERVER PASS empty/add/add/remove/restore, legacy, duplicates, invalid, cancellation, real inputs={additional.Length}");
    }
}
