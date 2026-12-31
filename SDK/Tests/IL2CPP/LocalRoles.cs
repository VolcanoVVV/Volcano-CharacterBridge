using System.Reflection;
using System.Runtime.Loader;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;

namespace CharacterBridge.Tests;

internal static class LocalRoles
{
    public static void Run()
    {
        // Restrict loading to the repository's trusted build list. Never infer
        // a plug-in name from a profile or a downloaded role bundle.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../RolePacks"));
        var ids = File.ReadAllLines(Path.Combine(root, "..", "SDK", "Tools", "RoleExtensions.txt"));
        if (ids.Length == 0 || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length)
            throw new InvalidDataException("Invalid role extension list");
        using var host = new RoleExtensionHost();
        foreach (string id in ids)
        {
            if (id.Length is < 2 or > 30 || !char.IsAsciiLetter(id[0]) || !id.All(char.IsAsciiLetterOrDigit))
                throw new InvalidDataException("Invalid extension ID");
            var path = Path.Combine(root, id, "bin", "Release", "net10.0", $"LocalRole.{id}.dll");
            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            var entry = assembly.GetType($"LocalRoles.{id}Entry", true);
            if (entry.BaseType != typeof(BasePlugin) || assembly.GetName().Name != $"LocalRole.{id}")
                throw new InvalidDataException(id + " plugin identity");
            IDisposable lease = null;
            RoleModule module;
            var references = assembly.GetReferencedAssemblies().Select(r => r.Name).ToArray();
            if (references.Contains("CharacterBridge.API"))
            {
                if (references.Contains("CharacterBridge")) throw new InvalidDataException("Mixed role contract");
                var provider = assembly.GetType($"LocalRoles.{id}Module", true);
                lease = (IDisposable)provider.GetMethod("Register", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
                module = RoleModule.Find(id);
                if (lease == null || module == null) throw new InvalidDataException("No role lease " + id);
            }
            else
            {
                var provider = assembly.GetExportedTypes().Single(t => !t.IsAbstract && typeof(RoleModule).IsAssignableFrom(t));
                module = (RoleModule)Activator.CreateInstance(provider);
                RoleModule.Register(id, module);
            }
            try
            {
                if (!ReferenceEquals(module, RoleModule.Find(id))) throw new InvalidDataException(id + " register");
                var skin = module.LowLightSkin;
                if (id == "Daniya" && (skin.x != .237f || skin.y != .049f || skin.z != .18f || skin.w != .051f))
                    throw new InvalidDataException("Daniya low-light palette");
                if (id == "Perlica" && (skin.x != 0 || skin.y != 0 || skin.z != 0 || skin.w != 0))
                    throw new InvalidDataException("Unexpected skin preset on the control role");
                var file = new ConfigFile(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N") + ".cfg"), false)
                    { SaveOnConfigSet = false };
                var role = new RoleSettings { label = id };
                if (id == "Yvonne")
                {
                    if (lease == null) throw new InvalidDataException("Yvonne must use the public contract");
                    role.soft = [RoleExtensionTests.Slider("chest", "Chest_")];
                    module.Configure(new Profile { id = id, art = new ArtistStyle { role = role } });
                    if (role.soft[0].spring is not { response: 2.5f, frequency: 3.4f, damping: .45f, threshold: 0,
                        acceleration: 18, travelMM: 48, section: "Chest", label: "胸部物理" })
                        throw new InvalidDataException("Yvonne spring defaults changed");
                }
                var bindings = new WorkshopRuntime.RoleBindings(file, id, role);
                if (id == "Yvonne") RoleExtensionTests.Exercise(file, id, bindings, role.soft[0].spring);
                var section = "Physics." + id;
                var keys = file.Keys.Where(k => k.Section.StartsWith("Physics.", StringComparison.Ordinal)).ToArray();
                if (keys.Any(k => k.Section != section)) throw new InvalidDataException("Parameters leaked into " + id);
                using var settings = System.Text.Json.JsonDocument.Parse(module.LocalParameters ?? "{\"controls\":[]}");
                var controls = settings.RootElement.GetProperty("controls");
                if (keys.Length != controls.GetArrayLength()) throw new InvalidDataException(id + " missing controls");
                foreach (var item in controls.EnumerateArray())
                {
                    var key = item.GetProperty("id").GetString();
                    if (!file.TryGetEntry<float>(section, key, out var slider) ||
                        slider.Description.AcceptableValues is not AcceptableValueRange<float> range ||
                        range.MinValue != item.GetProperty("min").GetSingle() ||
                        range.MaxValue != item.GetProperty("max").GetSingle() ||
                        (float)slider.DefaultValue != item.GetProperty("value").GetSingle())
                        throw new InvalidDataException(id + " invalid setting " + key);
                    foreach (var value in new[] { range.MinValue, range.MaxValue, (float)slider.DefaultValue })
                    {
                        slider.Value = value;
                        bindings.Sync(null, null, true);
                    }
                }
                if (id == "Daniya")
                {
                    var fields = new Dictionary<string,string> {
                        ["gem"]="GemGrams", ["link"]="LinkGrams", ["flex"]="Flex",
                        ["drag"]="Drag", ["swing"]="Swing", ["wind"]="WindGain"
                    };
                    if (file.Keys.Count(k => k.Section == "Physics.Daniya") != fields.Count)
                        throw new InvalidDataException("Physics schema");
                    foreach (var (key,name) in fields)
                    {
                        var type = assembly.GetType("CharacterBridge.Daniya" + (key == "wind" ? "Drape" : "Pendant"), true);
                        var field = type.GetField(name, BindingFlags.Public | BindingFlags.Static);
                        if (!file.TryGetEntry<float>("Physics.Daniya", key, out var slider))
                            throw new InvalidDataException("Missing slider " + key);
                        var range = (AcceptableValueRange<float>)slider.Description.AcceptableValues;
                        foreach (var value in new[] { range.MinValue, range.MaxValue, (float)slider.DefaultValue })
                        {
                            slider.Value = value;
                            bindings.Sync(null, null, true);
                            if (!value.Equals(field.GetValue(null))) throw new InvalidDataException("No effect " + key);
                        }
                    }
                    Console.WriteLine("PASS Daniya physics: six solver fields, min/max/reset");
                }
                if (File.Exists(file.ConfigFilePath)) throw new InvalidDataException("Settings written by test");
            }
            finally
            {
                if (lease != null) lease.Dispose();
                else RoleModule.Unregister(id, module);
            }
            if (RoleModule.Find(id) != null) throw new InvalidDataException(id + " unregister");
            Console.WriteLine($"PASS local role {id} registration and release");
        }
    }
}
