// Imported into the disposable Unity 6 editor project only. Never a client plug-in.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class RolePort
{
    [Serializable] sealed class Roster { public Entry[] items; }
    [Serializable] sealed class Grounding { public float root, sole; }
    [Serializable] sealed class Entry
    {
        public string id, route, game, veil, hands, composite;
        public bool dawn, coat, splitBlink, inkGuide, fixBounds;
        public Grounding grounding;
        public string Key => id.ToLowerInvariant();
        public string Recipe => "Assets/Recipes/" + id + "/";
        public string Raw => "../Raw/" + id + "/";
        public string Root => "../ServerStage/SPT_Runtime/user/mods/Volcano-" + id + "/bundles/";
        public string PathFor(string part) => Root + (part == "avatar"
            ? "characterbridge/" + Key : "volcano_" + Key + "/" + part) + ".bundle";
        public string Host => dawn ? Recipe + "Dawn.shader" : "Assets/Host.shader";
        public string Source(string pass) => route switch
        {
            "Style" => CBStyleCompiler.ShaderPath(id, pass),
            "Zenless" => Z30Compiler.PathFor(id, pass),
            _ => Recipe + "Private/" + pass + ".shader"
        };
    }

    static readonly string[] Passes = { "Toon", "Portrait" };
    static readonly string[] Parts = { "avatar", "top", "bottom", "head", "hands" };

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static Entry[] Selection()
    {
        var all = JsonUtility.FromJson<Roster>(File.ReadAllText("../roster.json")).items;
        var filter = Environment.GetEnvironmentVariable("CB_PORT_IDS");
        if (string.IsNullOrEmpty(filter)) return all;
        var ids = filter.Split(',');
        var subset = all.Where(e => ids.Contains(e.id)).ToArray();
        Check(subset.Length == ids.Length && ids.Length > 0, "Invalid selection " + filter);
        return subset;
    }

    static Shader CheckedShader(string file)
    {
        var s = AssetDatabase.LoadAssetAtPath<Shader>(file);
        if (!s || !s.isSupported || ShaderUtil.ShaderHasError(s))
            throw new InvalidDataException(file + " " + (s ? string.Join("\n",
                ShaderUtil.GetShaderMessages(s).Select(x => x.file + ":" + x.line + " " + x.message)) : "missing"));
        return s;
    }

    // This effect belongs only in the author's fork of the generated passes.
    // Any shared module change must be reviewed before using the hook again.
    static void ApplyCoating(Entry r)
    {
        var code = File.ReadAllText(r.Recipe + "StormSleeve.hlsl");
        foreach (var pass in Passes)
        {
            var path = r.Source(pass);
            var shader = File.ReadAllText(path);
            var portrait = pass == "Portrait";
            var include = Regex.Match(shader, @"Assets/CBGenerated/Modules/[^""]+/PortraitSurface.cginc").Value;
            var surface = portrait ? File.ReadAllText(include) : shader;
            var hook = "else palette=CBSubstrate(palette,i,n,view," + (portrait ? "occlusion" : "0") + ",opacity);";
            Check(surface.IndexOf(hook, StringComparison.Ordinal) >= 0 &&
                  surface.IndexOf(hook, StringComparison.Ordinal) == surface.LastIndexOf(hook, StringComparison.Ordinal),
                  r.id + " substrate hook changed");
            surface = surface.Replace(hook, hook + "\n" + code + "\n");
            if (portrait)
            {
                var unique = Path.GetDirectoryName(path).Replace('\\', '/') + "/LocalCoat.cginc";
                File.WriteAllText(unique, surface);
                surface = shader.Replace(include, unique);
            }
            File.WriteAllText(path, surface);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }

    static void Prepare(Entry r)
    {
        switch (r.route)
        {
            case "Style":
                var active = CBStyleCompiler.Active(r.id);
                Check(active && CBGameShader.Key(active.style) == r.game, r.id + " incorrect generation or recipe");
                CBStyleCompiler.Prepare(r.id);
                if (r.coat) ApplyCoating(r);
                break;
            case "Zenless":
                Check(Z30Compiler.FaceEnabled(r.id), "Missing Zenless 4.0 recipe");
                Z30Compiler.Prepare(r.id);
                break;
            case "Preset":
                var look = CBGameShader.Set(CBStyleProfile.Presets.Single(x => x.name == "混合光照/鸣潮"),
                                           CBGameShader.Generation.Second);
                look.sceneLight = true;
                look.faceShadow2 = true;
                look.faceContrast = .205f;
                look.faceSoftness = .027f;
                Directory.CreateDirectory(r.Recipe + "Private");
                foreach (var pass in Passes)
                    File.WriteAllText(r.Source(pass), CBStyleCompiler.ShaderSource(pass,
                        "CharacterBridge/Role/" + r.id + "/", false, look));
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                break;
            case "Private":
            case "Pilot":
                break;
            default: throw new InvalidDataException("Unknown shader route for " + r.id);
        }
        foreach (var name in Passes)
        {
            var shader = CheckedShader(r.Source(name));
            Check(shader.name == "CharacterBridge/Role/" + r.id + "/" + name, "Shader name " + shader.name);
            var mat = new Material(shader);
            try
            {
                string game = mat.GetTag("CBGameShader", false, "");
                Check(game == r.game || (r.route == "Pilot" && r.game == "WutheringWaves" &&
                      game == "" && mat.HasProperty("_CBWaveTone")), r.id + " " + name + " style " + game);
                Check(mat.passCount > 0, "No shader passes " + shader.name);
                if (name == "Portrait" && !string.IsNullOrEmpty(r.composite))
                    Check(mat.GetTag("CBComposite", false, "") == r.composite &&
                          mat.FindPass("CompositePortrait") == 1, r.id + " resolve contract");
                Debug.Log("PORT PASS " + shader.name + " passes=" + mat.passCount + " game=" + game +
                          " lighting=" + mat.GetTag("CBLighting", false, "-"));
            }
            finally { Object.DestroyImmediate(mat); }
        }
        var host = CheckedShader(r.Host);
        Check(host.name == (r.dawn ? "Volcano/" + r.id + "Dawn" : "CharacterBridge/Host"), "Unexpected " + host.name);
        Debug.Log("PORT SHADERS " + r.id + " host=" + host.name);
    }

    public static void Shaders()
    {
        foreach (var role in Selection()) Prepare(role);
        Debug.Log("PORT SHADERS OK");
    }
}
