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
            if (!key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || key == server) continue;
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
        }
        if (!seen.Contains(api) || seen.Count != 2 + roles + (dance ? 1 : 0))
            throw new InvalidDataException("Client assembly count or API mismatch");

        var bepin = Path.Combine(game, "BepInEx");
        BepInEx.Paths.SetExecutablePath(Path.Combine(root, "EscapeFromTarkov.exe"), Path.Combine(root, "BepInEx"),
            Path.Combine(bepin, "interop"), false, [Path.Combine(bepin, "core"), Path.Combine(bepin, "interop")]);
        // The in-game preloader normally supplies this path to Cecil.
        TypeLoader.CecilResolver.AddSearchDirectory(Path.Combine(bepin, "core"));
        var found = new Scanner().Scan(Path.Combine(root, "BepInEx", "plugins"));
        foreach (var plugin in found)
        {
            string id = plugin.Metadata.GUID;
            string location = Path.GetRelativePath(root, plugin.Location).Replace('\\', '/');
            if (!expected.Remove(id, out var key) || key != location ||
                plugin.Processes.Single().ProcessName != "EscapeFromTarkov.exe" ||
                plugin.Dependencies.Single().DependencyGUID != (id == BridgePlugin.Id ? "com.sptushonka.custom" : BridgePlugin.Id))
                throw new InvalidDataException($"Invalid plugin {id} in {location}");
        }
        if (expected.Count != 0)
            throw new InvalidDataException($"Missing plugins {string.Join(", ", expected.Keys)} in {root}");
        fixture.Delete(true);
        Console.WriteLine($"DISCOVERY PASS BepInEx | {found.Count} plugins including legacy marker | roles={roles} dance={dance}");
    }
}
