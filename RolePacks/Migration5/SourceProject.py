"""Produce a self-contained SDK + editable Unity 6 project, then check a clean rebuild."""
import argparse
import hashlib
import json
import re
import shutil
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

from Cards import checked_cards
from Prepare import HERE, ROLES, bundles, check_path, digest, extract, metadata, read, require, write
from Verify import compare, shader_payload, unity6

SDK = HERE.parents[1] / "SDK"
ASSET = "SDK/Unity/Assets/"
EXTENSIONS = {".asset", ".mat", ".prefab", ".meta", ".json", ".bytes", ".enabled", ".shader",
              ".cginc", ".hlsl", ".hdr", ".png", ".tga"}
NAMES = {"cbhands.json": ("handprofile.json",), "cbequipment.json": ("equipmentprofile.json",),
         "cbperformance.json": ("performance.json", "cbperformance.json"),
         "rolesettings.json": ("rolesettings.json", "artsettings.json", "endfieldsettings.json", "veilsettings.json")}


def safe(key):
    require(key and not re.search(r"[\\:\x00-\x1f]", key) and not any(
        x in ("", ".", "..") or x.endswith((" ", ".")) for x in key.split("/")), f"Invalid path: {key!r}")
    return key


def add(sources, name, item):
    safe(name)
    if isinstance(item, Path):
        require(check_path(item).is_file(), f"Not a file: {item}")
    require(name not in sources, f"Duplicate source {name}")
    sources[name] = item


def sdk_files(sources):
    index = check_path(SDK / "SHA256SUMS.txt")
    add(sources, "SDK/SHA256SUMS.txt", index)
    for row in index.read_text("utf-8-sig").splitlines():
        sha, rel = row.split("  ", 1)
        require(re.fullmatch("[0-9a-fA-F]{64}", sha) and not rel.lower().endswith(
            (".dll", ".exe", ".bundle", ".zip")), f"Unexpected SDK input {rel}")
        path = check_path(SDK / safe(rel))
        data = path.read_bytes()
        if hashlib.sha256(data).hexdigest() != sha.lower():
            require(b"\x00" not in data, f"Changed SDK input {rel}")
            data = data.decode("utf-8").replace("\r\n", "\n").encode()
            require(hashlib.sha256(data).hexdigest() == sha.lower(), f"Changed SDK input {rel}")
        add(sources, "SDK/" + rel, data)
        if rel.startswith("CharacterBridge-Licenses/"):
            add(sources, rel, data)
    for rel in ("LICENSE", "AUTHORS.md", "THIRD_PARTY.md", "Build.ps1", "RolePacks/Role.props",
                "RolePacks/LICENSE.md", "RolePacks/README.md"):
        add(sources, rel, SDK.parent / rel)
    ids = sources["SDK/Tools/RoleExtensions.txt"].decode("utf-8-sig").splitlines()
    require(len(set(ids)) == len(ids) == 8 and set(ids) <= {r["id"] for r in ROLES}, "Unexpected extension set")
    for i in ids:
        root = check_path(HERE.parent / i)
        for file in root.iterdir():
            if file.suffix in (".cs", ".csproj") or file.name in (
                    "Unity6Includes.json", "ShadowFilterV1.json", "OrbitVisible.shaderpass", "PairedDepth.shaderpass"):
                add(sources, f"RolePacks/{i}/{file.name}", file)
        for resource in ET.parse(check_path(root / "Role.csproj")).iter("EmbeddedResource"):
            rel = safe(resource.attrib["Include"])
            require(rel.endswith(".json"), f"Review resource {i}/{rel}")
            add(sources, f"RolePacks/{i}/{rel}", root / rel)
        if (root / "Brow").exists():
            for rel in ("Brow/README.md", "Brow/RetireCards.cs.inc", "Brow/Socket.cginc"):
                add(sources, f"RolePacks/{i}/{rel}", root / rel)


def tree(sources, src, target):
    add(sources, target + ".meta", src.with_suffix(".meta"))
    for item in sorted(check_path(src).iterdir()):
        name = target + "/" + item.name
        if check_path(item).is_dir():
            tree(sources, item, name)
        elif item.suffix == ".meta":
            require(item.with_suffix("").exists(), f"Orphan metadata {item}")
        else:
            require(item.suffix.lower() in EXTENSIONS, f"Unexpected asset {item}")
            add(sources, name, item)
            add(sources, name + ".meta", Path(str(item) + ".meta"))


