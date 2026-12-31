"""Check and combine individually verified 5.0 role archives for local use."""
import argparse
import hashlib
import html
import json
import re
import subprocess
import zipfile
from contextlib import nullcontext
from pathlib import Path

from Cards import PORTRAITS, SLOTS, checked_cards
from Prepare import HERE, ROLES, bundles, check_path, copy, digest, metadata, read, require, write
from SourceProject import SDK, safe
from Verify import shader_payload, unity6

SERVER = "SPT_Runtime/user/mods/CharacterBridge.Server/Roles/"
CLIENT = "BepInEx/plugins/CharacterBridge/Roles/"
NOTICE = "CharacterBridge-Licenses/"
MULTI = "CB-Roles-5.0-20.zip"
CORE = "CB-Client-5.0-Preview.zip"
PLUGIN = "BepInEx/plugins/CharacterBridge/"
PROJECT = "CB-Models-Shaders-Unity6.zip"
LEGACY_COMMIT = "fd2d39a0b66a05e521c6339158fd0f140eb9e8c9"
GAME_ROLES = "ServerStage/SPT_Runtime/user/mods"
LABELS = ("HAND VOLUME", "HAND SCALE PASS", "HAND SAMPLE PASS", "PALM REBIND PASS",
          "BODY PROBE PASS", "EYE SIGNALS PASS", "PORTRAIT OVERVIEW PASS", "PLAYBACK PASS",
          "WORLD DANCE LIGHT PASS", "WORLD WEATHER PASS", "WORLD LATE IK PASS",
          "PREVIEW LATE POSE PASS", "WORKSHOP FIRST CAMERA PASS", "PREVIEW HEAD SCALE PASS")


def hexdigest(data):
    return hashlib.sha256(data).hexdigest()


def lines(file):
    return check_path(file).read_text("utf-8-sig", errors="replace").splitlines()


def sums(path):
    results = {}
    for row in lines(path):
        sha, rel = row.split("  ", 1)
        require(re.fullmatch("[0-9a-fA-F]{64}", sha) and rel not in results, f"Invalid manifest entry {rel}")
        results[safe(rel)] = sha.lower()
    return results


def put_sums(path, items):
    path.write_bytes("".join(f"{sha}  {name}\n" for name, sha in sorted(items.items())).encode())


def shader_index(args):
    """Track every legacy SDK shader path and the actual compiled role passes."""
    git = ["git", "-c", "safe.directory=" + SDK.parent.as_posix(), "-C", str(SDK.parent)]
    files = subprocess.run([*git, "ls-tree", "-r", "-z", "--name-only", LEGACY_COMMIT, "--", "SDK"],
                           capture_output=True, check=True).stdout.decode().split("\x00")
    suffixes = (".cginc", ".shader", ".hlsl", ".compute", ".glsl", ".shaderpass")
    old = sorted(f for f in files if f.endswith(suffixes))
    templates = sorted(f for f in files if f.startswith("SDK/Unity/ShaderSources/") and f.endswith(".txt"))
    current = {"SDK/" + k: h for k, h in sums(args.project / "SDK/SHA256SUMS.txt").items()}
    require(len(old) == 139 and len(templates) == 5 and set(old + templates) <= current.keys(),
            "Incomplete legacy SDK shader inventory")
    paths = old + templates
    # Read the old source as data. No checkout, execution or overwrite of the new SDK.
    stream = subprocess.run([*git, "cat-file", "--batch"], check=True, capture_output=True,
                            input="".join(f"{LEGACY_COMMIT}:{k}\n" for k in paths).encode()).stdout
    history = []
    pos = 0
    for key in paths:
        header = stream.index(b"\n", pos)
        _, kind, length = stream[pos:header].split()
        require(kind == b"blob", key)
        pos = header + 1
        data = stream[pos:pos + int(length)]
        pos += len(data) + 1
        sha = hexdigest(data)
        require(digest(args.project / key) == current[key], f"SDK source edited on import {key}")
        history.append({"file": key, "legacy": sha, "sdk": current[key],
                        "status": "preserved" if sha == current[key] else "current SDK"})
    require(pos == len(stream), "Ambiguous git output")
    table = read(args.project / "SDK/Unity/Assets/Port/Roles.json")["roles"]
    roster = {r["id"]: r for r in table}
    require(len(table) == len(roster) == 20, "Studio shader roster")
    roles = {}
    for r in ROLES:
        i = r["id"]
        base = args.export / "Roles" / i
        info = {}
        for piece in roster[i]["parts"]:
            part, rel = piece["name"], piece["target"]
            require(bundles(r)[part] == rel, f"Studio target {i} {part}")
            payload = shader_payload(base / rel)
            require(payload == shader_payload(args.rebuilt / i / rel), f"Compiled shader mismatch {i} {part}")
            if part == "avatar":
                ref = {f"CharacterBridge/Role/{i}/{Path(item['key']).stem.capitalize()}": item["file"]
                       for item in piece["assets"] if item["key"].endswith(".shader")}
                require(len(ref) == 2, f"Incomplete role shader pair {i}")
            else:
                ref = {piece["host"]: f"Assets/Recipes/{i}/Dawn.shader" if r.get("dawn") else "Assets/Host.shader"}
            require(ref.keys() == payload.keys(), f"Wrong compiled shader set {i}/{part}")
            info[part] = [{"name": name, "file": file, "source": digest(args.project / "SDK/Unity" / file),
                           "compiled": hexdigest(payload[name])} for name, file in sorted(ref.items())]
        roles[i] = info
    return {"reference": LEGACY_COMMIT, "legacyShaderFiles": len(old), "templateFiles": len(templates),
            "additionalSdkShaders": sorted(k for k in current if k.endswith(suffixes) and k not in old),
            "sdkFiles": history, "roles": roles}


