using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Unity.IL2CPP;

namespace CharacterBridge.Tests;

// Scan the actual release layout with the target loader. Never start Unity, execute a
// plugin, or let the chainloader create a cache/config under the user's installation.
internal static class InstallDiscovery
{
    // Do not resolve the loader base class until Program registers the game's assembly resolver.
    private sealed class Scanner : BaseChainloader<BasePlugin>
    {
        public IList<PluginInfo> Scan(string root) => DiscoverPluginsFrom(root, null);

        public override BasePlugin LoadPlugin(PluginInfo pluginInfo, Assembly pluginAssembly) =>
            throw new InvalidOperationException("Discovery must not load plugins");
    }

    internal static void CheckVersionRange(BepInDependency dependency)
    {
        var range = dependency.VersionRange;
        if (dependency.Flags != BepInDependency.DependencyFlags.HardDependency || range == null)
            throw new InvalidDataException("Missing hard SPT dependency");
        foreach (string version in new[] { "5.0.0", "5.0.1", "5.0.27" })
            if (!range.IsSatisfied(version)) throw new InvalidDataException($"Missing client patch {version} in {range}");
        foreach (string version in new[] { "4.1.7", "5.0.0-pre.1", "5.0.2-beta.1", "5.1.0", "6.0.0" })
            if (range.IsSatisfied(version)) throw new InvalidDataException($"Unexpected client patch {version} in {range}");
    }

    // A SemVer range alone cannot make an assembly compiled against a newer
    // SPT/interop compatible with an older loader. Check the actual ZIP bytes.
    private static void CheckReferences(string game, string file, bool server)
    {
        using var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(file);
        foreach (var reference in assembly.MainModule.AssemblyReferences)
        {
            var name = reference.Name;
            string relative;
            if (server && (name.StartsWith("SPTarkov.", StringComparison.Ordinal) || name == "SemanticVersioning"))
                relative = "SPT_Runtime";
            else if (!server && name.StartsWith("SPTushonka.", StringComparison.Ordinal))
                relative = "BepInEx/plugins/sptushonka";
            else if (!server && (name.StartsWith("BepInEx.", StringComparison.Ordinal) ||
                                 name.StartsWith("Il2CppInterop.", StringComparison.Ordinal) ||
                                 name is "0Harmony" or "SemanticVersioning"))
                relative = "BepInEx/core";
            else continue;
            if (!Regex.IsMatch(name, @"\A[A-Za-z0-9.]+\z"))
                throw new InvalidDataException($"Unexpected assembly name {name}");
            var actual = AssemblyName.GetAssemblyName(Path.Combine(game, relative, name + ".dll"));
            if (actual.Name != name || actual.Version < reference.Version)
                throw new InvalidDataException($"{assembly.Name.Name} needs {name} {reference.Version}, installed {actual.Version}");
        }
    }

    private static PluginInfo ReadSptPlugin(string bepin)
    {
        string path = Path.Combine(bepin, "plugins", "sptushonka", "SPTushonka.Custom.dll");
        using var dll = Mono.Cecil.AssemblyDefinition.ReadAssembly(path, TypeLoader.ReaderParameters);
        return dll.MainModule.Types.Where(type => type.CustomAttributes.Any(a => a.AttributeType.FullName == typeof(BepInPlugin).FullName))
            .Select(type => BaseChainloader<BasePlugin>.ToPluginInfo(type, path))
            .Single(p => p?.Metadata.GUID == "com.sptushonka.custom");
    }

    public static void Verify(string game, string archive, int roles, bool dance)
    {
        const string client = "BepInEx/plugins/CharacterBridge/";
        const string core = client + "CharacterBridge.dll";
        const string api = client + "CharacterBridge.API.dll";
        const string addon = client + "Dance/CharacterBridge.Dance.dll";
        const string server = "SPT_Runtime/user/mods/CharacterBridge.Server/CharacterBridge.Server.dll";
        var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [BridgePlugin.Id] = core,
            ["volcano.characterbridge"] = core
        };
        if (dance) expected.Add("com.volcano.characterbridge.dance", addon);
        var fixture = Directory.CreateTempSubdirectory("cb-discovery-");
        var root = fixture.FullName;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var zip = ZipFile.OpenRead(archive))
        foreach (var entry in zip.Entries)
        {
            string key = entry.FullName;
            if (!key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
            if (key == server)
            {
                var serverFile = Path.Combine(root, "CharacterBridge.Server.dll");
                entry.ExtractToFile(serverFile);
                CheckReferences(game, serverFile, true);
                continue;
            }
            if (!seen.Add(key)) throw new InvalidDataException($"Duplicate assembly {key}");
            if (key != core && key != api && !(dance && key == addon))
            {
                var role = Regex.Match(key, @"\ABepInEx/plugins/CharacterBridge/Roles/([A-Za-z][A-Za-z0-9]{1,29})/LocalRole\.\1\.dll\z");
                if (!role.Success) throw new InvalidDataException($"Unexpected plugin path {key}");
                expected.Add("local.characterbridge." + role.Groups[1].Value.ToLowerInvariant(), key);
            }
            var path = Path.Combine(root, key);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            entry.ExtractToFile(path);
            CheckReferences(game, path, false);
        }
        if (!seen.Contains(api) || seen.Count != 2 + roles + (dance ? 1 : 0))
            throw new InvalidDataException("Client assembly count or API mismatch");

        var bepin = Path.Combine(game, "BepInEx");
        BepInEx.Paths.SetExecutablePath(Path.Combine(root, "EscapeFromTarkov.exe"), Path.Combine(root, "BepInEx"),
            Path.Combine(bepin, "interop"), false, [Path.Combine(bepin, "core"), Path.Combine(bepin, "interop")]);
        // The in-game preloader normally supplies this path to Cecil.
        TypeLoader.CecilResolver.AddSearchDirectory(Path.Combine(bepin, "core"));
        TypeLoader.CecilResolver.AddSearchDirectory(Path.Combine(bepin, "plugins", "sptushonka"));
        var spt = ReadSptPlugin(bepin);
        var found = new Scanner().Scan(Path.Combine(root, "BepInEx", "plugins"));
        var main = found.Single(p => p.Metadata.GUID == BridgePlugin.Id);
        foreach (var plugin in found)
        {
            string id = plugin.Metadata.GUID;
            string location = Path.GetRelativePath(root, plugin.Location).Replace('\\', '/');
            if (!expected.Remove(id, out var key) || key != location ||
                plugin.Processes.Single().ProcessName != "EscapeFromTarkov.exe" ||
                plugin.Dependencies.Single().DependencyGUID != (id == BridgePlugin.Id ? "com.sptushonka.custom" : BridgePlugin.Id))
                throw new InvalidDataException($"Invalid plugin {id} in {location}");
            var dependency = plugin.Dependencies.Single();
            var provider = id == BridgePlugin.Id ? spt : main;
            if (dependency.VersionRange != null && !dependency.VersionRange.IsSatisfied(provider.Metadata.Version))
                throw new InvalidDataException($"{id} requires {dependency.DependencyGUID} {dependency.VersionRange}, installed {provider.Metadata.Version}");
        }
        CheckVersionRange(main.Dependencies.Single());
        if (expected.Count != 0)
            throw new InvalidDataException($"Missing plugins {string.Join(", ", expected.Keys)} in {root}");
        fixture.Delete(true);
        Console.WriteLine($"DISCOVERY PASS BepInEx | {found.Count} plugins including legacy marker | roles={roles} dance={dance} SPT={spt.Metadata.Version}");
    }
}
