using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Optical regression on the two SDK pilots. Isolated batch project only.
// A = pre-3.1, B = unified, C = unified + deferred. A is replayed after
// C on the same subject and camera to catch stale commands and uniforms.
public static partial class RenderBudgetTests {
    enum LightCase { Dark, Red, Overhead, Front, Rear, Studio, Blink, Dazed, Side, Shade }

    public static void LightPortraits() {
        Require(Application.isBatchMode, "batch only");
        string folder = Path.GetFullPath("../Build/LightPortraits");
        Directory.CreateDirectory(folder);
        using var resources = new PortraitResources(part => AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-" + part.ToLowerInvariant() + ".bundle")));
        resources.LoadEyes(error => throw new InvalidOperationException(error));
        resources.Activate();
        var style = new PortraitStyle();
        style.rig.transition = 0;
        style.Apply(resources.Contour, 1);
        var shared = AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam = new GameObject("Light portraits").AddComponent<Camera>();
        var sun = new GameObject("Sun").AddComponent<Light>();
        var point = new GameObject("Local").AddComponent<Light>();
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(480, 540, 24, RenderTextureFormat.ARGBHalf);
        var read = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try {
            foreach (var other in Object.FindObjectsByType<Light>()) other.enabled = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.color = new Color(1, .89f, .76f);
            point.type = LightType.Point;
            point.range = 4;
            Portrait.SetSunZenith(-1);
            cam.enabled = false;
            cam.targetTexture = target;
            cam.renderingPath = RenderingPath.DeferredShading;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.allowHDR = true;
            cam.allowMSAA = false;
            cam.fieldOfView = 25;
            cam.nearClipPlane = .02f;
            cam.cullingMask = 1 << 22;
            foreach (string id in new[]{"Perlica", "Daniya"}) {
                Color32[] overhead = null;
                foreach (LightCase scene in Enum.GetValues(typeof(LightCase))) {
                    using var actor = new Subject(id, shared, style);
                    actor.fx.SetPreview(actor.skin, false);
                    actor.fx.SetPerformanceLight(actor.skin, scene == LightCase.Studio);
                    actor.fx.SetExpressionPaint(actor.skin, scene == LightCase.Shade ? 1 : 0, scene == LightCase.Dazed ? 1 : 0, 0);
                    var skin = actor.skin;
                    var gaze = actor.profile.art.role.gaze;
                    var bones = skin.bones;
                    Transform Find(params string[] options) => bones.FirstOrDefault(b => b && options.Contains(b.name));
                    var head = Find(gaze?.head, "head", "Head", "頭");
                    var left = Find(gaze?.left, "eye_l", "L_eye", "LeftEye", "左目");
                    var right = Find(gaze?.right, "eye_r", "R_eye", "RightEye", "右目");
                    Require(head && left && right, "missing pilot anchors " + id);
                    if (scene == LightCase.Side) head.rotation = Quaternion.AngleAxis(47, skin.transform.up) * head.rotation;
                    if (scene == LightCase.Blink) {
                        int count = 0;
                        var mesh = skin.sharedMesh;
                        for (int i = 0; i < mesh.blendShapeCount; i++) {
                            var name = mesh.GetBlendShapeName(i).ToLowerInvariant();
                            if (!name.Contains("blink") && name != "まばたき") continue;
                            skin.SetBlendShapeWeight(i, 100);
                            count++;
                        }
                        Require(count > 0, "missing blink " + id);
                        actor.UpdateLids();
                    }
                    float height = skin.sharedMesh.bounds.size.y * skin.transform.lossyScale.y;
                    var center = (left.position + right.position) * .5f - Vector3.up * (.02f * height);
                    cam.transform.position = center + skin.transform.forward * (.10f * height / Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad));
                    cam.transform.LookAt(center);
                    sun.enabled = scene == LightCase.Front || scene == LightCase.Rear;
                    sun.transform.forward = new Vector3(.27f, -.46f, scene == LightCase.Front ? -1 : 1);
                    RenderSettings.sun = sun.enabled ? sun : null;
                    RenderSettings.ambientLight = sun.enabled ? new Color(.24f,.28f,.36f) : Color.black;
                    point.enabled = !sun.enabled && scene != LightCase.Studio && scene != LightCase.Dark;
                    point.intensity = scene == LightCase.Side ? 8 : 2.5f;
                    point.color = scene == LightCase.Red || scene == LightCase.Side ? Color.red : Color.white;
                    point.transform.position = center + skin.transform.forward * .70f + Vector3.up * (scene == LightCase.Red ? -.78f : .78f) + Vector3.right * .32f;
                    ActorShadows.ResetLights();
                    var current = CaptureLightSet(actor.fx, cam, target, read, scene, folder, id);
                    if (scene == LightCase.Overhead) overhead = current;
                    if (scene == LightCase.Blink || scene == LightCase.Dazed || scene == LightCase.Shade) {
                        // Same light, pose and crop. A missing eye bundle can
                        // otherwise turn every expression into a neutral face.
                        int changed = 0;
                        for (int y = 250; y < 375; y++)
                            for (int x = 98; x < 365; x++) {
                                int k = y * read.width + x;
                                if (PixelDelta(overhead[k], current[k]) > 3) changed++;
                            }
                        Debug.Log($"LIGHT EFFECT {id}-{scene} changed={changed}");
                        Require(changed > 100, "expression did not render " + id + scene);
                    }
                    actor.fx.Detach(cam);
                    Require(cam.commandBufferCount == 0, "light portrait commands retained");
                }
            }
            Debug.Log("LIGHT PORTRAITS PASS");
        } finally {
            cam.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            foreach (var item in new Object[]{cam.gameObject, sun.gameObject, point.gameObject, read}) Object.DestroyImmediate(item);
            shared.Unload(true);
            Portrait.SetLighting(null);
        }
    }

