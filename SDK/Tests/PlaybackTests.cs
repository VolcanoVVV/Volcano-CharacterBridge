using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;

internal static class PlaybackTests {
    static void Require(bool ok, string error) {
        if (!ok) throw new InvalidDataException("Playback: " + error);
    }

    static Library TravelBook(AssetBundle book, string travel, string existing) {
        var baseline = Library.Read(book);
        var result = Library.Read(book, travel);
        var fallback = Library.Read(book, existing, travel);
        Require(result.restoredTravel > 0 && result.restoredTravel == fallback.restoredTravel, "missing matching travel");
        foreach (var item in result.items) {
            var prior = baseline.items.Single(m => m.clip == item.clip);
            var alternate = fallback.items.Single(m => m.clip == item.clip);
            Require(item.signature == prior.signature && item.Seconds == prior.Seconds &&
                item.data.period == prior.data.period, "travel changed identity or timing");
            if (item.data.travel == null) continue;
            Require(item.data.travel.SequenceEqual(alternate.data.travel), "per-file fallback");
            if (prior.data.travel != null) {
                Require(item.data.travel.Select(v => v.y).SequenceEqual(prior.data.travel.Select(v => v.y)), "lost height");
                if (prior.data.travel.Any(v => v.x != 0 || v.z != 0))
                    Require(item.data.travel.SequenceEqual(prior.data.travel), "replaced authored travel");
            }
        }
        return result;
    }

    static void CheckTravel(Rig rig, OverviewMotion animation, Emote[] moves, Library library) {
        var anchor = rig.Anchor.position;
        var root = rig.Skin.bones.Single(b => b.name == rig.P.root);
        int count = 0;
        foreach (var item in library.items) {
            var data = item.data;
            if (data.travel == null || !data.travel.Any(v => v.x != 0 || v.z != 0)) continue;
            var move = moves.Single(m => m.clip == item.clip && m.signature == item.signature);
            var plan = data.plan as DancePlan;
            float min = 0, max = 0, error = 0;
            foreach (float heading in new[] { 0f, 90f }) {
                var turn = Quaternion.AngleAxis(heading, Vector3.up);
                for (int frame = 0; frame <= data.frames; ++frame) {
                    double cycle = 1 + (double)frame / data.frames;
                    float elapsed = (float)(plan != null ? plan.lead + plan.period * cycle : data.duration * cycle);
                    float phase = plan != null ? (float)plan.Motion(elapsed) : elapsed % data.duration;
                    float f = Mathf.Clamp01(phase / data.duration) * (data.frames - 1);
                    int i = Math.Min((int)f, data.frames - 2);
                    var expected = Vector3.Lerp(data.travel[i], data.travel[i+1], f-i) * rig.VisualScale;
                    rig.UpdatePose();
                    animation.Animate(1f/60, false, false, move.id, elapsed, heading, 0, true);
                    var actual = Quaternion.Inverse(turn) * (root.position - rig.RootTarget);
                    error = Mathf.Max(error, Vector3.ProjectOnPlane(actual - expected, Vector3.up).magnitude);
                    min = Mathf.Min(min, actual.x);
                    max = Mathf.Max(max, actual.x);
                    Require(rig.Anchor.position == anchor, "moved host");
                }
            }
            Require(error < .0001f, $"travel {item.clip} error={error}");
            for (int i = 0; i < 15; ++i) {
                rig.UpdatePose();
                animation.Animate(1f/60, false, false, 0, 0, null, 0, false);
            }
            Require((root.position - rig.RootTarget).magnitude < .0001f && rig.Anchor.position == anchor, "travel reset");
            Debug.Log($"TRAVEL CLIP {rig.P.id} {item.clip} x={min:F4}..{max:F4} error={error*1000:F4}mm");
            count++;
        }
        Require(count >= library.restoredTravel, "missing visual motion");
        Debug.Log($"TRAVEL PASS {rig.P.id} tracks={count} restored={library.restoredTravel}");
    }

