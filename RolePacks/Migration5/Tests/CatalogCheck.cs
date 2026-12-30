using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CharacterBridge;
using UnityEngine;

// Keep the display assets and thumbnails alive while the game-facing hosts
// are all open. This catches collisions that disappear in a one-role test.
public static class CatalogCheck
{
    static string Fingerprint(string file)
    {
        using var input = File.OpenRead(file);
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }

    public static void Run()
    {
        string root = Environment.GetEnvironmentVariable("CB_CATALOG_EXPORT");
        var ids = Environment.GetEnvironmentVariable("CB_CARD_IDS").Split(',');
        if (ids.Length != 20 || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length ||
            ids[0] != "Daniya" || ids.Any(id => !Regex.IsMatch(id, @"\A[A-Za-z][A-Za-z0-9]{1,29}\z")))
            throw new InvalidDataException("Expected Daniya and nineteen other roles");
        var open = new List<AssetBundle>();
        var cards = new List<PreviewCardTexture>();
        var models = new Dictionary<string, AssetBundle>();
        string Bundles(string id) => Path.Combine(root, "Roles", id, "bundles");
        AssetBundle Load(string file)
        {
            var bundle = AssetBundle.LoadFromFile(file);
            if (!bundle) throw new InvalidDataException("Concurrent load failed " + file);
            open.Add(bundle);
            if (bundle.GetAllAssetNames().Length == 0) throw new InvalidDataException("Empty bundle " + file);
            return bundle;
        }
        try
        {
            foreach (string id in ids)
            {
                var stem = id.ToLowerInvariant();
                string dir = Bundles(id);
                foreach (var file in Directory.GetFiles(dir, "*.bundle", SearchOption.AllDirectories).OrderBy(f => f))
                    Debug.Log("CATALOG FILE " + Fingerprint(file) + " " + id + "/bundles/" +
                              file.Substring(dir.Length + 1).Replace('\\', '/'));
                var pack = Load(Path.Combine(dir, "characterbridge", stem + ".bundle"));
                models.Add(id, pack);
                var profile = CharacterAsset.Read(pack, CharacterAsset.Key(id));
                var prefab = pack.LoadAsset<GameObject>("assets/output/" + stem + "/avatar.prefab");
                if (profile.id != id || !prefab) throw new InvalidDataException("Unexpected display model " + id);
                var skin = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
                if (!skin.sharedMesh || skin.sharedMesh.vertexCount == 0 ||
                    !CharacterAsset.ResolveRenderer(profile, pack, null, skin))
                    throw new InvalidDataException("Missing mesh or renderer " + id);
                if (id == "Perlica") Load(Path.Combine(dir, "characterbridge", "actions", "perlica.bundle"));
                foreach (string part in new[] { "head", "top", "bottom" })
                {
                    string file = Path.Combine(root, "Portraits", "volcano_" + stem, part + ".png");
                    cards.Add(new PreviewCardTexture(File.ReadAllBytes(file)));
                    Debug.Log("CATALOG SPRITE " + Fingerprint(file) + " volcano_" + stem + "/" + part + ".png");
                }
                Debug.Log("CATALOG DISPLAY PASS " + id);
            }
            RoleHostCatalog.CheckTogether(ids, Bundles);
            // Unloading the hosts must not invalidate any previously selected display.
            foreach (var pair in models)
            {
                var profile = CharacterAsset.Read(pair.Value, CharacterAsset.Key(pair.Key));
                if (profile.id != pair.Key) throw new InvalidDataException("Lost display " + pair.Key);
            }
            if (open.Count != 21 || cards.Count != 60 || cards.Any(card => !card.Alive))
                throw new InvalidDataException("Incomplete live catalog");
        }
        finally
        {
            foreach (var card in cards) card.Dispose();
            for (int i = open.Count - 1; i >= 0; --i) open[i].Unload(true);
        }
        if (cards.Any(card => card.Alive)) throw new InvalidDataException("Leaked catalog sprite");
        Debug.Log("CATALOG PASS 20 roles 101 bundles 60 sprites");
    }
}
