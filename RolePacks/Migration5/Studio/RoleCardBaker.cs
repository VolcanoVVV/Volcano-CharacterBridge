using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CharacterBridge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Take square portraits of the complete *display* mesh. The four host
// surfaces are in EFT bind space, so their raw vertices are not thumbnails.
internal static class RoleCardBaker
{
    const int Size = 512, Sample = Size * 2;
    const int Layer = 30;

    internal static void Bake(string id, string file, string destination)
    {
        if (Directory.Exists(destination)) throw new IOException("Existing portrait output " + destination);
        var pack = AssetBundle.LoadFromFile(Path.GetFullPath(file));
        if (!pack) throw new InvalidDataException("Missing card source " + file);
        try
        {
            var profile = CharacterAsset.Read(pack, CharacterAsset.Key(id));
            if (profile.id != id) throw new InvalidDataException("Unexpected avatar " + id);
            var prefab = pack.LoadAsset<GameObject>("assets/output/" + id.ToLowerInvariant() + "/avatar.prefab");
            var scene = EditorSceneManager.NewPreviewScene();
            var previous = RenderTexture.active;
            RenderTexture target = null;
            Texture2D sample = null;
            try
            {
                var model = Object.Instantiate(prefab);
                model.SetActive(false);
                SceneManager.MoveGameObjectToScene(model, scene);
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.transform.localScale = Vector3.one;
                foreach (var node in model.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = Layer;
                var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
                skin.enabled = skin.updateWhenOffscreen = true;
                var shader = CharacterAsset.ResolveRenderer(profile, pack, null, skin);
                var bones = skin.bones.ToDictionary(t => t.name, StringComparer.Ordinal);
                Transform Joint(string name) => bones[profile.joints.Single(j => j.driver == "Base Human" + name).source];
                // Relax the bind pose. Keep the shoulders, neck, hair, face and all
                // bone lengths untouched, and leave room to read the sleeves.
                foreach (string side in new[]{"L", "R"})
                {
                    var upper = Joint(side + "Upperarm");
                    var elbow = Joint(side + "Forearm1");
                    var axis = elbow.position - upper.position;
                    var aim = new Vector3(Mathf.Sign(upper.position.x - Joint("Spine3").position.x) * .36f, -1, .045f);
                    upper.rotation = Quaternion.FromToRotation(axis, aim) * upper.rotation;
                }
                model.SetActive(true);
                var head = Joint("Head").position;
                var neck = Joint("Neck").position;
                var hips = Joint("Pelvis").position;
                var shoulder = .5f * (Joint("LUpperarm").position + Joint("RUpperarm").position);
                float ankle = .5f * (Joint("LFoot").position.y + Joint("RFoot").position.y);
                float torso = shoulder.y - hips.y;
                if (!(torso > .1f && hips.y > ankle && head.y > shoulder.y))
                    throw new InvalidDataException("Unexpected portrait landmarks " + id);
                var vertices = new Mesh();
                float crown, soles;
                try
                {
                    skin.BakeMesh(vertices);
                    var heights = vertices.vertices.Select(p => skin.transform.TransformPoint(p).y).OrderBy(y => y).ToArray();
                    crown = heights[(int)((heights.Length - 1) * .9999f)];
                    soles = heights[(int)((heights.Length - 1) * .0001f)];
                }
                finally { Object.DestroyImmediate(vertices); }
                // Limit the influence of floating decorations, not the face scale.
                crown = Mathf.Clamp(crown, head.y + .24f * torso, head.y + 1.30f * torso);
                soles = Mathf.Clamp(soles, ankle - .30f * (hips.y - ankle), ankle);
                var cameraObject = new GameObject("Role portrait");
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.scene = scene;
                camera.cullingMask = 1 << Layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.allowHDR = camera.allowMSAA = false;
                camera.renderingPath = RenderingPath.DeferredShading;
                camera.nearClipPlane = .02f;
                camera.farClipPlane = 20;
                target = new RenderTexture(Sample, Sample, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = target;
                sample = new Texture2D(Sample, Sample, TextureFormat.RGB24, false);
                using var fx = new Portrait(profile, shader);
                fx.Track(skin, null);
                fx.SetPreview(skin, true);
                fx.Configure(profile.art.gain * 1.07f);
                fx.SetShadows(.31f, .56f);
                Directory.CreateDirectory(destination);

                Color32[] Draw(Color clear)
                {
                    camera.backgroundColor = clear;
                    if (!fx.Prepare(camera, 0, 0)) throw new InvalidOperationException("No portrait draw " + id);
                    camera.Render();
                    RenderTexture.active = target;
                    sample.ReadPixels(new Rect(0, 0, Sample, Sample), 0, 0, false);
                    sample.Apply(false, false);
                    RenderTexture.active = previous;
                    return sample.GetPixels32();
                }
                void Shot(string name, Vector3 center, float span, float yaw)
                {
                    var offset = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    const float distance = 4f;
                    camera.transform.position = center + offset * distance;
                    camera.transform.LookAt(center, Vector3.up);
                    camera.fieldOfView = 2f * Mathf.Rad2Deg * Mathf.Atan(span * .5f / distance);
                    // The deferred camera uses its alpha channel internally. Two
                    // mattes recover fractional alpha for translucent hair and fur.
                    var dark = Draw(Color.black);
                    var light = Draw(Color.white);
                    Write(Path.Combine(destination, name + ".png"), dark, light);
                }

                float headSpan = (crown - shoulder.y + torso * .15f) * 1.15f;
                Shot("head", new Vector3(head.x, crown - headSpan * .412f, head.z), headSpan, 0);
                float upperSpan = torso * 1.58f;
                Shot("top", new Vector3(shoulder.x, shoulder.y - torso * .53f, shoulder.z), upperSpan, -10f);
                float lowerSpan = (hips.y - soles) * 1.26f;
                Shot("bottom", new Vector3(hips.x, soles + lowerSpan * .43f, hips.z), lowerSpan, 12f);
                Index(id.ToLowerInvariant(), file, destination);
                Debug.Log($"CARD PASS {id} headSpan={headSpan:F4} torso={torso:F4} neck={neck.y:F4}");
                camera.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = previous;
                EditorSceneManager.ClosePreviewScene(scene);
                if (sample) Object.DestroyImmediate(sample);
                if (target) { target.Release(); Object.DestroyImmediate(target); }
            }
        }
        finally { pack.Unload(true); }
    }

    // SPT's manifest uses the CRC of the raw file. Unity's BuildPipeline CRC
    // is over decompressed contents and cannot identify the installed pack.
    static uint AvatarCrc(string file)
    {
        var table = new uint[256];
        for (uint n = 0; n < table.Length; n++)
        {
            uint v = n;
            for (int bit = 0; bit < 8; bit++)
                v = (v & 1) != 0 ? (v >> 1) ^ 0xedb88320u : v >> 1;
            table[n] = v;
        }
        using var input = File.OpenRead(file);
        var bytes = new byte[65536];
        uint crc = uint.MaxValue;
        int count;
        while ((count = input.Read(bytes, 0, bytes.Length)) > 0)
            for (int i = 0; i < count; i++) crc = table[(byte)(crc ^ bytes[i])] ^ (crc >> 8);
        return ~crc;
    }

    static void Index(string stem, string file, string destination)
    {
        using var hash = SHA256.Create();
        var rows = new List<string> { $"CB1 {stem} {AvatarCrc(file):X8}" };
        foreach (string name in new[] { "head.png", "top.png", "bottom.png" })
        {
            using var source = File.OpenRead(Path.Combine(destination, name));
            rows.Add(BitConverter.ToString(hash.ComputeHash(source)).Replace("-", "") + "  " + name);
        }
        using var index = new FileStream(Path.Combine(destination, "cards.txt"), FileMode.CreateNew, FileAccess.Write);
        byte[] ascii = Encoding.ASCII.GetBytes(string.Join("\n", rows) + "\n");
        index.Write(ascii, 0, ascii.Length);
    }

    static void Write(string file, Color32[] dark, Color32[] light)
    {
        var pixels = new Color32[Size * Size];
        int coverage = 0, detail = 0;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int r = 0, g = 0, b = 0, opacity = 0;
            for (int j = 0; j < 2; ++j)
            for (int i = 0; i < 2; ++i)
            {
                int index = (y * 2 + j) * Sample + x * 2 + i;
                var lo = dark[index];
                var hi = light[index];
                int alpha = Mathf.Clamp(255 - (hi.r - lo.r + hi.g - lo.g + hi.b - lo.b + 1) / 3, 0, 255);
                opacity += alpha;
                r += lo.r; g += lo.g; b += lo.b;
            }
            if (opacity < 8) continue;
            byte Channel(int c) => (byte)Mathf.Clamp((c * 255 + opacity / 2) / opacity, 0, 255);
            if (opacity >= 512) ++coverage;
            if (opacity >= 512 && r + g + b > 144) ++detail;
            pixels[y * Size + x] = new Color32(Channel(r), Channel(g), Channel(b), (byte)((opacity + 2) / 4));
        }
        if (coverage < pixels.Length / 25 || coverage > pixels.Length * .98 || detail < pixels.Length / 100)
            throw new InvalidDataException("Invalid silhouette " + file + " coverage=" + coverage + " detail=" + detail);
        var result = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        try
        {
            result.SetPixels32(pixels);
            result.Apply(false, false);
            var bytes = result.EncodeToPNG();
            using var dst = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            dst.Write(bytes, 0, bytes.Length);
            Debug.Log($"CARD PIXELS {file} coverage={coverage} detail={detail}");
        }
        finally { Object.DestroyImmediate(result); }
    }
}