def logs(folder):
    result = {}
    for stem in ("Run", "Rifles", "Props", "Wrists"):
        log = lines(folder / (stem + ".log"))
        require("INTERACTION complete" in log and "Exiting batchmode successfully now!" in log, f"Unfinished {stem}")
        result[stem] = log
    return result


def evidence(log, i):
    result = []

    def record(name, stem="Run", extra=""):
        start = f"{name} {i}" + extra
        matches = [row for row in log[stem] if row == start or row.startswith(start + " ")]
        require(len(matches) == 1, f"Incomplete or repeated test {stem}/{start}")
        result.append(matches[0])

    for name in LABELS:
        record(name)
    require(f"PORTRAIT OVERVIEW PASS {i} residual=0" in result and f"BODY PROBE PASS {i} frames=31" in result,
            "Missing portrait restoration or body proof " + i)
    for hz in (30, 60, 120):
        for key, group in (("RIFLE", "Rifles"), ("PREVIEW INSPECT PASS", "Rifles"), ("PROPS", "Props")):
            record(key, group, f" hz={hz}")
    record("WRIST", "Wrists")
    return result


def matches_integration(args):
    fixture = check_path(Path(lines(args.export / "Registration.txt")[0]))
    require(fixture.parent.resolve() == (SDK / "Build").resolve() and re.fullmatch(
            r"Registration5-[a-f0-9]{32}", fixture.name), "Use the export's registration fixture")
    server = lines(fixture / "registration.log")
    discovery = lines(fixture / "discovery.log")
    summary = [s for s in server if s.startswith("PASS ")]
    for r in ROLES:
        i = r["id"]
        entry = f"[CharacterBridge.Server] {i} bundles={len(bundles(r))} [Volcano.{i}] Customizations 6/6, Ragman offers 2/2."
        require(entry in server, "Missing registration " + i)
        summary.append(entry)
    for faction in ("Usec", "Bear"):
        require(f"PASS {faction} 10 SPT GetTraderSuits responses stable, 40 custom offers exactly once" in server
                and f"PASS {faction} workshop routes, selection rejection, outfit and voice disk readback" in server,
                "SPT route " + faction)
    require("PASS duplicate registration rejected without changes" in server and
            "PASS 101 SPT bundles with CRC, size and dependencies" in server, "Missing SPT bundle checks")
    end = "PASS SPTushonka manifest, cache recovery, isolation, cancellation and restart"
    previews = "PASS preview cards 20 roles 60 sprites"
    require(previews in discovery, "Missing avatar/preview integrity checks")
    summary.append(previews)
    require(end in discovery, "Missing client discovery checks")
    summary.append(end)
    return summary


