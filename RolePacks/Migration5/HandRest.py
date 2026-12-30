"""Recover the SDK's CBH1 input, not a fitted or approximated hand.

The 4.1 author exported a subset of the original triangles, in original winding
order, before retargeting the host. Some early exporters renumbered vertices.
Use complete UV triangles and shared indices to find one injective map. For
ambiguous, repeated UV islands also use the original arm partition rule.
"""
import collections
import math
import struct

import UnityPy


def check(condition, why):
    if not condition:
        raise ValueError(why)


def surface(path):
    env = UnityPy.load(str(path))
    obj, = [o for o in env.objects if o.type.name == "Mesh"]
    return env, obj.read_typetree()


def channel(mesh, index, fmt):
    data = mesh["m_VertexData"]
    table, count = data["m_Channels"], data["m_VertexCount"]
    info = table[index]
    unpack = struct.Struct("<" + fmt)
    check(info["format"] == (10 if fmt.endswith("i") else 0) and
          info["dimension"] * 4 >= unpack.size, f"Invalid channel {index}")

    def stride(stream):
        active = [c for c in table if c["stream"] == stream and c["dimension"]]
        check(active and all(c["format"] in (0, 10) for c in active), f"Unexpected format in stream {stream}")
        return max(c["offset"] + 4 * c["dimension"] for c in active)

    start = sum((stride(s) * count + 15) & ~15 for s in range(info["stream"])) + info["offset"]
    step = stride(info["stream"])
    return [unpack.unpack_from(data["m_DataSize"], start + step * j) for j in range(count)]


def triangles(mesh):
    buf = bytes(mesh["m_IndexBuffer"])
    for slot in mesh["m_SubMeshes"]:
        check(slot["topology"] == 0 and slot["indexCount"] % 3 == 0 and slot["baseVertex"] == 0,
              "Unexpected triangle layout")
        size = "I" if mesh["m_IndexFormat"] else "H"
        ids = struct.unpack_from("<" + size * slot["indexCount"], buf, slot["firstByte"])
        yield from zip(ids[::3], ids[1::3], ids[2::3])


def arm_vertices(env, mesh, profile, paths):
    # Same >60% weighted membership as Author/prepare.py, projected onto
    # the 52 joint names by walking the actual serialized skeleton.
    skin, = [o.read() for o in env.objects if o.type.name == "SkinnedMeshRenderer"]
    objects = {o.path_id: o.peek_name() for o in env.objects if o.type.name == "GameObject"}
    nodes = {o.path_id: o.read() for o in env.objects if o.type.name == "Transform"}
    names = {k: objects[t.m_GameObject.path_id] for k, t in nodes.items()}
    drivers = {row["source"]: row["driver"] for row in profile["joints"]}
    arm_names = {s.split("/")[-1] for s in paths}
    active = []
    for bone in skin.m_Bones:
        parent = bone.path_id
        seen = set()
        while parent and names[parent] not in drivers:
            check(parent not in seen, "Cycle in source skeleton")
            seen.add(parent)
            parent = nodes[parent].m_Father.path_id
        active.append(drivers.get(names.get(parent)) in arm_names)
    return {i for i, (weights, indices) in enumerate(zip(channel(mesh, 12, "4f"), channel(mesh, 13, "4i")))
            if sum(w for w, bone in zip(weights, indices) if active[bone]) > .6}


def subsequence(choices, reverse=False):
    """Bounds on an order-preserving match, never a nearest-neighbour guess."""
    prev = math.inf if reverse else -1
    result = []
    for values in reversed(choices) if reverse else choices:
        valid = [x for x in values if (x < prev if reverse else x > prev)]
        check(valid, "No order-preserving match")
        prev = max(valid) if reverse else min(valid)
        result.append(prev)
    return result[::-1] if reverse else result


def narrow(choices):
    low, high = subsequence(choices), subsequence(choices, True)
    for ix, current in enumerate(choices):
        current.difference_update([val for val in current if val < low[ix] or val > high[ix]])


