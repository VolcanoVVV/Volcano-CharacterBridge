using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using CharacterBridge;
using Diz.Skinning;
using EFT.Visual;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class RolePort
{
    [Serializable] sealed class Inventory
    {
        public Image[] textures;
        public Tag[] overrides;
        public string[] addresses, constant;
        public int materials;
    }
    [Serializable] sealed class Tag { public string material, key, value; }
    [Serializable] sealed class Image
    {
        public string name, sha256;
        public int width, height, format, mips, color, filter, aniso, wrapU, wrapV;
        public float bias;
        public bool readable, streaming;
    }

    static AssetBundle Open(string path)
    {
        var result = AssetBundle.LoadFromFile(Path.GetFullPath(path));
        Check(result, "Cannot read " + path);
        return result;
    }

    static string Hash(byte[] data)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    // Do not use GetPixels, an image encoder or a TextureImporter. These would
    // reinterpret normal maps, discard HDR data and generate different mips.
    static Texture2D MakeTexture(Image info, string folder)
    {
        Check(!string.IsNullOrWhiteSpace(info.name) && info.name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
              info.name != "." && info.name != "..", "Invalid texture name");
        var data = File.ReadAllBytes("../Raw/" + info.sha256 + ".bin");
        Check(Hash(data) == info.sha256, info.name + " cache mismatch");
        var tex = new Texture2D(info.width, info.height, (TextureFormat)info.format, info.mips, info.color == 0);
        tex.name = info.name;
        tex.LoadRawTextureData(data);
        tex.wrapModeU = (TextureWrapMode)info.wrapU;
        tex.wrapModeV = (TextureWrapMode)info.wrapV;
        tex.filterMode = (FilterMode)info.filter;
        tex.anisoLevel = info.aniso;
        tex.mipMapBias = info.bias;
        tex.Apply(false, false);
        Check(tex.mipmapCount == info.mips && tex.GetRawTextureData().Length == data.Length, "Invalid data " + info.name);
        // Retain CPU data through serialization, then let the player release
        // it exactly as before. Apply(false, true) here would discard the input.
        using var serialized = new SerializedObject(tex);
        serialized.FindProperty("m_IsReadable").boolValue = info.readable;
        serialized.FindProperty("m_StreamingMipmaps").boolValue = info.streaming;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(tex, folder + "/" + tex.name + ".asset");
        return tex;
    }

    static Material MakeMaterial(Material old, Shader shader, string folder, int slot, Tag[] overrides,
                                 IReadOnlyDictionary<string, Image> textures, IDictionary<string, Texture2D> loaded)
    {
        Check(old && old.shader, "Missing material " + slot);
        using var before = new SerializedObject(old);
        var queue = before.FindProperty("m_CustomRenderQueue").intValue;
        var mat = new Material(old) { shader = shader, name = old.name, renderQueue = queue };
        // Assigning a shader clears override tags, including TransparentCutout.
        foreach (var tag in overrides)
            if (tag.material == old.name) mat.SetOverrideTag(tag.key, tag.value);
        // Unity also serializes inactive texture slots. Never keep a reference
        // to a texture from the old AssetBundle, even for an inactive property.
        using var so = new SerializedObject(mat);
        var refs = so.FindProperty("m_SavedProperties.m_TexEnvs");
        for (int k = 0; k < refs.arraySize; ++k)
        {
            var field = refs.GetArrayElementAtIndex(k).FindPropertyRelative("second.m_Texture");
            if (!field.objectReferenceValue) continue;
            var tex = (Texture2D)field.objectReferenceValue;
            var info = textures[tex.name];
            Check(tex.width == info.width && tex.height == info.height && tex.mipmapCount == info.mips,
                  "Unexpected source texture " + tex.name);
            if (!loaded.TryGetValue(tex.name, out var local))
            {
                local = MakeTexture(info, folder);
                loaded.Add(tex.name, local);
            }
            field.objectReferenceValue = local;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        Check(mat.shader == shader, "Failed shader transfer " + old.name);
        foreach (var key in old.GetTexturePropertyNames())
        {
            var tex = old.GetTexture(key);
            if (tex) Check(mat.HasProperty(key) && mat.GetTexture(key) == loaded[tex.name],
                           old.name + " missing texture " + key);
        }
        Check(!string.IsNullOrWhiteSpace(old.name) && old.name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0,
              "Invalid material name at slot " + slot);
        var path = folder + "/" + old.name + ".mat";
        Check(!File.Exists(path), "Duplicate material name at slot " + slot + " in " + folder);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // MonoScripts from an opened bundle have bundle-local file IDs, not
    // project GUIDs. Recreate both links on the transient clone using the
    // current SDK's assembly stubs before saving it as a project prefab.
    static void BindHost(GameObject root, SkinnedMeshRenderer sm, string part)
    {
        var paths = File.ReadAllLines("../Author/" + (part == "hands" ? "hand" : "upper") + ".paths");
        var rootPath = part == "hands" ? paths.Single(p => p.EndsWith("RUpperarm", StringComparison.Ordinal)) : paths[0];
        var oldSkin = sm.GetComponent<Skin>();
        var oldLod = root.GetComponent<LoddedSkin>();
        Check(oldSkin && oldLod && root.GetComponentsInChildren<MonoBehaviour>(true).Length == 2 &&
              sm.sharedMesh.bindposes.Length == paths.Length, "Unexpected host layout " + root.name);
        using (var original = new SerializedObject(oldSkin))
        {
            var saved = original.FindProperty("_bonePaths");
            Check(original.FindProperty("_rootBonePath").stringValue == rootPath && saved.arraySize == paths.Length &&
                  Enumerable.Range(0, paths.Length).All(k => saved.GetArrayElementAtIndex(k).stringValue == paths[k]),
                  "Host mapping requires manual review " + root.name);
        }
        Object.DestroyImmediate(oldLod);
        Object.DestroyImmediate(oldSkin);
        var skin = sm.gameObject.AddComponent<Skin>();
        using (var current = new SerializedObject(skin))
        {
            var slots = current.FindProperty("_bonePaths");
            slots.arraySize = paths.Length;
            for (int k = 0; k < paths.Length; ++k) slots.GetArrayElementAtIndex(k).stringValue = paths[k];
            current.FindProperty("_rootBonePath").stringValue = rootPath;
            current.FindProperty("_skinnedMeshRenderer").objectReferenceValue = sm;
            current.ApplyModifiedPropertiesWithoutUndo();
        }
        var lod = root.AddComponent<LoddedSkin>();
        using var group = new SerializedObject(lod);
        var list = group.FindProperty("_lods");
        list.arraySize = 1;
        list.GetArrayElementAtIndex(0).objectReferenceValue = skin;
        group.ApplyModifiedPropertiesWithoutUndo();
    }

    static void UpdateMesh(Entry r, string part, Mesh mesh)
    {
        if (part == "avatar" && r.fixBounds)
        {
            // An appended transparent sleeve was missing only its submesh box.
            // Recompute from the referenced vertices, keeping the authored
            // global bounds, skin, winding, first vertex and index buffer.
            var missing = Enumerable.Range(0, mesh.subMeshCount).Single(k =>
                mesh.GetIndexCount(k) > 0 && mesh.GetSubMesh(k).bounds.size == Vector3.zero);
            var slot = mesh.GetSubMesh(missing);
            var points = mesh.vertices;
            var indices = mesh.GetTriangles(missing);
            var bounds = new Bounds(points[indices[0]], Vector3.zero);
            foreach (var k in indices) bounds.Encapsulate(points[k]);
            slot.bounds = bounds;
            mesh.SetSubMesh(missing, slot, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
            Debug.Log("PORT BOUNDS " + r.id + " slot=" + missing + " indices=" + indices.Length + " " + bounds);
        }
        if (part != "hands" || string.IsNullOrEmpty(r.hands)) return;
        // Call the verified SDK importer itself, without modifying the
        // runtime or requiring the original full host export in the SDK.
        using var input = new BinaryReader(File.OpenRead(r.Raw + "hands.cbh1"));
        Check(mesh.blendShapeCount == 0, "Refusing to replace an authored hand frame");
        var importer = typeof(StarterHost).GetMethod("HandRest",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic, null,
            new[] { typeof(BinaryReader), typeof(Mesh), typeof(Vector3[]), typeof(Vector3[]) }, null);
        Check(importer != null, "SDK hand importer changed");
        importer.Invoke(null, new object[] { input, mesh, mesh.vertices, mesh.normals });
        Check(input.BaseStream.Position == input.BaseStream.Length &&
              mesh.GetBlendShapeIndex("PMX_Rest") == 0 && mesh.blendShapeCount == 1, "Missing rest frame");
        Debug.Log("PORT HAND REST " + r.id + " points=" + mesh.vertexCount);
    }

    static string Prefab(Entry r, string folder, GameObject prefab, Inventory inv, Shader shader, string part)
    {
        var node = Object.Instantiate(prefab);
        try
        {
            node.name = prefab.name;
            var skin = node.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            var meshFolder = folder + "/Geometry";
            Directory.CreateDirectory(meshFolder);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (part == "avatar" && r.route == "Pilot")
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(r.Recipe + "Original/Mesh.asset");
                Check(mesh && mesh.vertexCount == skin.sharedMesh.vertexCount &&
                      mesh.blendShapeCount == skin.sharedMesh.blendShapeCount, "Pilot input changed " + r.id);
                skin.sharedMesh = mesh;
            }
            else
            {
                var mesh = Object.Instantiate(skin.sharedMesh);
                mesh.name = skin.sharedMesh.name;
                UpdateMesh(r, part, mesh);
                AssetDatabase.CreateAsset(mesh, meshFolder + "/" + mesh.name + ".asset");
                skin.sharedMesh = mesh;
            }
            var textures = inv.textures.ToDictionary(t => t.name);
            var loaded = new Dictionary<string, Texture2D>();
            var unique = new Dictionary<Material, Material>();
            var slots = skin.sharedMaterials;
            for (int i = 0; i < slots.Length; ++i)
            {
                var old = slots[i];
                if (!unique.TryGetValue(old, out var mat))
                {
                    mat = MakeMaterial(old, shader, folder, i, inv.overrides, textures, loaded);
                    unique.Add(old, mat);
                }
                slots[i] = mat;
            }
            Check(unique.Count == inv.materials && loaded.Count == inv.textures.Length,
                  folder + " unused textures/materials " + string.Join(", ", textures.Keys.Except(loaded.Keys)));
            skin.sharedMaterials = slots;
            if (part != "avatar") BindHost(node, skin, part);
            string path = folder + "/" + prefab.name + ".prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(node, path, out var ok);
            Check(ok && saved && saved.GetComponentsInChildren<Transform>(true).All(t =>
                GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), "Unable to save " + path);
            return path;
        }
        finally { Object.DestroyImmediate(node); }
    }

    static byte[] Descriptor(Entry r, AssetBundle source, TextAsset json, Inventory inv)
    {
        var old = PackageContract.Parse(json.text, r.id);
        var features = new List<string> { "Portrait", "EmbeddedRenderer", "RoleSettings" };
        if (inv.addresses.Contains("assets/cbperformance.json")) features.Add("PMX");
        var portrait = new Material(CheckedShader(r.Source("Portrait")));
        try
        {
            if (portrait.GetTag("CBRest", false) == "Color32F") features.Add("RestV2");
            if (portrait.GetTag("CBLighting", false) == "3") features.Add("Lighting3");
            Check(CharacterAsset.Read(source, CharacterAsset.Key(r.id)).id == r.id, "Input profile mismatch");
            var current = CBPackageWriter.Merge(r.id, features.ToArray(), old, CBStyleCompiler.Active(r.id)?.style);
            string data = JsonUtility.ToJson(current, true);
            PackageContract.Parse(data, r.id).VerifyFeatures(features);
            return System.Text.Encoding.UTF8.GetBytes(data);
        }
        finally { Object.DestroyImmediate(portrait); }
    }

    [Serializable] sealed class Input { public Slot[] materials; }
    [Serializable] sealed class Slot { public string name; }

    // Authoring changes are deliberately opt-in. All other serialized settings
    // and tracks have to survive byte-for-byte, including unknown properties.
    static void Upgrade(Entry r, string[] addresses, List<string> files)
    {
        string FileFor(string suffix) => files[addresses.Select((v, k) => (v, k))
            .Single(x => x.v.EndsWith(suffix, StringComparison.Ordinal)).k];
        void Save(string suffix, byte[] bytes)
        {
            var file = FileFor(suffix);
            File.WriteAllBytes(file, bytes);
            AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport);
        }

        if (r.grounding != null && r.grounding.sole > 0)
            Save("/characterprofile.json", File.ReadAllBytes(r.Raw + "GroundProfile.json"));
        if (r.splitBlink)
        {
            var data = File.ReadAllBytes(r.Raw + "Blink.bytes");
            var tracks = new Dictionary<string, ClipData>();
            ClipData.Decode(data, tracks, false);
            var blink = tracks.Values.Single();
            Check(blink.name == "Blink" && blink.bone.Length == 0 &&
                  blink.shape.OrderBy(s => s).SequenceEqual(new[] { "L_blink_pose", "R_blink_pose" }) &&
                  blink.weights.All(a => a.First() == 0 && a.Last() < .001f && a.Max() >= 99), r.id + " blink template");
            Save("/characterprofile.json", File.ReadAllBytes(r.Raw + "BlinkProfile.json"));
            Save("/tracks.bytes", data);
        }
        if (!r.inkGuide && string.IsNullOrEmpty(r.veil)) return;
        var skin = AssetDatabase.LoadAssetAtPath<GameObject>(FileFor("/avatar.prefab"))
            .GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
        if (r.inkGuide)
        {
            // The original profile predates the bakedContour declaration.
            // Require unit tangent-space normals and a nonconstant width mask.
            var ink = new List<Vector4>();
            skin.sharedMesh.GetUVs(5, ink);
            Check(skin.sharedMesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord5) == 4 &&
                  ink.Count == skin.sharedMesh.vertexCount && ink.Any(g => g.w == 0) && ink.Any(g => g.w > .1f) &&
                  ink.All(g => Mathf.Abs(g.x*g.x + g.y*g.y + g.z*g.z - 1) < .0001f && g.w >= 0 && g.w <= 1),
                  r.id + " expected baked contour guide in UV5");
            Save("/characterprofile.json", File.ReadAllBytes(r.Raw + "GuideProfile.json"));
        }
        if (string.IsNullOrEmpty(r.veil)) return;
        var names = JsonUtility.FromJson<Input>(File.ReadAllText("../Input/" + r.id + "/source.json"))
            .materials.Select(s => s.name).ToArray();
        var materials = skin.sharedMaterials;
        var setup = VeilSetup.ForModel(r.id, names, materials, true);
        Check(setup != null && setup.enabled, r.id + " missing eye recipe");
        var kinds = setup.Resolve(names);
        if (r.veil == "auto")
        {
            Check(materials.All(m => m.GetFloat("_CBFeatureRole") == 0), r.id + " existing eye mask");
            setup.Apply(names, materials, true, skin.sharedMesh);
        }
        else
        {
            // Keep all authored vectors including the custom brow region.
            Check(r.veil == "authored" && materials.Select(m => m.GetFloat("_CBFeatureRole"))
                .SequenceEqual(kinds.Select(k => (float)k)), r.id + " old eye mask changed");
        }
        var template = File.ReadAllText(r.Raw + "ControlTemplate.json");
        const string token = "\"@SDK_VEIL_CONTROLS@\"";
        var controls = string.Join(",", setup.Controls(kinds).Select(c => JsonUtility.ToJson(c)));
        Check(controls.Length > 0 && template.Contains(token) && template.IndexOf(token, StringComparison.Ordinal) ==
              template.LastIndexOf(token, StringComparison.Ordinal), r.id + " invalid controls");
        Save("/rolesettings.json", System.Text.Encoding.UTF8.GetBytes(template.Replace(token, controls)));
    }

    static AssetBundleBuild ConvertPart(Entry r, string part, string scratch)
    {
        var inv = JsonUtility.FromJson<Inventory>(File.ReadAllText(r.Raw + part + ".json"));
        var folder = scratch + "/" + part;
        Directory.CreateDirectory(folder);
        var source = Open(r.Raw + part + ".bundle");
        try
        {
            Check(inv.addresses.OrderBy(x => x).SequenceEqual(source.GetAllAssetNames().OrderBy(x => x)),
                  r.id + " asset inventory changed");
            var files = new List<string>();
            foreach (var key in inv.addresses)
            {
                if (key == "assets/toon.shader") files.Add(r.Source("Toon"));
                else if (key == "assets/portrait.shader") files.Add(r.Source("Portrait"));
                else if (key.EndsWith(".prefab", StringComparison.Ordinal))
                {
                    var shader = CheckedShader(part == "avatar" ? r.Source("Toon") : r.Host);
                    files.Add(Prefab(r, folder, source.LoadAsset<GameObject>(key), inv, shader, part));
                }
                else
                {
                    var asset = source.LoadAsset<TextAsset>(key);
                    Check(asset && (key.EndsWith(".json") || key.EndsWith(".bytes")), "Unknown address " + key);
                    var dest = folder + "/" + asset.name + Path.GetExtension(key);
                    File.WriteAllBytes(dest, key == PackageContract.Address ? Descriptor(r, source, asset, inv) : asset.bytes);
                    AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceSynchronousImport);
                    files.Add(dest);
                }
            }
            if (part == "avatar") Upgrade(r, inv.addresses, files);
            return new AssetBundleBuild
            {
                assetBundleName = (part == "avatar" ? r.Key : part) + ".bundle",
                assetNames = files.ToArray(),
                addressableNames = inv.addresses
            };
        }
        finally { source.Unload(true); }
    }

    static void BuildOne(Entry r)
    {
        Debug.Log("PORT START " + r.id);
        Prepare(r);
        var scratch = "Assets/Port/" + r.id + "/" + Guid.NewGuid().ToString("N").Substring(0, 8);
        var output = "../Build/RolePort/" + r.id;
        Directory.CreateDirectory(output);
        var builds = Parts.Select(part => ConvertPart(r, part, scratch)).ToArray();
        AssetDatabase.SaveAssets();
        var manifest = CBRenderReceipt.Build(output, builds, BuildAssetBundleOptions.ChunkBasedCompression |
            BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle, out var stages);
        Check(manifest && manifest.GetAllAssetBundles().Length == builds.Length, r.id + " missing bundles");
        foreach (var build in builds)
            Check(manifest.GetAllDependencies(build.assetBundleName).Length == 0, r.id + " external dependency");
        CBRenderReceipt.Write(output, r.id, "characterbridge-render.bundle", Array.Empty<string>(), stages);
        for (int i = 0; i < Parts.Length; ++i)
        {
            var dest = r.PathFor(Parts[i]);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(output + "/" + builds[i].assetBundleName, dest, true);
        }
        foreach (var part in Parts.Skip(1)) CheckHost(r, part);
        File.WriteAllText(output + "/Source.txt", scratch);
        Debug.Log("PORT BUILT " + r.id);
    }

    public static void Build()
    {
        try
        {
            foreach (var r in Selection())
            {
                BuildOne(r);
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
            Debug.Log("PORT BUILD OK");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