def proof(args, r, log, modules, grip, rebuilt, package):
    i = r["id"]
    root = args.workspace / "Proof" / i
    out = args.output / "Proof" / i
    values = read(root / "parity.json")
    validation = args.workspace / "Build/Validation" / (i + ".json")
    render = args.workspace / "Build/RenderReports" / (i + ".json")
    quality, shader = read(validation), read(render)
    require(values["id"] == quality["role"] == shader["id"] == i and quality["passed"] and not quality["error"],
            f"Missing quality proof {i}")
    require(shader["unity"] == "6000.5.7f1" and shader["renderApi"] == 2 and shader["renderer"] == "embedded" and
            not shader["unavailable"] and shader["bundleSHA256"].lower() == values["files"]["avatar"]["sha256"] and
            all(shader[p.lower()] == f"CharacterBridge/Role/{i}/{p}" for p in ("Toon", "Portrait")),
            "Render contract " + i)
    tests = args.pilots if r["route"] == "Pilot" else args.models
    for part, rel in bundles(r).items():
        expected = values["files"][part]["sha256"]
        require(package[SERVER + i + "/" + rel] == expected, "Changed pack " + i + "/" + part)
        for base in (tests, args.modules):
            require(digest(base / GAME_ROLES / ("Volcano-" + i) / rel) == expected, f"Test artifact changed {i}/{part}")
        file = args.rebuilt / i / rel
        require(rebuilt[i][part] == digest(file), "Changed rebuild " + i + "/" + part)
    stock = evidence(log, i)
    extra = evidence(modules, i)
    samples = [x for x in grip if x.startswith(f"GRIP {i} hz=")]
    require(len(samples) == 15 and all(any(s.startswith(f"GRIP {i} hz={hz} strength={f} ") for s in samples)
            for hz in (30, 60, 120) for f in ("0.0", "1.0", "1.5", "2.0", "2.5")), "Grip tests " + i)
    plugin = CLIENT + i + "/LocalRole." + i + ".dll"
    if plugin in package:
        marker = ("MODULE MOUNTS PASS " if i == "Lumine" else "WORKSHOP EXTENSION PASS ") + i
        require(marker in modules["Run"], f"Unchecked extension {i}")
        extra.append(marker)
        if i == "Yvonne":
            require("MODULE CONFIG PASS Yvonne" in modules["Run"], "Missing configured spring")
            extra.append("MODULE CONFIG PASS Yvonne")
    copy(root / "parity.json", out / "parity.json")
    copy(root / "profile.json", out / "profile.json")
    copy(render, out / "render.json")
    copy(validation, out / "validation.json")
    for file in root.glob("*.png"):
        require(re.fullmatch("[A-Za-z0-9_-]+[.]png", file.name), "Unexpected image")
        copy(file, out / file.name)
    for name in ("Portrait", "Toon", "Outline"):
        require((out / (name + ".png")).is_file(), f"Missing {i} {name}")
    previews = {}
    for name, (file, sha) in checked_cards(args.export / "Portraits", r, args.export / "Roles" / i /
                                          bundles(r)["avatar"]).items():
        require(package[name] == sha, "Changed part preview " + name)
        previews[file.name] = sha
        if file.name in SLOTS:
            copy(file, out / file.name)
    refreshed = checked_cards(args.rebuilt.parent / "Portraits", r, args.rebuilt / i / bundles(r)["avatar"])
    require(rebuilt[i]["previews"] == {p.name: h for p, h in refreshed.values()}, "Changed studio previews " + i)
    write(out / "checks.json", {"id": i, "extensions": extra, "sdk": stock, "grip": samples,
                                "previews": previews, "rebuild": rebuilt[i]})
    return {"id": i, "label": r["label"], "plugin": plugin in package,
            "source": r["route"], "parts": values["files"], "unavailable": quality["unavailable"], "previews": previews,
            "renderer": {k: shader[k] for k in ("toon", "portrait", "renderApi", "unity", "sdkVersion")}}


