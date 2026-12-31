using Microsoft.Extensions.Hosting;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Loaders;
using SPTarkov.Server.Core.Models.Spt.Mod;
using Range = SemanticVersioning.Range;
using Version = SemanticVersioning.Version;

namespace CharacterBridge.TestOnly;

public record Metadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.volcano.characterbridge.testonly";
    public string Name { get; init; } = "CharacterBridge isolated host test";
    public string Author { get; init; } = "Volcano";
    public Version Version { get; init; } = new("1.0.0");
    public Range SptVersion { get; init; } = new("~5.0.0");
    public string License { get; init; } = "GPL-3.0-only";
    public Dictionary<string, Range>? ModDependencies { get; init; } = new();
    public string? Url { get; init; }
    public List<string>? Contributors { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public bool HasPrepatcher { get; init; }
}

// Test-only assembly. Never part of a release archive or a normal server installation.
[Injectable(InjectionType.Transient, OnLoadOrder.PostLoad + 100)]
public sealed class Probe(IHostApplicationLifetime lifetime, BundleLoader loader) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken token)
    {
        var id = Environment.GetEnvironmentVariable("CB_TEST_HOST_ID");
        if (!Guid.TryParseExact(id, "N", out _) ||
            Directory.GetParent(Environment.CurrentDirectory)?.Name != id ||
            !File.Exists("../.cb-fixture")) return Task.CompletedTask;

        lifetime.ApplicationStarted.Register(() =>
        {
            Console.WriteLine($"[CB.TestOnly] host started {id}, bundles={loader.GetBundles().Count}");
            const string mod = "user/mods/CharacterBridge.Server";
            const string prefix = "characterbridge/actions/";
            string folder = Path.Combine(mod, "bundles", prefix);
            if (Directory.Exists(folder))
                foreach (var file in Directory.EnumerateFiles(folder, "*.bundle"))
                {
                    string name = Path.GetFileName(file);
                    var info = loader.GetBundle(prefix + name);
                    if (info == null || info.FileName != prefix + name || info.Dependencies.Count != 0 ||
                        info.Size != new FileInfo(file).Length || info.ModPath.Replace('\\', '/') != mod) continue;
                    Console.WriteLine($"[CB.TestOnly] action {name} verified {info.Size} bytes crc={info.Crc:X8}");
                }
            lifetime.StopApplication();
        });
        return Task.CompletedTask;
    }
}