def match(large, small, a, b, rule, arm):
    ordered = rule != "renumbered"
    check(rule in ("renumbered", "ordered", "partition", "projected", "seams"), "Unknown hand mapping")
    if rule == "partition":
        large = [t for t in large if arm.issuperset(t)]
        check(len(large) == len(small), "Incomplete hand partition")
    uv = collections.defaultdict(set)
    for k, value in enumerate(a):
        uv[value].add(k)
    choices = [set(uv[value]) for value in b]
    if ordered:
        narrow(choices)
    if rule == "projected":
        for current in choices:
            if len(current) > 1 and current & arm:
                current.intersection_update(arm)

    lookup = collections.defaultdict(list)
    for index, tri in enumerate(large):
        lookup[tuple(a[k] for k in tri)].append(index)
    faces = []
    for tri in small:
        matches = {n for n in lookup[tuple(b[k] for k in tri)]
                   if all(x in choices[k] for k, x in zip(tri, large[n]))}
        check(matches, f"Unmatched hand triangle {tri}")
        faces.append(matches)
    if rule != "seams":
        narrow(faces)

    while True:
        size = sum(map(len, choices))
        for tri, candidates in zip(small, faces):
            valid = [large[j] for j in candidates if all(x in choices[k] for k, x in zip(tri, large[j]))]
            check(valid, f"Contradictory topology at {tri}")
            for k, column in zip(tri, zip(*valid)):
                choices[k].intersection_update(column)
        used = {next(iter(x)) for x in choices if len(x) == 1}
        for current in choices:
            if len(current) > 1:
                current.difference_update(used)
        if ordered:
            narrow(choices)
        if size == sum(map(len, choices)):
            break
    check(all(len(x) == 1 for x in choices) and len(used) == len(b), "Ambiguous or duplicate hand landmark")
    result = [next(iter(x)) for x in choices]
    full = collections.Counter(large)
    subset = collections.Counter(tuple(result[n] for n in tri) for tri in small)
    check(not (subset - full), "Missing or mirrored hand triangles")
    return result


def recover(raw, rule, profile, paths):
    env, mesh = surface(raw / "avatar.bundle")
    _, hand = surface(raw / "hands.bundle")
    _, top = surface(raw / "top.bundle")
    check(not hand["m_Shapes"]["channels"], "Hand pose already authored")
    arms = arm_vertices(env, mesh, profile, paths) if rule in ("partition", "projected") else set()
    uv = channel(hand, 4, "ff")
    # All fitted points must also occur in the independently serialized upper host.
    host = set(zip(channel(top, 0, "3f"), channel(top, 4, "ff")))
    check(host.issuperset(zip(channel(hand, 0, "3f"), uv)), "Inconsistent upper host and hands")
    indices = match(list(triangles(mesh)), list(triangles(hand)), channel(mesh, 4, "ff"), uv, rule, arms)
    points, normals = channel(mesh, 0, "3f"), channel(mesh, 1, "3f")
    data = bytearray(struct.pack("<4sI", b"CBH1", len(indices)))
    for index in indices:
        data += struct.pack("<6f", *points[index], *normals[index])
    return bytes(data)


def check_bake(old, new, data):
    # Compare the actual serialized vertex streams. The SDK adds the rain
    # normal in UV1.zw and the original position in UV4. Frame zero must keep
    # all original host vertices, UVs, bone indices, weights and normals.
    count = old["m_VertexData"]["m_VertexCount"]
    check(len(data) == 8 + 24 * count and new["m_VertexData"]["m_VertexCount"] == count, "CBH1 size")
    # Unity retains the skinned stream and rebuilds per-bone envelopes when
    # serializing the first morph. Validate those generated fields separately.
    check(data[:4] == b"CBH1" and struct.unpack_from("<I", data, 4)[0] == count, "CBH1 header")
    check(new["m_KeepVertices"] and len(old["m_BonesAABB"]) == len(new["m_BonesAABB"]) ==
          len(new["m_BindPose"]) == 40, "Hand deformation layout")
    for i, (before, after) in enumerate(zip(old["m_BonesAABB"], new["m_BonesAABB"])):
        if before == after and all(before["m_Min"][a] == math.inf and
                                   before["m_Max"][a] == -math.inf for a in "xyz"):
            continue
        check(all(-5 < after["m_Min"][a] <= after["m_Max"][a] < 5 for a in "xyz"),
              f"Invalid per-bone bounds {i}")
    for index, fmt in ((0, "3f"), (1, "3f"), (2, "4f"), (4, "2f"), (5, "2f"), (12, "4f"), (13, "4i")):
        check(channel(old, index, fmt) == channel(new, index, fmt), f"Hand channel changed {index}")
    check([i for i, c in enumerate(new["m_VertexData"]["m_Channels"]) if c["dimension"]] ==
          [0, 1, 2, 4, 5, 8, 12, 13], "Unexpected hand stream")
    shapes = new["m_Shapes"]
    item, = shapes["channels"]
    check(item["name"] == "PMX_Rest" and item["frameIndex"] == 0 and item["frameCount"] == 1 and
          shapes["fullWeights"] == [100] and len(shapes["shapes"]) == 1, "Missing hand rest frame")
    vertices = {d["index"]: d for d in shapes["vertices"]}
    check(len(vertices) == count == len(shapes["vertices"]), "Partial hand frame")
    rest = channel(new, 8, "4f")
    pos, norm = channel(old, 0, "3f"), channel(old, 1, "3f")
    for k in range(count):
        frame = vertices[k]
        target = struct.unpack_from("<6f", data, 8 + k * 24)
        check(rest[k] == (*target[:3], 1.), "Hand rest UV")
        delta = tuple(frame[prop][axis] for prop in ("vertex", "normal") for axis in "xyz")
        check(all(abs(x + y - z) < 1e-6 for x, y, z in zip(pos[k] + norm[k], delta, target)),
              f"Invalid rest pose at {k}")