    static void CheckModules() {
        const string prefix = "characterbridge/actions/";
        var p = new Profile { id = "Fixture", joints = new[] { new CharacterBridge.Joint { source = "joint" } } };
        KeyValuePair<string, Library> Book(string slug, string clip = "Same", string role = "*", int id = 10) {
            var e = new Emote { id = id, clip = clip, name = slug, signature = 0x8fedcba9,
                data = new ClipData { bone = new[] { "joint" }, shape = Array.Empty<string>(), emoteId = id } };
            string key = prefix + slug + ".bundle";
            var lib = new Library { profile = role, items = new[] { e } };
            lib.CheckModule(key);
            return new KeyValuePair<string, Library>(key, lib);
        }
        Emote[] Merge(params KeyValuePair<string, Library>[] entries) =>
            Library.Merge(p, null, new Dictionary<string, ClipData>(), Array.Empty<Emote>(), entries, _ => {});
        var a = Book("dance-z-010");
        var b = Book("dance-a-010");
        var both = Merge(a, b);
        Require(both.Length == 2 && both[0].id == 10 && both[0].module == b.Key && both[1].id == 254 &&
            both[1].module == a.Key && both[1].data.emoteId == 254 && a.Value.items[0].data.emoteId == 10,
            "module collision, isolate assigned slot from authored track");
        Require(Merge(b, a).Select(e => e.module).SequenceEqual(both.Select(e => e.module)), "filesystem order");
        var layout = new WheelLayout { favorites = new[] { 10 } }; // legacy number-only layout
        layout.slots[0] = 10;
        var old = new WheelState(Merge(a), layout);
        Require(old.dirty && old.Slot(0).module == a.Key && old.Star(10) && layout.favorites.Length == 0,
            "pin old layout on first successful resolution");
        layout = JsonUtility.FromJson<WheelLayout>(JsonUtility.ToJson(layout));
        Require(layout.Valid && layout.actions.Count == 2, "module layout round trip");
        var moved = new WheelState(both, layout);
        Require(!moved.dirty && moved.Slot(0).id == 254 && moved.Star(254) && !moved.Star(10),
            "favorite followed a reused numeric slot");
        var missing = new WheelState(Merge(b), layout);
        Require(missing.Slot(0) == null && !missing.Star(10) && missing.shown.Count == 1,
            "uninstalled module must not trigger a different clip");
        var restored = new WheelState(Merge(a), layout);
        Require(restored.Slot(0).module == a.Key && restored.Star(10), "restored module did not recover bindings");
        var idle = Book("dance-rest-002", "Avatar_Idle", p.id, 2);
        var privateLayout = WheelLayout.Initial(Merge(b));
        privateLayout.idles.Add(new IdlePin { role = p.id, slot = 0, clip = "Avatar_Idle", module = idle.Key });
        var withIdle = Merge(b, idle);
        Require(new WheelState(withIdle, privateLayout, p.id).Slot(0).IsIdle &&
            new WheelState(withIdle, privateLayout, "Other").Slot(0).module == b.Key &&
            new WheelState(Merge(b), privateLayout, p.id).Slot(0).module == b.Key, "private idle or fallback");
        var legacy = Book("cb-actions-compat");
        Require(Merge(a, legacy).Length == 1, "duplicated legacy action");
        var multi = new Library { profile = "*", items = new[] { both[0], both[1] } };
        multi.CheckModule(legacy.Key);
        bool rejected = false;
        try { multi.CheckModule(a.Key); } catch (InvalidDataException) { rejected = true; }
        Require(rejected, "multi-action module accepted");
        rejected = false;
        try { Book("dance-private-002", "Private_Idle"); } catch (InvalidDataException) { rejected = true; }
        Require(rejected, "unscoped private idle");
        // All authors pick the same preferred ID, track name and duration.
        // The last module must not replace a valid one or wrap into Stop.
        var saturated = Enumerable.Range(1, 255).Select(i => Book($"dance-test{i:D3}-010")).ToArray();
        var limit = Merge(saturated);
        Require(limit.Length == 254 && limit.Select(e => e.id).SequenceEqual(Enumerable.Range(1, 254)) &&
            limit.Select(e => e.module).Distinct().Count() == 254 && limit.All(e => e.data.emoteId == e.id) &&
            limit.All(e => e.module != saturated.Last().Key), "catalog capacity or duplicate module identity");
        var incompatible = Book("dance-missing-010");
        incompatible.Value.items[0].data.bone[0] = "missing";
        Require(!incompatible.Value.Compatible(incompatible.Value.items[0], p, null) &&
            Merge(incompatible, a).Single().module == a.Key, "incompatible module suppressed a compatible neighbor");
        Debug.Log("MODULE WHEEL PASS collision, legacy, favorites, removal, restore, role scope, capacity=254");
    }

