// Installed in the editable Unity 6 project. All bundle addresses are
// explicit. The project needs no 4.1 binaries, external game or asset cache.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CharacterBridge;
using Diz.Skinning;
using EFT.Visual;
using UnityEditor;
using UnityEngine;

public static class PortedRoleBuilder
{
    const string Table = "Assets/Port/Roles.json";
    [Serializable] sealed class Roster { public Entry[] roles = null; }
    [Serializable] sealed class Entry { public string id = ""; public Part[] parts = null; }
    [Serializable] sealed class Part { public string name = "", target = "", host = ""; public Address[] assets = null; }
    [Serializable] sealed class Address { public string key = "", file = ""; }

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static Entry[] Entries()
    {
        var roles = JsonUtility.FromJson<Roster>(File.ReadAllText(Table)).roles;
        Require(roles?.Length == 20 && roles.Select(r => r.id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == roles.Length,
                "Invalid role table");
        foreach (var role in roles)
            Require(Regex.IsMatch(role.id, @"\A[A-Za-z][A-Za-z0-9]{1,29}\z") &&
                    role.parts.Select(t => t.name).OrderBy(s => s).SequenceEqual(new[]{"avatar","bottom","hands","head","top"}),
                    "Unexpected role " + role.id);
        return roles;
    }

    static void CheckShader(Shader shader, string expected)
    {
        Require(shader && shader.name == expected && shader.isSupported && !ShaderUtil.ShaderHasError(shader),
                "Missing or invalid shader " + expected);
    }

    static void CheckPrefab(string id, Part part, GameObject prefab)
    {
        var name = id + "/" + part.name;
        foreach (var child in prefab.GetComponentsInChildren<Transform>(true))
            Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject) == 0,
                    name + " missing script on " + child.name);
        var skin = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
        var mesh = skin.sharedMesh;
        Require(mesh && mesh.vertexCount > 0 && skin.sharedMaterials.Length == mesh.subMeshCount, name + " mesh slots");
        string shader = part.name == "avatar" ? "CharacterBridge/Role/" + id + "/Toon" : part.host;
        foreach (var material in skin.sharedMaterials)
        {
            Require(material, name + " missing material");
            CheckShader(material.shader, shader);
            using var obj = new SerializedObject(material);
            var maps = obj.FindProperty("m_SavedProperties.m_TexEnvs");
            for (int n = 0; n < maps.arraySize; n++)
            {
                var texture = maps.GetArrayElementAtIndex(n).FindPropertyRelative("second.m_Texture");
                Require(texture.objectReferenceValue || texture.objectReferenceEntityIdValue.Equals(default(EntityId)),
                        name + " missing texture " + material.name);
            }
        }
        if (part.name == "avatar")
        {
            Require(skin.bones.Length == mesh.bindposes.Length && skin.bones.All(b => b), name + " bone references");
            return;
        }
        using var data = new SerializedObject(skin.GetComponent<Skin>());
        using var lod = new SerializedObject(prefab.GetComponent<LoddedSkin>());
        Require(lod.FindProperty("_lods").arraySize == 1 &&
                lod.FindProperty("_lods").GetArrayElementAtIndex(0).objectReferenceValue == skin.GetComponent<Skin>() &&
                data.FindProperty("_skinnedMeshRenderer").objectReferenceValue == skin, name + " host binding");
        var paths = File.ReadAllLines("../Author/" + (part.name == "hands" ? "hand" : "upper") + ".paths");
        var bones = data.FindProperty("_bonePaths");
        Require(bones.arraySize == paths.Length && mesh.bindposes.Length == paths.Length &&
                paths.Select((p, n) => p == bones.GetArrayElementAtIndex(n).stringValue).All(x => x),
                name + " changed bone order");
    }

    static AssetBundleBuild BuildMap(string id, Part part)
    {
        var stem = id.ToLowerInvariant();
        var target = part.name == "avatar" ? "characterbridge/" + stem : "volcano_" + stem + "/" + part.name;
        Require(part.target == "bundles/" + target + ".bundle" &&
                part.assets.Select(p => p.key).Distinct().Count() == part.assets.Length, id + " bundle address");
        foreach (var address in part.assets)
        {
            var path = address.file;
            Require(path.StartsWith("Assets/", StringComparison.Ordinal) && !path.Contains("..") &&
                    address.key.StartsWith("assets/", StringComparison.Ordinal) && !address.key.Contains(".."),
                    "Invalid address " + path);
            var obj = AssetDatabase.LoadMainAssetAtPath(path);
            Require(obj, id + " missing " + path);
            if (obj is Shader shader)
                CheckShader(shader, "CharacterBridge/Role/" + id + "/" +
                    (address.key == "assets/toon.shader" ? "Toon" : "Portrait"));
            else if (obj is GameObject prefab) CheckPrefab(id, part, prefab);
            else Require(obj is TextAsset, id + " unexpected type " + path);
        }
        Require(part.assets.Count(a => a.key.EndsWith(".prefab", StringComparison.Ordinal)) == 1, "Prefab " + id);
        if (part.name == "avatar")
            foreach (var key in new[] { "assets/toon.shader", "assets/portrait.shader", "assets/characterbridge.json" })
                Require(part.assets.Any(a => a.key == key), id + " missing address " + key);
        return new AssetBundleBuild {
            assetBundleName = RoleHostCatalog.BuildName(id, part.name),
            assetNames = part.assets.Select(s => s.file).ToArray(),
            addressableNames = part.assets.Select(s => s.key).ToArray()
        };
    }

    static void Generate(Entry role, string output)
    {
        var id = role.id;
        var builds = role.parts.Select(part => BuildMap(id, part)).ToArray();
        if (output == null)
        {
            Debug.Log("PROJECT VERIFIED " + id);
            return;
        }
        var temp = output + "/Bundles/" + id;
        var dest = output + "/Roles/" + id;
        Directory.CreateDirectory(temp);
        var manifest = CBRenderReceipt.Build(temp, builds, BuildAssetBundleOptions.ChunkBasedCompression |
            BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle, out var stages);
        Require(manifest && manifest.GetAllAssetBundles().Length == builds.Length, id + " build incomplete");
        var metadata = "../PortTemplates/" + id + "/";
        foreach (var item in Directory.GetFiles(metadata, "*", SearchOption.AllDirectories))
        {
            var rel = item.Substring(metadata.Length).Replace('\\', '/');
            Require(!rel.Contains("..") && !rel.Contains(":") && !rel.StartsWith("/") &&
                ((rel.StartsWith("db/") && rel.EndsWith(".json")) || rel == "CharacterBridge.Server.json" ||
                rel == "bundles.json" || rel.EndsWith(".txt") ||
                rel == "bundles/characterbridge/actions/" + id.ToLowerInvariant() + ".bundle"), id + " unknown template " + rel);
            var copy = dest + "/" + rel;
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(item, copy);
        }
        for (int n = 0; n < builds.Length; n++)
        {
            string file = builds[n].assetBundleName;
            Require(manifest.GetAllDependencies(file).Length == 0, id + " unexpected bundle dependency");
            var copy = dest + "/" + role.parts[n].target;
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(temp + "/" + file, copy);
        }
        CBRenderReceipt.Write(temp, id, "characterbridge-render.bundle", Array.Empty<string>(), stages);
        string stem = id.ToLowerInvariant();
        RoleCardBaker.Bake(id, dest + "/bundles/characterbridge/" + stem + ".bundle",
                           output + "/Portraits/volcano_" + stem);
        Debug.Log("PROJECT REBUILT " + id);
    }

    [MenuItem("CharacterBridge/5.0 角色/检查全部角色")]
    public static void Verify()
    {
        foreach (var entry in Entries()) Generate(entry, null);
        Debug.Log("PORT PROJECT PASS 20");
    }

    [MenuItem("CharacterBridge/5.0 角色/构建选中角色")]
    public static void BuildSelected()
    {
        var selection = AssetDatabase.GetAssetPath(Selection.activeObject).Split('/');
        if (selection.Length < 3 || selection[0] != "Assets" || selection[1] != "Port")
            throw new InvalidOperationException("请先在 Assets/Port 下选中角色目录或该角色的资产。");
        GenerateAll(Entries().Where(e => e.id == selection[2]).ToArray());
    }

    [MenuItem("CharacterBridge/5.0 角色/构建全部角色")]
    public static void BuildAll() => GenerateAll(Entries());

    static void GenerateAll(Entry[] entries)
    {
        Require(entries.Length > 0 && !EditorApplication.isPlayingOrWillChangePlaymode &&
                !EditorApplication.isCompiling, "Invalid selection or editor state");
        AssetDatabase.SaveAssets();
        var output = "../Build/Ported-" + Guid.NewGuid().ToString("N").Substring(0,12);
        foreach (var entry in entries)
        {
            Generate(entry, output);
            EditorUtility.UnloadUnusedAssetsImmediate();
        }
        RoleHostCatalog.CheckTogether(entries.Select(e => e.id), id => output + "/Roles/" + id + "/bundles");
        Debug.Log("PORT PROJECT OUTPUT " + Path.GetFullPath(output + "/Roles"));
        Debug.Log("PORT PROJECT BUILD PASS " + entries.Length);
    }
}
