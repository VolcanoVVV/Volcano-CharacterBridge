using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using Diz.Skinning;
using EFT.Visual;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class RolePort
{
    // Check the actual serialized EFT references, then exercise the same bind
    // paths and a moving joint. A visible avatar alone does not prove a host.
    static void CheckHost(Entry r, string part)
    {
        string label = r.id + "/" + part;
        var bundle = Open(r.PathFor(part));
        var rig = new GameObject(label);
        GameObject root = null;
        var baked = new Mesh();
        try
        {
            root = Object.Instantiate(bundle.LoadAllAssets<GameObject>().Single());
            var sm = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            var skin = sm.GetComponent<Skin>();
            using var data = new SerializedObject(skin);
            using var lod = new SerializedObject(root.GetComponent<LoddedSkin>());
            var list = lod.FindProperty("_lods");
            Check(list.arraySize == 1 && list.GetArrayElementAtIndex(0).objectReferenceValue == skin &&
                  data.FindProperty("_skinnedMeshRenderer").objectReferenceValue == sm, label + " skin reference");
            var prefix = "../Author/" + (part == "hands" ? "hand" : "upper");
            var paths = File.ReadAllLines(prefix + ".paths");
            var frames = JsonUtility.FromJson<StarterHost.Host>(File.ReadAllText(prefix + ".json")).bones;
            var declared = data.FindProperty("_bonePaths");
            Check(declared.arraySize == paths.Length && sm.sharedMesh.bindposes.Length == paths.Length &&
                  frames.Length == paths.Length, label + " bone count");
            var bones = frames.Select((f, index) =>
            {
                Check(paths[index] == declared.GetArrayElementAtIndex(index).stringValue &&
                      paths[index].Split('/').Last() == f.name, label + " path at " + index);
                var bone = new GameObject(f.name).transform;
                bone.SetParent(rig.transform, false);
                bone.SetPositionAndRotation(f.position, f.rotation);
                return bone;
            }).ToArray();
            var host = CheckedShader(r.Host);
            var inventory = JsonUtility.FromJson<Inventory>(File.ReadAllText(r.Raw + part + ".json"));
            Check(sm.sharedMaterials.All(m => m && m.shader && m.shader.name == host.name &&
                  m.shader.isSupported && m.HasProperty("_MainTex") &&
                  (m.GetTexture("_MainTex") ? !inventory.constant.Contains(m.name) :
                   inventory.constant.Contains(m.name) && m.HasProperty("_Color"))), label + " material");
            sm.bones = bones;
            var anchor = Array.IndexOf(paths, data.FindProperty("_rootBonePath").stringValue);
            Check(anchor >= 0, label + " invalid root");
            sm.rootBone = bones[anchor];
            sm.BakeMesh(baked);
            var source = baked.vertices;
            var error = source.Zip(sm.sharedMesh.vertices, (a,b) => (a-b).magnitude).Max();
            var joint = part == "bottom" ? "LCalf" : part == "head" ? "Head" : "LUpperarm";
            var pivot = bones.Single(b => b.name == "Base Human" + joint);
            var path = paths[Array.IndexOf(bones, pivot)] + "/";
            for (int j = 0; j < paths.Length; ++j)
                if (paths[j].StartsWith(path, StringComparison.Ordinal)) bones[j].SetParent(pivot, true);
            pivot.Rotate(0, 0, 30, Space.World);
            sm.BakeMesh(baked);
            int moved = source.Zip(baked.vertices, (a,b) => (a-b).sqrMagnitude).Count(d => d > 1e-7f);
            Check(error < .0001f && moved > 0, label + " rest or deformation error=" + error + " moved=" + moved);
            Debug.Log("PORT HOST PASS " + label + " shader=" + host.name + " bones=" + paths.Length +
                      " restError=" + error + " moved=" + moved);
        }
        finally
        {
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(rig);
            bundle.Unload(true);
        }
    }

    static void VerifyOne(Entry r)
    {
        if (r.route == "Pilot")
        {
            // Reissue the receipt for the retained display in a fresh editor,
            // separately from the newly compiled comparison package.
            var candidate = "../Build/RolePort/" + r.id + "/compiler.json";
            if (!File.Exists(candidate)) File.Copy("../Build/RenderReports/" + r.id + ".json", candidate);
            CBRenderReceipt.Write(r.Root + "characterbridge", r.id, "characterbridge-render.bundle",
                                  Array.Empty<string>(), Array.Empty<CBRenderReceipt.Stage>());
        }
        var bundle = Open(r.PathFor("avatar"));
        try
        {
            var p = CharacterAsset.Read(bundle, CharacterAsset.Key(r.id));
            Check(p.id == r.id && p.joints.Length == 52 && p.package.sdkVersion == BridgeRelease.Version,
                  "Unexpected runtime contract " + r.id);
            var prefab = bundle.LoadAllAssets<GameObject>().Single();
            var skin = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            var portrait = CharacterAsset.ResolveRenderer(p, bundle, null, skin);
            Check(portrait.name == CheckedShader(r.Source("Portrait")).name &&
                  skin.sharedMaterials.All(m => m.shader.name == "CharacterBridge/Role/" + r.id + "/Toon"),
                  "Unexpected renderer " + r.id);
            Debug.Log("PORT CONTRACT PASS " + r.id + " joints=" + p.joints.Length + " slots=" + skin.sharedMaterials.Length);
        }
        finally { bundle.Unload(true); }
        foreach (var part in Parts.Skip(1)) CheckHost(r, part);

        // Starter writes fixed names. Preserve only images written by this run.
        var existing = Directory.GetFiles("../Build", "*.png").ToDictionary(p => p, File.GetLastWriteTimeUtc);
        Starter.ValidateRole(r.id);
        var folder = "../Proof/" + r.id;
        Directory.CreateDirectory(folder);
        foreach (var file in Directory.GetFiles("../Build", "*.png"))
            if (!existing.TryGetValue(file, out var time) || time != File.GetLastWriteTimeUtc(file))
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), true);
        foreach (var kind in new[] { "Toon", "Portrait" })
        {
            var file = "../Build/" + kind + ".png";
            Check(File.Exists(file) && (!existing.TryGetValue(file, out var time) || time != File.GetLastWriteTimeUtc(file)),
                  r.id + " missing " + kind + " readback");
        }
        Debug.Log("PORT VERIFIED " + r.id);
    }

    public static void Verify()
    {
        try
        {
            var roles = Selection();
            RoleHostCatalog.CheckTogether(roles.Select(r => r.id),
                id => "../ServerStage/SPT_Runtime/user/mods/Volcano-" + id + "/bundles");
            foreach (var role in roles)
            {
                Debug.Log("PORT VERIFYING " + role.id);
                VerifyOne(role);
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
            Debug.Log("PORT VERIFY OK");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}