def combine(args):
    archives = args.export / "Archives"
    manifest = sums(archives / "SHA256SUMS.txt")
    require(set(manifest) == {r["id"] + ".zip" for r in ROLES}, "Unexpected archive roster")
    extensions = lines(SDK / "Tools/RoleExtensions.txt")
    notices = SDK / NOTICE
    license_files = {NOTICE + f: digest(notices / f)
                     for f in [*sums(notices / "SHA256SUMS.txt"), "SHA256SUMS.txt"]}
    merged = {}
    # A source-only revision must preserve the exact, already installed ZIP.
    # Check its complete member list and payload hashes below as for a new ZIP.
    if args.installed_archive:
        copy(args.installed_archive, args.output / MULTI)
    with (nullcontext() if args.installed_archive else
          zipfile.ZipFile(args.output / MULTI, "x", zipfile.ZIP_STORED)) as combined:
        for r in ROLES:
            i = r["id"]
            name = i + ".zip"
            path = args.output / "Roles" / name
            copy(archives / name, path)
            require(digest(path) == manifest[name], f"Changed archive {name}")
            folder = args.export / "Roles" / i
            expected = dict(license_files)
            for name, (_, sha) in checked_cards(args.export / "Portraits", r, folder / bundles(r)["avatar"]).items():
                expected[name] = sha
            for f in folder.rglob("*"):
                if not check_path(f).is_file():
                    continue
                rel = f.relative_to(folder).as_posix()
                require(metadata(rel) or rel in bundles(r).values(), f"Unexpected input {f}")
                if rel.endswith(".bundle"):
                    unity6(f)
                expected[SERVER + i + "/" + rel] = digest(f)
            if i in extensions:
                dll = f"LocalRole.{i}.dll"
                expected[CLIENT + i + "/" + dll] = digest(args.export / "RolePacks" / i / "bin/Release/net10.0" / dll)
                expected[CLIENT + i + "/LICENSE.md"] = digest(args.export / "RolePacks/LICENSE.md")
            with zipfile.ZipFile(path) as src:
                require(len(src.namelist()) == len(expected) and set(src.namelist()) == expected.keys(), f"Zip data {i}")
                for key in src.namelist():
                    data = src.read(safe(key))
                    sha = hexdigest(data)
                    if key == SERVER + i + "/CharacterBridge.Server.json":
                        # PackExporter normalizes indentation for this one generated descriptor.
                        require(json.loads(data) == read(folder / "CharacterBridge.Server.json") ==
                                {"version": 1, "id": i}, f"Registration mismatch {i}")
                    else:
                        require(sha == expected[key], "Unexpected payload " + key)
                    if key in merged:
                        require(license_files.get(key) == merged[key] == sha, f"Collision {key}")
                    else:
                        merged[key] = sha
                        if combined is not None:
                            combined.writestr(key, data)
            print("PACKAGE", i, flush=True)
    require(len({k.lower() for k in merged}) == len(merged) and
            sum(k.endswith(".dll") for k in merged) == 8 and sum(k.endswith(".bundle") for k in merged) == 101 and
            sum(k.endswith(".png") for k in merged) == 60 and sum(k.endswith("/cards.txt") for k in merged) == 20,
            "Package file set")
    with zipfile.ZipFile(args.output / MULTI) as z:
        require(z.namelist() == list(merged), "Unexpected combined archive entries")
        for k, h in merged.items():
            require(hexdigest(z.read(k)) == h, f"Damaged {k}")
    put_sums(args.output / "Roles/SHA256SUMS.txt", manifest)
    put_sums(args.output / "Installed.sha256", merged)
    return merged


def live_catalog(export, package):
    """Match what the Unity process held open to the actual ZIP payload."""
    log = lines(export / "SDK/Catalog.log")
    checks = ["PORT CONCURRENT HOSTS PASS 80", "CATALOG PASS 20 roles 101 bundles 60 sprites"]
    order = [s.removeprefix("CATALOG DISPLAY PASS ") for s in log if s.startswith("CATALOG DISPLAY PASS ")]
    require(all(log.count(s) == 1 for s in checks) and
            order == ["Daniya", *(r["id"] for r in ROLES if r["id"] != "Daniya")],
            "Missing concurrent display, skin or thumbnail test")
    fingerprints = {}
    for line in log:
        if not line.startswith(("CATALOG FILE ", "CATALOG SPRITE ")):
            continue
        _, kind, sha, path = line.split(" ", 3)
        name = (SERVER if kind == "FILE" else PORTRAITS) + safe(path)
        require(name not in fingerprints, "Duplicate live asset " + name)
        fingerprints[name] = sha
    require(len(fingerprints) == 161 and
            fingerprints == {k: h for k, h in package.items() if k.endswith((".bundle", ".png"))},
            "Live catalog differs from packaged assets")
    return {"order": order, "checks": checks, "sha256": fingerprints}


def client_update(args):
    path = args.client
    require(path.parent.parent.resolve() == (SDK / "Build/Packages").resolve() and
            sums(path.parent / "SHA256.txt").get(path.name) == digest(path), "Unverified client package")
    notices = SDK / NOTICE
    expected = {NOTICE + f: digest(notices / f) for f in [*sums(notices / "SHA256SUMS.txt"), "SHA256SUMS.txt"]}
    for dll in ("CharacterBridge.dll", "CharacterBridge.API.dll"):
        expected[PLUGIN + dll] = digest(SDK / "Tests/IL2CPP/bin/Release/net10.0" / dll)
    with zipfile.ZipFile(path) as src:
        require(len(src.namelist()) == len(expected) and set(src.namelist()) == expected.keys(),
                "Supply the verified -CoreOnly client ZIP")
        for name, sha in expected.items():
            require(hexdigest(src.read(name)) == sha, "Unexpected client file " + name)
    copy(path, args.output / CORE)
    require(digest(path) == digest(args.output / CORE), "Damaged client package")