def active(w, i):
    root = check_path(w / "Unity/Assets/Port" / i)
    marker = check_path(w / "Build/RolePort" / i / "Source.txt")
    if marker.exists():
        value = marker.read_text("utf-8-sig").strip()
        require(re.fullmatch("Assets/Port/" + re.escape(i) + "/[a-f0-9]{8}", value), f"Invalid source {value}")
        return check_path(w / "Unity" / value)
    # Early pilot builds predate the active source marker. Never rely on timestamps.
    folders = [p for p in root.iterdir() if p.is_dir() and re.fullmatch("[a-f0-9]{8}", p.name)]
    require(len(folders) == 1, f"Ambiguous source for {i}: {folders}")
    return check_path(folders[0])


def address(role, part, src, key):
    i = role["id"]
    leaf = Path(safe(key)).name
    if leaf in ("toon.shader", "portrait.shader"):
        directory = {"Style": "CBGenerated/Roles/" + i,
                     "Zenless": "CBGenerated/Zenless40/" + i}.get(role["route"], f"Recipes/{i}/Private")
        return f"Assets/{directory}/{leaf.capitalize()}"
    if leaf.endswith(".prefab"):
        matches = list(src.glob("*.prefab"))
    else:
        matches = [t for t in src.iterdir() if t.name.lower() in NAMES.get(leaf, (leaf,))]
    require(len(matches) == 1, f"{i}/{part}: ambiguous asset for {key}, {matches}")
    return f"Assets/Port/{i}/{part}/{matches[0].name}"


def assets(sources, w):
    root = check_path(w / "Unity/Assets")
    require(not (root.parent / "Temp/UnityLockfile").exists(), "Active Unity session")
    for name in ("Recipes", "Sources", "NTEMaps", "ExternalMaps"):
        tree(sources, root / name, ASSET + name)
    # Keep SDK/Draft untouched. Include only compiled role dependencies.
    for name in ("Modules", "Roles", "Zenless40", "Wave25"):
        tree(sources, root / "CBGenerated" / name, ASSET + "CBGenerated/" + name)
    add(sources, ASSET + "Port.meta", root / "Port.meta")
    roster = []
    for r in ROLES:
        i = r["id"]
        src = active(w, i)
        target = ASSET + "Port/" + i
        add(sources, target + ".meta", src.parent.with_suffix(".meta"))
        # Retain the authoring inputs used by the SDK shader generators. These
        # are normalized material descriptions, never paths to external PMX files.
        add(sources, f"SDK/Input/{i}/source.json", w / "Input" / i / "source.json")
        if (w / "Input" / i / "Performance.json").is_file():
            perf, = [t for t in (src / "avatar").glob("*.json") if t.name.lower() in NAMES["cbperformance.json"]]
            add(sources, f"SDK/Input/{i}/Performance.json", perf)
        base = check_path(w / "ServerStage/SPT_Runtime/user/mods" / ("Volcano-" + i))
        receipt = read(w / "Proof" / i / "parity.json")
        require(receipt["id"] == i, f"Unexpected receipt {i}")
        for item in base.rglob("*"):
            rel = item.relative_to(base).as_posix()
            if check_path(item).is_file() and metadata(rel):
                add(sources, f"SDK/PortTemplates/{i}/{rel}", item)
        parts = []
        for part, filename in bundles(r).items():
            require(receipt["files"][part]["sha256"] == digest(check_path(base / filename)), f"Unverified {filename}")
            if part == "actions":
                unity6(base / filename)
                add(sources, f"SDK/PortTemplates/{i}/{filename}", base / filename)
                continue
            tree(sources, src / part, target + "/" + part)
            keys = read(w / "Raw" / i / (part + ".json"))["addresses"]
            fields = [{"key": k, "file": address(r, part, src / part, k)} for k in keys]
            for f in fields:
                require("SDK/Unity/" + f["file"] in sources, f"Missing {f['file']}")
            parts.append({"name": part, "target": filename, "assets": fields,
                          "host": f"Volcano/{i}Dawn" if r.get("dawn") else "CharacterBridge/Host"})
        roster.append({"id": i, "parts": parts})
        print("SOURCE", i, src.name, flush=True)
    require(len(roster) == len({r["id"] for r in roster}) == 20, "Role set")
    add(sources, ASSET + "Port/Roles.json", (json.dumps({"roles": roster}, indent=2) + "\n").encode())
    add(sources, ASSET + "Port/Roles.json.meta", b"fileFormatVersion: 2\nguid: 70b5186df6044c5d95967ec65591cab0\nTextScriptImporter:\n  externalObjects: {}\n")
    add(sources, ASSET + "Editor/PortedRoleBuilder.cs", HERE / "Studio/PortedRoleBuilder.cs")
    add(sources, ASSET + "Editor/RoleHostCatalog.cs", HERE / "Editor/RoleHostCatalog.cs")
    add(sources, ASSET + "Editor/RoleCardBaker.cs", HERE / "Studio/RoleCardBaker.cs")
    add(sources, ASSET + "Editor/RoleCardBaker.cs.meta", b"fileFormatVersion: 2\nguid: 8d26f0694041447f9148ebafa95bd2ea\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n")
    add(sources, ASSET + "Editor/RoleHostCatalog.cs.meta", b"fileFormatVersion: 2\nguid: 210d1748fd2443a19ce1b784b16f457e\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n")
    add(sources, ASSET + "Editor/PortedRoleBuilder.cs.meta", b"fileFormatVersion: 2\nguid: 286c767685c94cdcbfd171fff8c9e12c\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n")
    add(sources, "README.md", HERE / "Studio/README.md")