    internal static void Run(Profile p, AssetBundle bundle, RigAssets assets, List<SkinnedMeshRenderer> parts) {
        CheckModules();
        var root = Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"), "SPT_Runtime/user/mods");
        var travel = Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"), "Travel");
        var books = new List<KeyValuePair<string, Library>>();
        var loaded = new List<AssetBundle>();
        try {
            foreach (var dir in Directory.GetDirectories(root, "Volcano-*")) {
                var role = Path.GetFileName(dir).Substring("Volcano-".Length);
                var file = Path.Combine(dir, "bundles", Library.Key(role));
                if (!File.Exists(file)) continue;
                var book = AssetBundle.LoadFromFile(file);
                loaded.Add(book);
                var library = Library.Read(book, travel);
                Require(library.profile == role && library.items.Length > 0, "empty or mismatched role book");
                books.Add(new KeyValuePair<string, Library>(Library.Key(role), library));
            }
            var shared = Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"), "shared-actions.bundle");
            bool requireCommon = File.Exists(shared);
            if (requireCommon) {
                var book = AssetBundle.LoadFromFile(shared);
                loaded.Add(book);
                var library = Directory.Exists(travel) ? TravelBook(book, travel, root) : Library.Read(book);
                Require(library.profile == "*" && library.items.Length > 0, "missing shared catalog");
                books.Add(new KeyValuePair<string, Library>(Library.Key("test-shared"), library));
                var host = HostDance.Moves(HostDance.Catalog(), books);
                Require(host.Any(a => a.data.bone.Length > 0 && !a.IsIdle), "no compatible host action");
            }
            var clips = OverviewMotion.ReadClips(p, bundle, assets, true);
            var moves = Library.Merge(p, assets.Avatar.sharedMesh, clips, Array.Empty<Emote>(), books, Debug.Log);
            var move = moves.FirstOrDefault(a => a.data.bone.Length > 0 && !a.IsIdle && a.sound && a.data.shape.Length > 0);
            if (requireCommon) {
                Require(move != null && move.data.plan != null, "missing shared body, face or audio");
                foreach (var sharedMove in moves.Where(a => !a.IsIdle && a.sound)) {
                    var plan = sharedMove.data.plan as DancePlan;
                    Require(plan != null && plan.period > 0 && sharedMove.sound.samples > 0, "audio period");
                    Require(Math.Abs(plan.Motion(plan.lead + .1) - plan.Motion(plan.lead + plan.period + .1)) < .001, "loop drift");
                }
                Require(DanceTime.Gain(0, 7, 20, .7f) == .7f && DanceTime.Gain(20, 7, 20, .7f) == 0 &&
                    Math.Abs(DanceTime.Gain(13.5f, 7, 20, .7f) - .35f) < .001f, "attenuation");
            }
            move = move ?? moves.FirstOrDefault(a => a.data.bone.Length > 0);
            bool fixture = move == null;
            if (fixture) {
                // Private idles cannot be shared. Exercise a known joint independently.
                var joint = p.joints.First(j => j.source == "hand_l").source;
                var turn = Quaternion.Euler(0, 0, 42);
                var clip = new ClipData { name = "TestHand", frames = 2, bone = new[]{joint},
                    rotations = new[]{new[]{turn, turn}}, shape = Array.Empty<string>(), weights = Array.Empty<float[]>(),
                    duration = 1, period = 1 };
                move = new Emote { id = 7, name = clip.name, clip = clip.name };
                move.Bind(clip, null);
                clips.Add(clip.name, clip);
            }
            using var rig = new Rig(p, assets.Prefab, new Matcher(p).Groups(parts).Single());
            rig.SetPreview(true);
            rig.Show();
            using var animation = new OverviewMotion(rig, bundle, assets, 23);
            animation.Presentation.AddActions(clips);
            if (requireCommon && Directory.Exists(travel)) CheckTravel(rig, animation, moves, books.Last().Value);
            var bones = rig.Skin.bones.Where(b => move.data.bone.Contains(b.name)).ToArray();
            Require(bones.Length > 0 && animation.Presentation.Supports(move.id), "unbound track");
            float peak = 0, expression = 0;
            int faceFrame = 0, channel = -1;
            int channels = rig.Skin.sharedMesh.blendShapeCount;
            const float dt = 1f / 60;
            for (int frame = -1; frame <= 60; frame++) {
                rig.UpdatePose();
                var prior = bones.Select(b => b.localRotation).ToArray();
                animation.Animate(dt, false, false, move.id, frame * dt, 0, 0, true);
                Require(animation.Presentation.BodyAction == (frame >= 0), "lead-in or action");
                for (int i = 0; i < channels; ++i) {
                    float value = rig.Skin.GetBlendShapeWeight(i);
                    if (frame >= 12 && value > expression) { expression = value; channel = i; faceFrame = frame; }
                }
                for (int i = 0; i < bones.Length; ++i)
                    peak = Mathf.Max(peak, Quaternion.Angle(prior[i], bones[i].localRotation));
            }
            if (requireCommon) Require(expression > .001f, "no expression weights");
            Require(peak > 1f, "no visible rotation");
            if (requireCommon) {
                var policy = new FacePose(rig.Skin.sharedMesh, p.art.role?.performance) { selected = true };
                animation.Presentation.Face = policy;
                float SampleFace(FacePose.Policy mode, float gain) {
                    policy.mode = mode;
                    policy.animation = gain;
                    rig.UpdatePose();
                    animation.Animate(dt, false, false, move.id, faceFrame * dt, 0, 0, true);
                    return rig.Skin.GetBlendShapeWeight(channel);
                }
                float manual = SampleFace(FacePose.Policy.DefaultOnly, 1);
                float full = SampleFace(FacePose.Policy.AnimationOnly, 0);
                float mixed = SampleFace(FacePose.Policy.Blend, .25f);
                Require(Mathf.Abs(full-expression) < .01f && Mathf.Abs(manual) < .01f &&
                    Mathf.Abs(mixed - .25f * full) < .01f, $"face mix manual={manual} full={full} quarter={mixed}");
                animation.Presentation.Face = null;
            }
            for (int i = 0; i < 15; i++) {
                rig.UpdatePose();
                animation.Animate(dt, false, false, 0, 0, null, 0, false);
                if (i == 0) Require(animation.Presentation.BodyAction, "missing fade");
            }
            Require(!animation.Presentation.BodyAction && animation.Presentation.ActionId == 0, "did not release");
            var preview = AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-preview.bundle"));
            loaded.Add(preview);
            using var cards = new ActionPreview(assets.Prefab, preview.LoadAsset<Shader>("assets/actioncard.shader"));
            cards.Capture(move);
            var target = cards.Card(move) as RenderTexture;
            Require(target && target.width == 96 && cards.Card(move) == target, "thumbnail cache");
            var previous = RenderTexture.active;
            var sample = new Texture2D(96, 96, TextureFormat.RGBA32, false);
            int pixels;
            try {
                RenderTexture.active = target;
                sample.ReadPixels(new Rect(0, 0, 96, 96), 0, 0);
                pixels = sample.GetPixels32().Count(c => c.a > 8);
                Require(pixels > 20 && pixels < 9216, "empty or solid card");
            } finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(sample); }
            Debug.Log($"PLAYBACK PASS {p.id} books={books.Count} moves={moves.Length} fixture={fixture} clip={move.clip} face={expression:F3} rotation={peak:F3} pixels={pixels}");
        } finally {
            foreach (var book in loaded) if (book) book.Unload(true);
        }
    }
}
