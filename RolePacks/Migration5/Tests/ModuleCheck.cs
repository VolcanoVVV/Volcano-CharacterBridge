// Editor-only tests for the trusted modules. The actual IL2CPP entry points
// are tested separately against the local 5.0 interop assemblies.
using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;

public static class ModuleCheck
{
    static void Load()
    {
        RoleModule.Register("Appraiser", new LocalRoles.AppraiserModule());
        RoleModule.Register("Lacrimosa", new LocalRoles.LacrimosaFit());
        RoleModule.Register("Luxier", new LuxierModule());
        foreach (var id in new[] { "Appraiser", "Daniya", "Evelyn", "Lacrimosa", "Luxier", "Perlica", "Yvonne" })
        {
            var module = RoleModule.Find(id);
            if (module == null) throw new InvalidDataException("Missing editor module " + id);
            Debug.Log("MODULE ACTIVE " + id + " " + module.GetType().FullName);
        }
    }

    static void Asset(string id)
    {
        var path = Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),
            "SPT_Runtime/user/mods/Volcano-" + id + "/bundles/characterbridge/" + id.ToLowerInvariant() + ".bundle");
        var pack = AssetBundle.LoadFromFile(path);
        if (!pack) throw new InvalidDataException(path);
        try
        {
            var profile = CharacterAsset.Read(pack, CharacterAsset.Key(id));
            if (profile.id != id) throw new InvalidDataException("Incorrect role " + id);
            if (id == "Yvonne")
            {
                var spring = profile.art.role.soft.Single(s => s.id == "chest" && s.prefix == "Chest_").spring;
                if (spring == null || spring.frequency != 3.4f || spring.travelMM != 48 || spring.section != "Chest")
                    throw new InvalidDataException("Missing configured spring " + id);
                Debug.Log("MODULE CONFIG PASS Yvonne");
            }
            if (id == "Lumine")
            {
                var root = pack.LoadAllAssets<GameObject>().Single();
                var bones = root.GetComponentsInChildren<Transform>(true);
                var mounts = LumineMounts.Names;
                if (mounts.Length != 2 || mounts.Distinct().Count() != 2 ||
                    mounts.Any(name => bones.Count(b => b.name == name) != 1))
                    throw new InvalidDataException("Ambiguous or missing mount in " + id);
                Debug.Log("MODULE MOUNTS PASS Lumine");
            }
        }
        finally { pack.Unload(true); }
    }

    public static void Run()
    {
        Load();
        Asset("Yvonne");
        Asset("Lumine");
        InteractionTests.Run();
    }

    public static void Rifles() { Load(); InteractionTests.Rifles(); }
    public static void Props() { Load(); InteractionTests.Props(); }
    public static void Wrists() { Load(); InteractionTests.Wrists(); }
}
