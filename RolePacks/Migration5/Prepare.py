"""Prepare a disposable Unity 6 SDK workspace from verified local role data.

Only read authorized local sources. Old managed code, native libraries, compiled
shaders and editor scripts must never become project inputs or be distributed.
"""
import argparse
from copy import deepcopy
import hashlib
import json
import re
import shutil
from pathlib import Path

import UnityPy
import HandRest

HERE = Path(__file__).resolve().parent
ROLES = json.loads((HERE / "roles.json").read_text(encoding="utf-8-sig"))
HOSTS = ("top", "bottom", "head", "hands")
GUID = re.compile(r"guid: ([0-9a-f]{32})")
BLINK = "0aff816242524daf4f444e6808e0666c83d9b1c9251fb81b26f03c0942e45bfc"


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(path):
    with path.open("rb") as stream:
        h = hashlib.sha256()
        for block in iter(lambda: stream.read(1 << 20), b""):
            h.update(block)
        return h.hexdigest()


def read(path):
    return json.loads(path.read_text("utf-8-sig"))


def write(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def check_path(path):
    for entry in (*path.parents, path):
        if entry.exists():
            require(not entry.is_symlink() and not (getattr(entry.stat(), "st_file_attributes", 0) & 1024),
                    f"Unexpected link: {entry}")
    return path


def copy(src, out):
    check_path(src)
    check_path(out)
    require(src.is_file(), f"No source: {src}")
    out.parent.mkdir(parents=True, exist_ok=True)
    if out.exists():
        require(digest(src) == digest(out), f"Conflicting inputs: {out}")
    else:
        shutil.copyfile(src, out)


def bundles(role):
    key = role["id"].lower()
    result = {"avatar": f"bundles/characterbridge/{key}.bundle"}
    for name in HOSTS:
        result[name] = f"bundles/volcano_{key}/{name}.bundle"
    if role.get("actions"):
        result["actions"] = f"bundles/characterbridge/actions/{key}.bundle"
    return result


def metadata(path):
    return (path in ("CharacterBridge.Server.json", "bundles.json", "ReadMe.txt", "Model-ReadMe.txt")
            or re.fullmatch(r"db/Custom(?:Heads|Clothing)/[a-zA-Z0-9_-]+\.json", path))


def extract(path, cache=None):
    env = UnityPy.load(str(path))
    result = {}
    for obj in env.objects:
        if obj.type.name != "Texture2D":
            continue
        tex = obj.read()
        raw = bytes(tex.get_image_data())
        key = hashlib.sha256(raw).hexdigest()
        data = {"name": tex.m_Name, "sha256": key, "width": tex.m_Width, "height": tex.m_Height,
                "format": int(tex.m_TextureFormat), "mips": tex.m_MipCount, "color": tex.m_ColorSpace,
                "readable": tex.m_IsReadable, "streaming": tex.m_StreamingMipmaps,
                "filter": tex.m_TextureSettings.m_FilterMode, "aniso": tex.m_TextureSettings.m_Aniso,
                "bias": tex.m_TextureSettings.m_MipBias, "wrapU": tex.m_TextureSettings.m_WrapU,
                "wrapV": tex.m_TextureSettings.m_WrapV}
        require(raw and data["name"] and data["name"] not in result, f"Empty or duplicate texture: {path} {tex.m_Name}")
        result[tex.m_Name] = data
        if cache is not None:
            dest = cache / (key + ".bin")
            if not dest.exists():
                dest.write_bytes(raw)
            require(digest(dest) == key, f"Raw data mismatch: {key}")
    texts = {k: v.read().m_Script.encode("utf-8", errors="surrogateescape")
             for k, v in env.container.items() if k.endswith((".json", ".bytes"))}
    tags, constant = [], []
    for item in env.objects:
        if item.type.name != "Material":
            continue
        mat = item.read_typetree()
        if not any(k == "_MainTex" and v["m_Texture"]["m_PathID"] for k, v in mat["m_SavedProperties"]["m_TexEnvs"]):
            constant.append(mat["m_Name"])
        for key, value in mat["stringTagMap"]:
            tags.append({"material": mat["m_Name"], "key": key, "value": value})
    return {"textures": [result[k] for k in sorted(result)],
            "overrides": sorted(tags, key=lambda x: (x["material"], x["key"])), "constant": sorted(constant),
            "texts": {k: hashlib.sha256(v).hexdigest() for k, v in texts.items()},
            "addresses": sorted(env.container.keys()),
            "materials": sum(o.type.name == "Material" for o in env.objects)}, texts


def direct_composite(path, role):
    # Both output premultiplied RGB with alpha kept on the original camera.
    # Maple's five-tap final blur duplicates the SDK 3.5 edge pass on heads
    # and bleeds the custom ink out of narrow silhouettes in small previews.
    # Keep the two authors' own capture, depth and stroke passes.
    pins = {"Maple": "4b0d7e303f7294723ca6ef93f765b5caf3379114e96758102f8dbfdcc10b4eea",
            "Xingjie": "8492165cbd5ac2b2d275b3318fd56d29cc66f7ab890e6ba0019e7bbac8cdc6e2"}
    i = role["id"]
    code = path.read_text("utf-8-sig")
    require(role["composite"] == "PremulRGB" and hashlib.sha256(code.encode()).hexdigest() == pins[i],
            f"Review changed private composite for {i}")
    marker = 'Tags {"RenderType"="Opaque" "Queue"="Geometry"}'
    require(code.count(marker) == 1, f"Missing tags {i}")
    code = code.replace(marker, marker[:-1] + ' "CBComposite"="PremulRGB"}')
    start = code.index("   sampler2D _MainTex;", code.index('Name "CompositePortrait"'))
    end = code.index("   ENDCG", start)
    direct = """   sampler2D _MainTex;
   half4 composite(v2f_img i):SV_Target{
    return tex2D(_MainTex,i.uv);
   }
"""
    path.write_text(code[:start] + direct + code[end:], encoding="utf-8", newline="\n")


def recipes(audit, characters, pilots, workspace):
    standard = audit / "Style/Unity/Assets"
    special = audit / "Special/Unity/Assets"
    assets = workspace / "Unity/Assets"
    script = GUID.search((assets / "Editor/CBStyleProfile.cs.meta").read_text()).group(1)
    maps = {}
    for suffix in ("*.png.meta", "*.asset.meta", "*.tga.meta", "*.jpg.meta", "*.hdr.meta"):
        for meta in standard.rglob(suffix):
            guid = GUID.search(meta.read_text("utf-8-sig")).group(1)
            require(guid not in maps, f"Duplicate GUID: {meta}")
            maps[guid] = meta.with_suffix("")
    for r in ROLES:
        i, route = r["id"], r["route"]
        project = (pilots if route == "Pilot" else characters) / i
        source = {"Style": standard, "Pilot": project / "Unity/Assets"}.get(route, special)
        src = source / "Recipes" / i
        out = assets / "Recipes" / i
        out.mkdir(parents=True, exist_ok=True)
        if route == "Style":
            asset = src / "RenderStyle.asset"
            copy(asset, out / asset.name)
            copy(asset.with_suffix(".asset.meta"), out / "RenderStyle.asset.meta")
            refs = set(GUID.findall(asset.read_text("utf-8-sig")))
            require(script in refs, f"{i}: render style needs the current SDK script")
            for guid in sorted(refs - {script}):
                if guid not in maps:
                    # A folder selected by the author is a Unity DefaultAsset.
                    meta = project / "Unity/Assets/Sources" / (i + ".meta")
                    require(GUID.search(meta.read_text("utf-8-sig")).group(1) == guid and
                            "folderAsset: yes" in meta.read_text("utf-8-sig"), f"Unresolved {i} {guid}")
                    (assets / "Sources" / i).mkdir(parents=True, exist_ok=True)
                    copy(meta, assets / "Sources" / meta.name)
                    continue
                f = maps[guid]
                for part in (f, f.with_name(f.name + ".meta")):
                    copy(part, assets / part.relative_to(standard))
        elif route in ("Private", "Pilot"):
            if route == "Pilot":
                # The authored pilot mesh carries per-bone culling bounds. A
                # bundle -> clone -> save cycle recalculates some of them.
                copy(source / "Output" / i / "Mesh.asset", out / "Original/Mesh.asset")
            for shader in (src / "Private").rglob("*"):
                if shader.is_file() and shader.suffix in (".cginc", ".hlsl", ".shader"):
                    copy(shader, out / shader.relative_to(src))
            for name in ("Toon", "Portrait"):
                require((out / "Private" / (name + ".shader")).is_file(), f"{i} missing {name}")
            if r.get("composite"):
                direct_composite(out / "Private/Portrait.shader", r)
        elif route == "Zenless":
            for f in ("Zenless30.json", "Zenless40.json", "Lighting30.enabled"):
                copy(src / f, out / f)
        else:
            require(route == "Preset", f"Unknown route for {i}")
        for f in ("EnvironmentV1.enabled", "RestV2.enabled", "Veil.json"):
            if (src / f).is_file():
                copy(src / f, out / f)
        if r.get("veil") == "authored":
            copy(HERE / "Recipes" / (i + ".Veil.json"), out / "Veil.json")
        if r.get("spring"):
            original = read(check_path(project / "Unity/Assets/Recipes" / i / "RoleSettings.json"))
            require(r.get("veil") and r["spring"] in original["soft"], f"Unknown spring binding {i}")
        if r.get("coat"):
            copy(standard / "StormSleeve.hlsl", out / "StormSleeve.hlsl")
        if r.get("dawn"):
            copy(project / "Unity/Assets/Dawn.shader", out / "Dawn.shader")
        if route != "Preset":
            original = read(project / "Input" / i / "source.json")
            materials = [{k: value for k, value in s.items() if k in ("name", "mmd")}
                         for s in original["materials"]]
            # The last approved project adjusted individual transparent shells
            # after PMX scanning. Verify the authored .mat before resolving it.
            for slot in r.get("frontOnly", []):
                mat = source / "Output" / i / f"Surface{slot}.mat"
                setting = materials[slot]["mmd"]
                require(setting["mode"] == "Transparent" and
                        re.search(r"^\s*- _CBRainCull: 2\s*$", mat.read_text("utf-8-sig"), re.M),
                        f"{i} unconfirmed face culling at {slot}")
                setting["doubleSided"] = False
            if r.get("coat"):
                names = re.findall(r"^  - name: ([^\r\n]+)", asset.read_text("utf-8-sig"), re.M)
                require(names[:-1] == [s["name"] for s in materials] and names[-1] == "RoseFilm",
                        "Unexpected film slot in final render recipe")
                materials.append({"name": names[-1]})
            write(workspace / "Input" / i / "source.json", {"materials": materials})


def blink_profile(original):
    result = deepcopy(original)
    rule = result["outfit"]["blink"]
    require(result["blinkKeys"] == ["L_blink_pose", "R_blink_pose"] and
            result["art"]["blink"] and not rule["clip"], "Not an unbound two-lid blink")
    rule.update(clip="Blink", minDelay=2.4, maxDelay=5.2)
    return result


def ground_profile(original, calibration):
    # Calibrated against the reference ankle and the lowest skinned shoe
    # vertex. Keep the original leg lengths and all hand targets untouched.
    result = deepcopy(original)
    feet = [c for c in result["chains"] if c["end"] in ("foot_l", "foot_r")]
    require({c["end"] for c in feet} == {"foot_l", "foot_r"} and len(feet) == 2 and
            abs(result["rootLift"] - .104) < 1e-6 and all(abs(c["tipLift"] - .011) < 1e-6 for c in feet),
            "Recheck shoe calibration on this rig")
    result["rootLift"] = calibration["root"]
    for foot in feet:
        foot["tipLift"] = calibration["sole"]
    return result


def upgrade_inputs(workspace):
    paths = (workspace / "Author/hand.paths").read_text("utf-8-sig").splitlines()
    for r in ROLES:
        key = r["id"].lower()
        if not any(r.get(k) for k in ("splitBlink", "veil", "inkGuide", "hands", "grounding")):
            continue
        folder = workspace / "Raw" / r["id"]
        _, texts = extract(folder / "avatar.bundle")
        if r.get("grounding"):
            require(not (r.get("splitBlink") or r.get("inkGuide")), "Conflicting profile upgrades")
            profile = json.loads(texts[f"assets/output/{key}/characterprofile.json"])
            write(folder / "GroundProfile.json", ground_profile(profile, r["grounding"]))
        if r.get("hands"):
            profile = json.loads(texts[f"assets/output/{key}/characterprofile.json"])
            block = HandRest.recover(folder, r["hands"], profile, paths)
            (folder / "hands.cbh1").write_bytes(block)
            print("HAND SOURCE", r["id"], (len(block) - 8) // 24, flush=True)
        if r.get("inkGuide"):
            profile = json.loads(texts[f"assets/output/{key}/characterprofile.json"])
            require("bakedContour" not in profile and not r.get("splitBlink"), "Unexpected guide declaration")
            write(folder / "GuideProfile.json", dict(profile, bakedContour=True))
        if r.get("splitBlink"):
            require(texts[f"assets/output/{key}/tracks.bytes"] == b"TCB1\x00", "Unexpected idle tracks")
            profile = json.loads(texts[f"assets/output/{key}/characterprofile.json"])
            write(folder / "BlinkProfile.json", blink_profile(profile))
            # This SDK starter track has no transform, prop or motion channels.
            # It is identical across 12 approved packages, including both pilots.
            _, pilot = extract(workspace / "Raw/Daniya/avatar.bundle")
            data = pilot["assets/output/daniya/tracks.bytes"]
            require(hashlib.sha256(data).hexdigest() == BLINK, "SDK starter blink changed")
            (folder / "Blink.bytes").write_bytes(data)
        if r.get("veil"):
            # Keep unknown fields and original number precision through the editor.
            settings = json.loads(texts[f"assets/recipes/{key}/rolesettings.json"])
            if r.get("spring"):
                binding = r["spring"]
                secondary = json.loads(texts[f"assets/output/{key}/characterprofile.json"])["secondary"]
                bones = {b["bone"] for b in secondary if b["bone"].startswith(binding["prefix"])}
                require(len(bones) == 2 and all(t["id"] != binding["id"] for t in settings["soft"]),
                        f"Missing or duplicated spring binding for {key}")
                settings["soft"].insert(0, binding)
            require(not any(c["id"].startswith("veil") for c in settings["controls"]), "Already has veil controls")
            settings["controls"].append("@SDK_VEIL_CONTROLS@")
            # The client cap is 16,384 characters. Remove only formatting.
            (folder / "ControlTemplate.json").write_text(
                json.dumps(settings, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")


def prepare(args):
    w = check_path(args.workspace.absolute())
    sdk = check_path(args.sdk.absolute())
    require(w.parent == sdk / "Build" and re.fullmatch(r"Unity6-[0-9a-f]{12}", w.name)
            and (w / "Unity/Assets/Editor/CBStyleCompiler.cs").is_file(), "Use a fresh TestUnity6 workspace")
    require(not (w / "Unity/Temp/UnityLockfile").exists(), "Close the isolated editor first")
    require(len(ROLES) == len({r["id"].lower() for r in ROLES}) and
            all(re.fullmatch(r"[A-Za-z][A-Za-z0-9_]+", r["id"]) for r in ROLES), "Invalid role list")
    audit = check_path(args.audit.absolute())
    hashes = read(audit / "Candidate.json")
    accepted = {k.split("/")[3].removeprefix("Volcano-") for k in hashes
                if re.fullmatch(r"SPT_Runtime/user/mods/Volcano-[^/]+/bundles/characterbridge/[^/]+\.bundle", k)}
    require(accepted - {"Urara"} == {r["id"] for r in ROLES}, f"Roster changed: {sorted(accepted)}")
    for category in ("upper", "hand"):
        for suffix in ("paths", "json"):
            name = category + "." + suffix
            copy(sdk / "Author" / name, w / "Author" / name)
    recipes(audit, args.characters, args.pilots, w)
    copy(args.renderer, w / "Stage/BepInEx/plugins/CharacterBridge/characterbridge-render.bundle")
    cache = w / "Raw"
    cache.mkdir(exist_ok=True)
    for role in ROLES:
        i = role["id"]
        pilot = role["route"] == "Pilot"
        src = (args.current if pilot else args.legacy) / i
        display = bundles(role)["avatar"]
        if pilot:
            lines = (args.pilots / i / "role-bundles.sha256").read_text("utf-8-sig").splitlines()
            for name in (display, bundles(role).get("actions")):
                if name:
                    require(digest(src / name).upper() + "  " + name.removeprefix("bundles/") in lines,
                            f"{i} changed pilot input {name}")
        approved = hashes["SPT_Runtime/user/mods/Volcano-" + i + "/" + display].lower()
        require(digest(check_path(args.legacy / i / display)) == approved, f"{i}: unverified model")
        dest = w / "ServerStage/SPT_Runtime/user/mods" / ("Volcano-" + i)
        template = w / "ServerTemplates" / i / ("Volcano-" + i)
        folder = cache / i
        folder.mkdir(exist_ok=True)
        provenance = {"id": i, "approved41": approved, "source": "5.0" if pilot else "4.1", "files": {}}
        files = bundles(role)
        for f in sorted(src.rglob("*")):
            check_path(f)
            if not f.is_file():
                continue
            name = f.relative_to(src).as_posix()
            require(name in files.values() or metadata(name), f"Unreviewed input: {name}")
            if name not in files.values() or name == files.get("actions"):
                copy(f, dest / name)
            if name == "bundles.json":
                rows = [row for row in read(f)["manifest"] if not row["key"].startswith("characterbridge/")]
                require(len(rows) == len(HOSTS), "Incomplete host manifest " + i)
                write(template / name, {"manifest": rows})
            elif metadata(name):
                copy(f, template / name)
            provenance["files"][name] = digest(f)
        for key, name in files.items():
            path = src / name
            if key != "actions":
                copy(path, folder / (key + ".bundle"))
            meta, texts = extract(path, cache)
            write(folder / (key + ".json"), meta)
            if key == "avatar":
                inp = w / "Input" / i
                inp.mkdir(parents=True, exist_ok=True)
                if "assets/cbperformance.json" in texts:
                    (inp / "Performance.json").write_bytes(texts["assets/cbperformance.json"])
                if role["route"] == "Preset":
                    write(inp / "source.json", {"materials": [{"name": f"Surface{n}"} for n in range(meta["materials"])]})
        write(folder / "sources.json", provenance)
        print("PREPARED", i, len(files), "bundles", flush=True)
    upgrade_inputs(w)
    write(w / "roster.json", {"items": ROLES})


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    for flag in ("workspace", "sdk", "audit", "characters", "pilots", "legacy", "current", "renderer"):
        parser.add_argument("--" + flag, required=True, type=Path)
    prepare(parser.parse_args())
