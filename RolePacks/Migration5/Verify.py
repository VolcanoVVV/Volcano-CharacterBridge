"""Compare the *serialized* Unity 6 payload with the approved source payload."""
import argparse
import hashlib
import json
import math
import re
import shutil
import struct
from pathlib import Path

import UnityPy
import HandRest

from Prepare import BLINK, HOSTS, ROLES, blink_profile, bundles, check_path, digest, extract, ground_profile, read, require, write


def unity6(file):
    with file.open("rb") as stream:
        header = stream.read(96)
    m = re.match(rb"^UnityFS\0.{4}[^\0]*\x006000\.5\.7f1\0(.{8})", header, re.S)
    require(m and struct.unpack(">Q", m[1])[0] == file.stat().st_size, f"Not a complete Unity 6 player bundle: {file}")


def same_fields(left, right, scope):
    changed = [k for k in left if k not in right or left[k] != right[k]]
    require(not changed, f"{scope}: {changed}")


def skeleton(env, skin):
    transforms = {o.path_id: o.read() for o in env.objects if o.type.name == "Transform"}
    names = {o.path_id: o.peek_name() for o in env.objects if o.type.name == "GameObject"}
    roots = [p for p, node in transforms.items() if not node.m_Father.path_id]
    require(len(roots) == 1, "Expected a single root")
    by_index, by_path = {}, {}

    def visit(index, path):
        require(index not in by_index, "Cycle or duplicate child")
        node = transforms[index]
        name = names[node.m_GameObject.path_id]
        p, q, s = node.m_LocalPosition, node.m_LocalRotation, node.m_LocalScale
        by_path[path] = (name, (p.x, p.y, p.z, q.x, q.y, q.z, q.w, s.x, s.y, s.z))
        by_index[index] = path
        for n, link in enumerate(node.m_Children):
            require(transforms[link.path_id].m_Father.path_id == index, "Unmatched parent")
            visit(link.path_id, path + (n,))

    visit(roots[0], ())
    require(len(by_path) == len(transforms), "Unlinked skeleton nodes")
    return by_path, [by_index[b.path_id] if b.path_id else None for b in [skin.m_RootBone, *skin.m_Bones]]


def slot(material, names):
    fields = material.read_typetree()
    saved = fields.pop("m_SavedProperties")
    fields.pop("m_Shader")
    for group, pairs in saved.items():
        if group == "m_TexEnvs":
            for _, tex in pairs:
                ref = tex["m_Texture"]
                require(not ref["m_FileID"], "Texture external dependency")
                tex["m_Texture"] = names[ref["m_PathID"]] if ref["m_PathID"] else None
        fields[group] = dict(pairs)
    return fields


def content(file):
    env = UnityPy.load(str(file))
    objects = list(env.objects)
    mesh, = [o.read_typetree() for o in objects if o.type.name == "Mesh"]
    require(mesh["m_StreamData"]["size"] == 0, "Unexpected external mesh stream")
    renderer, = [o for o in objects if o.type.name == "SkinnedMeshRenderer"]
    scripts = {}
    for component in objects:
        if component.type.name != "MonoBehaviour":
            continue
        pointer = component.read().m_Script
        require(pointer.path_id and not pointer.file_id, f"{file} missing or external MonoScript")
        script = pointer.read()
        require(script.m_AssemblyName == "Assembly-CSharp", f"{file} unexpected assembly")
        key = script.m_Namespace + "." + script.m_ClassName
        require(key not in scripts, f"{file} duplicate component {key}")
        scripts[key] = (component.path_id, component.read_typetree())
    if renderer.read().m_Bones:
        require(not scripts, f"{file} unexpected display behaviour")
    else:
        require(set(scripts) == {"Diz.Skinning.Skin", "EFT.Visual.LoddedSkin"}, f"{file} host components")
        sid, data = scripts["Diz.Skinning.Skin"]
        lods = scripts["EFT.Visual.LoddedSkin"][1]["_lods"]
        require(len(lods) == 1 and lods[0]["m_PathID"] == sid and
                data["_skinnedMeshRenderer"]["m_PathID"] == renderer.path_id, f"{file} broken skin links")
    skin = renderer.read()
    skeleton_data, binding = skeleton(env, skin)
    attributes = renderer.read_typetree()
    if scripts:
        attributes["hostPaths"] = data["_bonePaths"]
        attributes["hostRoot"] = data["_rootBonePath"]
    for k in ("m_GameObject", "m_Materials", "m_Bones", "m_RootBone", "m_Mesh"):
        del attributes[k]
    names = {o.path_id: o.peek_name() for o in objects if o.type.name == "Texture2D"}
    materials = {o.path_id: slot(o, names) for o in objects if o.type.name == "Material"}
    slots = [materials[m.path_id] for m in skin.m_Materials]
    return mesh, skeleton_data, binding, attributes, slots