def gallery(out, records):
    cards = []
    for r in records:
        i, label, data = r["id"], html.escape(r["label"]), r["parts"]["avatar"]
        require(re.fullmatch("[A-Za-z][A-Za-z0-9]*", i), "Unsafe ID")
        addon = " · 独立扩展" if r["plugin"] else ""
        hint = "、".join(r["unavailable"])
        note = "未提供的可选表情通道为 " + html.escape(hint) if hint else "可选表情通道齐全"
        cards.append(f"""<article data-id="{i}">
<div class="identity"><span>{i}</span><span>{len(r['parts'])} 个资源包{addon}</span></div>
<a class="shot" href="Proof/{i}/head.png"><img src="Proof/{i}/head.png" width="512" height="512" loading="lazy" alt="{label} 头像"></a>
<h2>{label}</h2><p>{data['vertices']:,} 顶点 · {data['slots']} 材质槽 · {data['blendShapes']} 形态键</p>
<div class="links"><a href="Roles/{i}.zip">角色包</a><a href="Proof/{i}/render.json">Shader</a><a href="Proof/{i}/checks.json">测试</a></div>
<details><summary>模型记录</summary><p>{note}</p><a href="Proof/{i}/validation.json">SDK 校验</a>　<a href="Proof/{i}/parity.json">迁移比对</a></details></article>""")
    template = (HERE / "Gallery.html").read_text("utf-8")
    require(template.count("<!--ROLES-->") == 1, "Invalid gallery template")
    (out / "index.html").write_text(template.replace("<!--ROLES-->", "\n".join(cards)), encoding="utf-8")


def publish(args):
    require(not args.output.exists() and len(ROLES) == 20 and not any(r["id"] == "Urara" for r in ROLES), "Output or roster")
    project = args.project.with_suffix(".zip")
    require(digest(project) == args.project_sha.lower(), "Unverified source project")
    for log in (args.workspace / "Verify.log", args.project / "SDK/ProjectBuild.log"):
        require(lines(log).count("PORT CONCURRENT HOSTS PASS 80") == 1, "Missing host coexistence test " + str(log))
    decoded = lines(args.export / "SDK/Cards.log")
    require("CARD BATCH PASS 20" in decoded and all(decoded.count("CARD DECODE PASS " + r["id"]) == 1 for r in ROLES),
            "Missing native sprite decode or teardown tests")
    require(lines(args.project / "SDK/ProjectCheck.log").count("PORT PROJECT PASS 20") == 1 and
            lines(args.project / "SDK/ProjectBuild.log").count("PORT PROJECT BUILD PASS 20") == 1 and
            args.rebuilt.resolve().is_relative_to((args.project / "SDK/Build").resolve()), "Wrong project")
    rebuilt = read(args.rebuilt.parent / "Rebuilt.json")
    grip = lines(args.grip)
    require("GRIP PASS 20" in grip, "Incomplete grip test")
    standard = {"Pilot": logs(args.pilots), "Other": logs(args.models)}
    modules = logs(args.modules)
    server = matches_integration(args)
    shaders = shader_index(args)
    args.output.mkdir(parents=True, exist_ok=False)
    client_update(args)
    package = combine(args)
    catalog = live_catalog(args.export, package)
    receipts = []
    for r in ROLES:
        log = standard["Pilot" if r["route"] == "Pilot" else "Other"]
        receipts.append(proof(args, r, log, modules, grip, rebuilt, package))
    gallery(args.output, receipts)
    write(args.output / "Roles.json", receipts)
    write(args.output / "Proof/registration.json", server)
    write(args.output / "Proof/visibility.json", catalog)
    write(args.output / "Proof/shaders.json", shaders)
    copy(project, args.output / PROJECT)
    require(digest(args.output / PROJECT) == args.project_sha.lower(), "Damaged source project")
    copy(HERE / "Install.md", args.output / "README.md")
    put_sums(args.output / "SHA256SUMS.txt", {p.relative_to(args.output).as_posix(): digest(p)
                                            for p in args.output.rglob("*") if p.is_file()})
    print("PUBLISH PASS", len(receipts), digest(args.output / MULTI), flush=True)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    for key in ("workspace", "export", "client", "project", "rebuilt", "pilots", "models", "modules", "grip", "output"):
        cli.add_argument("--" + key, required=True, type=lambda x: check_path(Path(x).absolute()))
    cli.add_argument("--project-sha", required=True)
    cli.add_argument("--installed-archive", type=Path)
    publish(cli.parse_args())