def materialize(w, archive, dest):
    require(not check_path(dest).exists() and not check_path(archive).exists(), "Only new project paths are allowed")
    sources = {}
    sdk_files(sources)
    assets(sources, w)
    require(len({p.casefold() for p in sources}) == len(sources), "Case collision")
    require(not any("urara" in p.lower() or "乌拉拉" in p for p in sources), "Unrequested role")
    archive.parent.mkdir(parents=True, exist_ok=True)
    proof = {}
    with zipfile.ZipFile(archive, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=3) as z:
        for key, item in sorted(sources.items()):
            data = item if isinstance(item, bytes) else check_path(item).read_bytes()
            proof[key] = hashlib.sha256(data).hexdigest()
            z.writestr(key, data)
        manifest = "".join(f"{h}  {k}\n" for k, h in proof.items()).encode()
        z.writestr("Source.sha256", manifest)
    # Reopen and use exactly the files from the deliverable, including binary Unity assets.
    dest.mkdir(parents=True, exist_ok=False)
    with zipfile.ZipFile(archive) as z:
        require(z.namelist() == [*proof, "Source.sha256"] and z.read("Source.sha256") == manifest, "Archive index")
        for key, h in proof.items():
            out = check_path(dest / safe(key))
            out.parent.mkdir(parents=True, exist_ok=True)
            with z.open(key) as src, out.open("xb") as target:
                shutil.copyfileobj(src, target, 1 << 20)
            require(digest(out) == h, f"Damaged source {key}")
        (dest / "Source.sha256").write_bytes(manifest)
    print("SOURCE ARCHIVE PASS", len(proof), digest(archive), flush=True)


def check_rebuild(w, roles):
    require({x.name for x in roles.iterdir()} == {r["id"] for r in ROLES}, "Incomplete rebuild")
    results = {}
    for r in ROLES:
        i = r["id"]
        original = w / "ServerStage/SPT_Runtime/user/mods" / ("Volcano-" + i)
        hashes = {}
        for part, rel in bundles(r).items():
            rebuilt = check_path(roles / i / rel)
            unity6(rebuilt)
            if part == "actions":
                require(digest(rebuilt) == digest(original / rel), f"Changed actions {i}")
            else:
                stem = i.lower() if part == "avatar" else i.lower() + "_" + part
                compiled = w / "Build/RolePort" / i / (stem + ".bundle")
                key = i + "/" + part
                unity6(compiled)
                compare(compiled, rebuilt, key, {}, part)
                require(extract(compiled) == extract(rebuilt), f"{key}: texture, text or address drift")
                require(shader_payload(compiled) == shader_payload(rebuilt), f"{key}: shader drift")
            hashes[part] = digest(rebuilt)
            if part != "actions":
                require(hashes[part] == digest(compiled), f"{key}: non-reproducible UnityFS output")
        files = {f.relative_to(original).as_posix(): digest(f) for f in original.rglob("*")
                 if f.is_file() and metadata(f.relative_to(original).as_posix())}
        copied = {f.relative_to(roles / i).as_posix(): digest(f) for f in (roles / i).rglob("*")
                  if f.is_file() and f.suffix != ".bundle"}
        require(copied == files, f"{i} role data mismatch")
        cards = checked_cards(roles.parent / "Portraits", r, roles / i / bundles(r)["avatar"])
        hashes["previews"] = {path.name: sha for path, sha in cards.values()}
        results[i] = hashes
        print("REBUILD VERIFIED", i, flush=True)
    write(roles.parent / "Rebuilt.json", results)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("workspace", type=Path)
    mode = cli.add_subparsers(dest="mode", required=True)
    build = mode.add_parser("archive")
    build.add_argument("archive", type=Path)
    build.add_argument("project", type=Path)
    mode.add_parser("check").add_argument("roles", type=Path)
    opts = cli.parse_args()
    if opts.mode == "archive":
        materialize(check_path(opts.workspace), opts.archive, opts.project)
    else:
        check_rebuild(check_path(opts.workspace), check_path(opts.roles))