def auto_veil(slot_number, before, after):
    # The only new mask is Lumine's Iris / Catchlight / combined Hair.
    expected = {5: 4, 7: 5, 10: 6}.get(slot_number, 0)
    require(before["m_Floats"]["_CBFeatureRole"] == 0, "Overlapping veil")
    before["m_Floats"]["_CBFeatureRole"] = expected
    if expected != 6:
        return
    for field, values in {"Channels": (.79, .74, .34, .8), "Hair": (.35, .45, .19, 1),
                          "Options": (.74, .82, None, -1)}.items():
        prop = "_CBFeature" + field
        mask = after["m_Colors"][prop]
        for channel, value in zip("rgba", values):
            actual = mask[channel]
            require(math.isfinite(actual) and (abs(actual) < 1 if value is None
                    else math.isclose(value, actual, abs_tol=1e-6)), f"Invalid {prop} {channel}")
        before["m_Colors"][prop] = mask


def verify_bounds(before, after):
    check = [i for i, s in enumerate(before["m_SubMeshes"])
             if s["indexCount"] and not any(s["localAABB"]["m_Extent"].values())]
    index, = check
    storage = before["m_SubMeshes"][index]
    n = before["m_IndexFormat"]
    ids = struct.unpack_from("<" + ("I" if n else "H") * storage["indexCount"],
                             bytes(before["m_IndexBuffer"]), storage["firstByte"])
    vertices = HandRest.channel(before, 0, "3f")
    actual = after["m_SubMeshes"][index]["localAABB"]
    for dimension, name in enumerate("xyz"):
        coords = [vertices[k + storage["baseVertex"]][dimension] for k in set(ids)]
        center, extent = actual["m_Center"][name], actual["m_Extent"][name]
        require(abs(center - extent - min(coords)) < 1e-5 and abs(center + extent - max(coords)) < 1e-5,
                f"Invalid submesh bounds {index}/{name}")
    storage["localAABB"] = actual


def compare(original, rebuilt, key, rule, part):
    old, a, old_bones, attr, slots = content(original)
    new, b, new_bones, new_attr, new_slots = content(rebuilt)
    if part == "avatar" and rule.get("fixBounds"):
        verify_bounds(old, new)
    if part == "hands" and rule.get("hands"):
        HandRest.check_bake(old, new, (original.parent / "hands.cbh1").read_bytes())
        del old["m_Shapes"], old["m_VertexData"], old["m_BonesAABB"], old["m_KeepVertices"]
    same_fields(old, new, f"{key} mesh")
    same_fields(attr, new_attr, f"{key} renderer")
    require(old_bones == new_bones and a.keys() == b.keys(), f"{key} bone order")
    for path, (name, pose) in a.items():
        new_name, new_pose = b[path]
        require(name == new_name and all(math.isclose(x, y, abs_tol=1e-6) for x, y in zip(pose, new_pose)),
                f"{key} changed transform {path} {name}")
    require(len(slots) == len(new_slots), f"{key} slot count")
    for n, (before, after) in enumerate(zip(slots, new_slots)):
        where = f"{key} slot {n}"
        if part == "avatar" and rule.get("veil") == "auto":
            auto_veil(n, before, after)
        for field in ("m_TexEnvs", "m_Floats", "m_Ints", "m_Colors"):
            if field in before:
                same_fields(before.pop(field), after.pop(field), where + " " + field)
        same_fields(before, after, where)
    return {"vertices": new["m_VertexData"]["m_VertexCount"], "slots": len(slots),
            "bindPoses": len(new["m_BindPose"]), "blendShapes": len(new["m_Shapes"]["channels"])}


def shader_payload(file):
    result = {}
    for obj in UnityPy.load(str(file)).objects:
        if obj.type.name == "Shader":
            data = obj.read()
            name = data.m_ParsedForm.m_Name
            require(name not in result and data.compressedBlob, f"{file} missing/duplicate shader {name}")
            result[name] = bytes(data.compressedBlob)
    return result