    static int PixelDelta(Color32 x, Color32 y) => Math.Max(Math.Abs(x.r-y.r), Math.Max(Math.Abs(x.g-y.g), Math.Abs(x.b-y.b)));
    static Color32[] CaptureLightSet(Portrait fx, Camera cam, RenderTexture target, Texture2D read, LightCase scene, string folder, string id) {
        string name = id + "-" + scene;
        bool studio = scene == LightCase.Studio;
        Color32[] Capture(char mode) {
            bool native = mode == 'C';
            bool unified = mode == 'B' || native;
            var group = new Portrait.Batch { Primary = true, UnifiedOverride = unified,
                DeferredOverride = native, VerifyIncident = native, CheckRound = 1 };
            Require(fx.PreparePlayer(cam, group, Portrait.Vision.Visible), "portrait unavailable " + name);
            Require((fx.LastUnified > 0) == (!studio && unified), "wrong receiver " + name + mode);
            Require((fx.LastIncidentPixels > 0) == (!studio && native), "wrong tile " + name + mode);
            cam.Render();
            if (native && !studio) {
                AsyncGPUReadback.WaitAllRequests();
                group.Reset();
                group.VerifyIncident = false;
                Require(fx.PreparePlayer(cam, group, Portrait.Vision.Visible), "incident check " + name);
                if (scene == LightCase.Overhead) Require(fx.LastIncidentCheck > 0, "no direct light " + name);
                if (scene == LightCase.Dark) Require(fx.LastIncidentCheck == 0, "false direct light " + name);
            }
            RenderTexture.active = target;
            read.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            read.Apply();
            if (mode != 'R') File.WriteAllBytes(Path.Combine(folder, name + "-" + mode + ".png"), read.EncodeToPNG());
            return read.GetPixels32();
        }
        var a = Capture('A');
        var b = Capture('B');
        var c = Capture('C');
        int hits = fx.LastIncidentCheck;
        var restored = Capture('R');
        int blueA = 0, blueB = 0, changed = 0, measured = 0, drift = 0;
        for (int i = 0; i < a.Length; i++) {
            drift = Math.Max(drift, PixelDelta(a[i], restored[i]));
            if (PixelDelta(a[i], b[i]) > 2) changed++;
            if (PixelDelta(b[i], c[i]) > 2) measured++;
            int x = i % read.width, y = i / read.width;
            if (x <= 98 || x >= 365 || y <= 250 || y >= 375) continue;
            if (a[i].b > 85) blueA++;
            if (b[i].b > 85) blueB++;
        }
        Debug.Log($"LIGHT PORTRAIT {name} changed={changed} native={measured} brightBlue={blueA}/{blueB} hits={hits} restore={drift}");
        Require(drift == 0, "restore drift " + name);
        if (studio) Require(a.SequenceEqual(b) && a.SequenceEqual(c), "studio changed " + name);
        if (scene == LightCase.Dark) Require(b.SequenceEqual(c), "unlit native changed " + name);
        if (scene == LightCase.Overhead) Require(changed > 1000 && measured > 1000 && blueB > 500, "missing response " + name);
        if (scene == LightCase.Red || scene == LightCase.Dark) Require(blueB < 100, "unlit eye leak " + name);
        return b;
    }
}