def pilot_check(w, r):
    i = r["id"]
    original = w / "Raw" / i / "avatar.bundle"
    compiled = w / "Build/RolePort" / i / (i.lower() + ".bundle")
    data = read(w / "Raw" / i / "sources.json")
    require(data["source"] == "5.0" and data["files"][bundles(r)["avatar"]] == digest(original),
            f"{i}: untrusted pilot input")
    unity6(original)
    unity6(compiled)
    shaders = shader_payload(original)
    require(set(shaders) == {f"CharacterBridge/Role/{i}/Toon", f"CharacterBridge/Role/{i}/Portrait"}
            and shaders == shader_payload(compiled), f"{i}: pilot shader drift, review the latest source")
    return original, compiled


def select_pilots(w):
    # The accepted Unity 6 packs have authored culling bounds. Unity may
    # recalculate these on import. Only reuse the accepted display when both
    # shader program blobs match a fresh build from the current SDK.
    check_path(w.absolute())
    require(w.parent.name == "Build" and re.fullmatch(r"Unity6-[0-9a-f]{12}", w.name)
            and not (w / "Unity/Temp/UnityLockfile").exists(), "Expected an inactive isolated project")
    for r in ROLES:
        if r["route"] != "Pilot":
            continue
        i = r["id"]
        original, compiled = pilot_check(w, r)
        dest = check_path(w / "ServerStage/SPT_Runtime/user/mods" / ("Volcano-" + i) / bundles(r)["avatar"])
        require(digest(dest) in {digest(original), digest(compiled)}, f"{i}: unknown stage")
        if digest(dest) != digest(original):
            shutil.copyfile(original, dest)
        print("PILOT SHADER BYTECODE PASS", i, digest(original))


def verify_upgrades(r, raw, original, current, texts):
    if not any(r.get(k) for k in ("splitBlink", "veil", "inkGuide", "grounding")):
        return
    _, source = extract(raw / "avatar.bundle")
    key = r["id"].lower()
    changes = []
    if r.get("grounding"):
        profile = f"assets/output/{key}/characterprofile.json"
        require(json.loads(texts[profile]) == ground_profile(json.loads(source[profile]), r["grounding"]),
                f"{key} foot calibration")
        changes.append(profile)
    if r.get("inkGuide"):
        profile = f"assets/output/{key}/characterprofile.json"
        require(json.loads(texts[profile]) == dict(json.loads(source[profile]), bakedContour=True),
                f"{key} missing UV5 guide declaration")
        changes.append(profile)
    if r.get("splitBlink"):
        profile = f"assets/output/{key}/characterprofile.json"
        tracks = f"assets/output/{key}/tracks.bytes"
        require(json.loads(texts[profile]) == blink_profile(json.loads(source[profile])) and
                source[tracks] == b"TCB1\x00" and hashlib.sha256(texts[tracks]).hexdigest() == BLINK,
                f"{key} missing split blink")
        changes.extend((profile, tracks))
    if r.get("veil"):
        path = f"assets/recipes/{key}/rolesettings.json"
        old, new = json.loads(source[path]), json.loads(texts[path])
        if r.get("spring"):
            require(new["soft"] == [r["spring"]] + old["soft"], f"{key} missing module spring binding")
            del new["soft"][0]
        controls = new["controls"]
        extra = controls[len(old["controls"]):]
        del controls[len(old["controls"]):]
        names = {"Strength", "Iris", "Glint", "Angle", "Density", "Retention", "Feather"}
        slot = 10
        if r["veil"] == "authored":
            names.add("Brow")
            slot = 5
        require(old == new and len(extra) == len(names) and
                {c["id"] for c in extra} == {"veil" + n for n in names} and
                all(c["target"] == "vector" and c["slot"] == slot and c["property"].startswith("_CBFeature")
                    and c["min"] == 0 and c["max"] == 1 and 0 <= c["value"] <= 1 for c in extra),
                f"{key} veil settings or existing controls")
        changes.append(path)
    for name in changes:
        for meta in original, current:
            del meta["texts"][name]


def audit(w, r):
    i = r["id"]
    raw = w / "Raw" / i
    stage = w / "ServerStage/SPT_Runtime/user/mods" / ("Volcano-" + i)
    src = read(raw / "sources.json")
    result = {"id": i, "label": r["label"], "approved41": src["approved41"], "input": src["source"], "files": {}}
    paths = bundles(r)
    if r["route"] == "Pilot":
        original, compiled = pilot_check(w, r)
        require(digest(original) == digest(stage / paths["avatar"]), f"{i} unexpected pilot display")
        result["verifiedCompilerOutput"] = digest(compiled)
    receipt = read(w / "Build/RenderReports" / (i + ".json"))
    require(receipt["id"] == i and receipt["unity"] == "6000.5.7f1" and receipt["renderer"] == "embedded"
            and receipt["toon"] == f"CharacterBridge/Role/{i}/Toon"
            and receipt["portrait"] == f"CharacterBridge/Role/{i}/Portrait"
            and not receipt["dependencies"] and not receipt["unavailable"], f"{i} receipt")
    require(set(src["files"]) == {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()},
            f"{i}: unexpected or missing files")
    for name, expected in src["files"].items():
        if name not in paths.values() or name == paths.get("actions"):
            require(digest(stage / name) == expected, f"{i}: changed data {name}")
    for key, name in paths.items():
        file = stage / name
        unity6(file)
        proof = {"sha256": digest(file)}
        if key != "actions":
            require(digest(raw / (key + ".bundle")) == src["files"][name], f"{i} changed reference {name}")
            original = read(raw / (key + ".json"))
            current, texts = extract(file)
            if key == "avatar":
                desc = "assets/characterbridge.json"
                for meta in (original, current):
                    del meta["texts"][desc]
                package = json.loads(texts[desc])
                require(package["id"] == i and package["sdkVersion"] == receipt["sdkVersion"] == "0.9.0"
                        and package["minimumClient"] == receipt["minimumClient"] == "0.9.0"
                        and proof["sha256"].upper() == receipt["bundleSHA256"], f"{i} mismatched contract")
                result["features"] = package["requiredFeatures"]
                verify_upgrades(r, raw, original, current, texts)
                write(w / "Proof" / i / "profile.json", json.loads(texts[f"assets/output/{i.lower()}/characterprofile.json"]))
            same_fields(original, current, f"{i} {name}")
            proof["textures"] = len(current["textures"])
            proof.update(compare(raw / (key + ".bundle"), file, i + "/" + key, r, key))
        result["files"][key] = proof
    return result


def host_catalog(root, roles):
    """Match Unity's serialized-file namespace, independently of SPT paths."""
    catalog = {}
    for role in roles:
        stem = role["id"].lower()
        paths = bundles(role)
        for part in HOSTS:
            file = root / ("Volcano-" + role["id"]) / paths[part]
            unity6(file)
            env = UnityPy.load(str(file))
            archive, = env.files.values()
            cab, = (key for key in archive.files if re.fullmatch("CAB-[0-9a-f]{32}", key))
            require(cab not in catalog, f"Serialized file collision {cab}: {catalog.get(cab)}, {file}")
            info, = (obj.read() for obj in env.objects if obj.type.name == "AssetBundle")
            require(info.m_AssetBundleName == f"{stem}_{part}.bundle", f"Shared or wrong build name: {file}")
            catalog[cab] = file.relative_to(root).as_posix()
    return catalog


def verify(workspace, ids):
    selected = ids.split(",") if ids else [r["id"] for r in ROLES]
    require(len(set(selected)) == len(selected) and set(selected) <= {r["id"] for r in ROLES}, "Unknown selection")
    rows = [r for r in ROLES if r["id"] in selected]
    catalog = host_catalog(workspace / "ServerStage/SPT_Runtime/user/mods", rows)
    print("HOST CATALOG PASS", len(catalog), flush=True)
    for r in ROLES:
        i = r["id"]
        if i in selected:
            result = audit(workspace, r)
            write(workspace / "Proof" / i / "parity.json", result)
            print("PARITY PASS", i, result["files"]["avatar"], flush=True)


if __name__ == "__main__":
    args = argparse.ArgumentParser()
    args.add_argument("workspace", type=Path)
    args.add_argument("--ids")
    args.add_argument("--select-pilots", action="store_true")
    options = args.parse_args()
    if options.select_pilots:
        select_pilots(options.workspace)
    else:
        verify(options.workspace, options.ids)
