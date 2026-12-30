#!/usr/bin/env python3
"""Read-only P0.1 offline join. No game attachment or source activation.

Use --case A path/to/YYYYMMDD-HHmmss-fff-sky.csv. Repeat --case for
independent sessions. The two original files are optional for this reader.
An optional --report FILE is created exclusively.
"""
import argparse
from collections import Counter, defaultdict
import csv
from dataclasses import dataclass, field
from hashlib import sha256
import math
from pathlib import Path
import re
import statistics
import sys

BASE = "schema sessionId worldEpoch sampleId batch frame t stage viewId renderSequence actorGeneration lightGroup"
AXES = ("PY", "NY", "PX", "NX", "PZ", "NZ")
DIRECTIONS = [axis + c for axis in AXES for c in "RGB"]
CASES = dict(A="露天往返", B="固定人物，镜头过门", C="固定镜头，人物过门",
             D="分离灯、天气、昼夜和黑值", E="多视图与双角色")
SELECT = ("FullSH", "SHWithoutTop", "CameraSH", "FeatureSH", "ActorProbe", "AmbientProbe",
          "SimpleSH", "PbrSky", "RegisteredTOD", "LegacyTOD", "RenderSettings")
YES = ("Valid", "ValidZero")


def check(ok, message):
    if not ok:
        raise ValueError(message)


def f(v):
    x = float(v)
    check(math.isfinite(x), f"非有限数值 {v!r}")
    return x


def rgb(row, name):
    return tuple(f(row[name+c]) for c in "RGB")


def y(color):
    return sum(a*b for a, b in zip((.23, .68, .09), color))


def close(a, b, tolerance=.00002):
    return abs(a-b) <= tolerance * max(1, abs(a), abs(b))


def smooth(a, b, value):
    t = max(0, min(1, (value-a)/(b-a)))
    return t*t*(3-2*t)


def clipped(value):
    return max(0., min(1., value))


def yes(value):
    check(value in ("True", "False"), "布尔值无效 " + str(value))
    return value == "True"


def stem(path):
    name = re.sub(r"(-p0-v1-(sources|queries|draws)|-rays)?\.csv$", "", path.name)
    check(name.endswith("-sky"), "请指定同一轮的 -sky.csv 或 -sky-p0-v1-*.csv")
    return path.with_name(name)


def md(text):
    return str(text).replace("|", "／").replace("<", "＜").replace(">", "＞").replace("\n", " ")


def span(seq):
    if not seq:
        return "—"
    return f"{min(seq):.5g} / {statistics.median(seq):.5g} / {max(seq):.5g}"


def counts(series, limit=8):
    return "、".join(f"{md(k)} × {v}" for k, v in series.most_common(limit)) or "—"


def rowkey(r):
    return (int(r["worldEpoch"]), int(r["sampleId"]))


def owner(r):
    return int(r["worldEpoch"]), int(r["actorGeneration"]), int(r["lightGroup"])


def viewkey(r):
    return int(r["worldEpoch"]), int(r["frame"]), int(r["viewId"]), int(r["renderSequence"])


def vector(r, name):
    return tuple(f(r[name+c]) for c in "XYZ")


def displacement(positions, key, point):
    start, peak = positions.get(key, (point, 0.))
    positions[key] = (start, max(peak, math.dist(start, point)))


@dataclass
class Trend:
    states: Counter = field(default_factory=Counter)
    reasons: Counter = field(default_factory=Counter)
    up: list = field(default_factory=list)
    down: list = field(default_factory=list)
    side: list = field(default_factory=list)

    def add(self, row, directions):
        self.states[row["state"]] += 1
        self.reasons[row["reason"]] += 1
        if row["state"] not in YES:
            return
        if directions:
            self.up.append(y(directions[:3]))
            self.down.append(y(directions[3:6]))
            self.side.append(sum(y(directions[i:i+3]) for i in (6, 9, 12, 15))/4)
        elif row["colorR"]:
            self.up.append(y(rgb(row, "color")))


class Session:
    def __init__(self, base):
        self.base = base
        self.sid = None
        self.fingerprints = {}
        self.counts = Counter()
        self.summary = None
        self.trends = defaultdict(Trend)
        self.errors, self.paths, self.phases, self.lamps = Counter(), Counter(), Counter(), Counter()
        self.device, self.rooms, self.links = Counter(), Counter(), Counter()
        self.sun_match, self.flags, self.self_test = Counter(), Counter(), Counter()
        self.ordinal = {}
        self.world, self.probes = {}, {}
        self.queries = {}
        self.referenced, self.members, self.checks = set(), set(), set()
        self.queryframes = Counter()
        self.before, self.after = {}, {}
        self.framemembers, self.frameviews = defaultdict(set), defaultdict(set)
        self.order = defaultdict(list)
        self.camera_pos, self.actor_pos = {}, {}
        self.drawage, self.costs = [], []
        self.controls = defaultdict(list)
        self.owners = Counter()
        self.measured, self.solar, self.lum = {}, {}, {}
        self.delta, self.values = defaultdict(list), defaultdict(list)
        self.batches, self.opaque = set(), {}
        self.frames, self.querytimes = set(), []
        self.coverage = Counter()
        self.fixture = False
        self.legacy = {}
        self.legacy_total = self.legacy_matched = self.aliases = self.roll = self.reuses = 0

    def rows(self, suffix, extra):
        path = Path(str(self.base) + "-p0-v1-" + suffix + ".csv")
        with path.open("rb") as file:
            digest = sha256()
            for buf in iter(lambda: file.read(1 << 20), b""):
                digest.update(buf)
            self.fingerprints[suffix] = digest.hexdigest()
        with path.open("r", encoding="utf-8-sig", newline="") as file:
            reader = csv.DictReader(file, strict=True)
            fields = reader.fieldnames or []
            check(len(fields) == len(set(fields)), "重复表头")
            missing = set((BASE+" "+extra).split()).difference(fields)
            check(not missing, f"{suffix} 缺字段 {sorted(missing)}")
            for row in reader:
                loc = f"{suffix} L{reader.line_num}"
                check(None not in row and None not in row.values(), loc+" 列数错误")
                if self.sid is None:
                    self.sid = row["sessionId"]
                    check(re.fullmatch("[a-f0-9]{32}", self.sid), loc+" 会话编号无效")
                check(row["schema"] == "P0.1" and row["sessionId"] == self.sid, loc+" 版本或会话不一致")
                check(0 <= int(row["batch"]) <= 1800, loc+" 批次超限")
                self.counts[suffix] += 1
                yield row, loc

    def read_sources(self):
        for r, loc in self.rows("sources", "ordinal kind route scope state reason sourceId sourceRevision aliasOf ready matchedViewId"):
            check(self.summary is None, loc+" 结束行之后仍有记录")
            kind, stage, route, status = r["kind"], r["stage"], r["route"], r["state"]
            if kind == "Summary":
                check(stage == "Summary", loc+" 结束标记错误")
                self.summary = r
                continue
            stamp = rowkey(r)
            scope = owner(r)
            key = viewkey(r)
            ordinal = int(r["ordinal"])
            check(ordinal == len(self.ordinal)+1 and stamp[1] > 0 and int(r["sourceRevision"]) > 0, loc+" 编号不连续")
            identity = (stamp, key, stage, int(r["sourceId"]))
            if status == "Alias":
                check(self.ordinal.get(int(r["aliasOf"])) == identity and identity[-1] > 0, loc+" 跨阶段或跨对象别名")
                self.aliases += 1
            else:
                check(int(r["aliasOf"]) == 0, loc+" 非别名引用")
            self.ordinal[ordinal] = identity
            if stage == "World":
                self.world.setdefault(stamp, (key[1], f(r["t"])))
                check(self.world[stamp] == (key[1], f(r["t"])) and key[2] == 0, loc+" 世界时间或范围不一致")
            if stage in ("Before", "After"):
                table = self.before if stage == "Before" else self.after
                check(table.setdefault(stamp, key) == key and key[2] > 0, loc+" 视图错配")
                if stage == "After":
                    check(self.before.get(stamp) == key, loc+" 晚阶段无同帧视图")
            if kind == "CameraSH" and status in (*YES, "Alias"):
                check(int(r["matchedViewId"]) == key[2] > 0, loc+" 渲染器相机不匹配")
                self.flags[stage+"/"+r["recorded"]] += 1
            if kind == "ActorProbe":
                check(stamp not in self.probes and scope[1] > 0, loc+" 重复探针编号")
                self.probes[stamp] = (scope[1], key[1], f(r["t"]), r["area"])
            if kind == "Environment" and r["area"]:
                self.rooms[route+"/"+r["area"]] += 1
            if kind == "ActorSun":
                self.sun_match[r["status"]] += 1
            if kind == "Lamp":
                self.lamps[r["status"]] += 1
            if kind == "SkyLink":
                self.links[route+"/"+status+"/"+r["reason"]] += 1
            if kind == "SHCheck":
                self.self_test[route+"/"+r["selfTest"]] += 1
                if r["selfTest"] == "Pass":
                    self.checks.add(route)
            if r["phase"] != "Unknown":
                self.phases[kind+"/"+r["phase"]] += 1
            if status not in (*YES, "Alias"):
                self.errors[kind+"/"+r["reason"]] += 1
            if r["space"] == "TestSpace":
                self.fixture = True
            raw = None
            if status in YES:
                check(yes(r["ready"]),loc+" 有值但来源未就绪")
                if r["rawPYR"]:
                    raw = [f(r["raw"+axis]) for axis in DIRECTIONS]
                    for i, axis in enumerate(DIRECTIONS):
                        check(close(max(0,raw[i]), f(r["positive"+axis])),loc+" HDR 或负数处理异常")
                    if kind != "SHCheck":
                        check(r["selfTest"] == "Pass" and len(self.checks) == 5, loc+" SH 未通过自检")
                        check((status == "ValidZero") == all(c == 0 for c in raw),loc+" 零值错分")
                        self.lum[stamp,kind,route,stage] = y(raw[:3])
                if kind in ("FullSH","SHWithoutTop"):
                    check(r["sameSky"] != "False", loc+" 冲突被标成有效")
            if kind in SELECT and status != "Alias":
                # Scope and lifetime are separate. Never bridge two roles,
                # phases, epochs, aliases or device views into a single series.
                ident = (kind, route, stage, stamp[0], key[2], scope[1], r["sourceId"], r["sourceRevision"])
                self.trends[ident].add(r,raw)
            if status in YES and kind in ("FullSH", "SHWithoutTop", "CameraSH", "FeatureSH",
                                           "AmbientProbe", "SimpleSH", "ActorProbe"):
                check(raw is not None,loc+" 有效方向场为空")
        check(self.summary is not None,"未找到结束行，可能还在写盘")
        for field in ("droppedSources","droppedDraws","droppedRays","lostViews"):
            check(int(self.summary[field]) == 0, f"该录制已截断，{field}={self.summary[field]}，请缩短单段")
        for (stamp,kind,route,stage), val in self.lum.items():
            after = self.lum.get((stamp,kind,route,"After"))
            if stage == "Before" and after is not None:
                self.delta[kind+"/"+route].append(abs(val-after))

    def read_queries(self):
        order = ("Sun", "Roof", "Wall", "Bend", "Opening")
        signature, i = None, 0
        for r,loc in self.rows("queries", "queryId queryFrame query_t legacyEpoch legacyActor index count kind distance layer result"):
            q = int(r["queryId"])
            n = int(r["count"])
            stamp = rowkey(r)
            subject, view = owner(r), viewkey(r)
            check(view[1] == int(r["queryFrame"]) and subject[1] > 0 and subject[2] > 0, loc+" 射线归属错误")
            group = (q,subject,view,stamp,n,f(r["query_t"]),r["legacyEpoch"],r["legacyActor"])
            if group != signature:
                if signature:
                    check(i == max(1,signature[4]), loc+" 上组射线不完整")
                check(0 <= n <= 12 and q == len(self.queries)+1,loc+" 射线数量或编号错误")
                signature, i = group, 0
                self.queries[q] = [group, 0]
                self.queryframes[subject,view[1]] += 1
                self.querytimes.append((subject[0],view[1],f(r["query_t"]),n))
            check(i == int(r["index"]),loc+" 射线索引重复或不连续")
            i += 1
            if n == 0:
                check(r["result"] == "NoCast" and not r["distance"], loc+" 未测标记错误")
            else:
                check(r["kind"] in order, loc+" 射线类型无效")
                check((r["result"] == "Clear" and f(r["distance"]) < 0) or
                      (r["result"] == "Hit" and f(r["distance"]) >= 0), loc+" 命中标记错误")
                self.queries[q][1] |= 1 << order.index(r["kind"])
        if signature:
            check(i == max(1,signature[4]), "末组射线不完整")
        check(int(self.summary["queries"]) == len(self.queries), "查询计数不一致")

    def read_legacy(self):
        path = Path(str(self.base)+".csv")
        if not path.is_file():
            return
        with path.open("r",encoding="utf-8-sig",newline="") as file:
            for i,r in enumerate(csv.DictReader(file,strict=True),2):
                key = (int(r["frame"]), int(r["epoch"]), int(r["actor"]), r["view"], r["mode"])
                self.legacy.setdefault(key, []).append((i,r))
                self.legacy_total += 1

    def draw_links(self, r, loc, subject, view, stamp):
        epoch, frame, camera, seq = view
        t, n = f(r["t"]), int(r["drawOrder"])
        ref = int(r["worldSampleId"])
        if ref:
            slot = self.world.get((epoch,ref))
            check(slot and slot[0] <= frame and t >= slot[1] and close(f(r["worldAge"]),t-slot[1],.002),loc+" 世界时间不一致")
            self.drawage.append(f(r["worldAge"]))
        if int(r["probeSampleId"]):
            p = self.probes.get((epoch,int(r["probeSampleId"])))
            check(p and p[0] == subject[1] and p[1] <= frame and t >= p[2] and
                  close(f(r["probeAge"]),t-p[2],.002),loc+" 角色探针串值或来自未来")
            check(p[3] == r["area"] or not p[3] or not r["area"],loc+" 跨区域沿用探针")
        if int(r["queryId"]):
            q = int(r["queryId"])
            check(q in self.queries, loc+" 找不到实际查询")
            (_,own,v,_,count,qt,old_epoch,actor),coverage = self.queries[q]
            check(subject == own and v[1] == int(r["queryFrame"]) <= frame and
                  f(r["query_t"]) == qt and not yes(r["beforeStart"]),loc+" 查询跨角色或时间错误")
            check(int(r["coverage"]) == coverage and int(r["rays"]) == count, loc+" 覆盖或射线计数异常")
            if yes(r["hasLegacy"]):
                check((old_epoch,actor)==(r["legacyEpoch"],r["legacyActor"]),loc+" 旧查询归属不同")
            if not yes(r["reused"]):
                check(q not in self.referenced and v == view,loc+" 查询重复或使用了其他视图的查询帧")
            self.referenced.add(q)
            self.reuses += int(yes(r["reused"]))
        elif yes(r["beforeStart"]):
            self.roll += 1
            check(yes(r["reused"]) and int(r["queryFrame"]) < 0,loc+" 录制前结果伪造帧号")
        self.coverage[int(r["coverage"])] += 1
        if r["pass"] == "Opaque" and yes(r["committed"]):
            self.opaque[stamp,subject,n] = view
        if r["relayFrom"]:
            check(self.opaque.get((stamp,subject,int(r["relayFrom"])))==view, loc+" 透明件引用其他角色或相机")
        if r["viewKind"] in ("Primary", "Optic") and stamp in self.before:
            check(self.before[stamp]==view,loc+" 提交与视图不对应")

    def check_values(self, r, loc):
        if not yes(r["committed"]):
            check(not r["D"] and not r["bright"] and r["decision"]=="Bypass",loc+" 旁路含陈旧值")
            return
        check(r["decision"]=="Legacy",loc+" P0 意外换源")
        direct = y(rgb(r,"sun")) * clipped(f(r["power"]))
        level = direct+y(rgb(r,"top"))
        check(close(f(r["D"]),direct) and close(f(r["field"]),level),loc+" 直射或场强复算不符")
        if yes(r["glassReuse"]):
            return
        for old,new in (("preTop","top"), ("preBase","base"), ("preSun","sun")):
            check(all(close(clipped(a),b) for a,b in zip(rgb(r,old),rgb(r,new))),loc+" 绑定前后数值不符")
        check(close(clipped(f(r["prePower"])), f(r["power"])),loc+" 太阳强度未按接收器截断")
        check(close(y(rgb(r,"E_")), f(r["E"])), loc+" E 通道不一致")
        if not yes(r["hasLegacy"]):
            return
        bright = max(smooth(.14,.56,level),max(f(r["open"]),f(r["solar"]))*smooth(.025,.112,level))
        check(close(bright,f(r["bright"]),.0001),loc+" 亮部复算不符")
        check(yes(r["sideMeasured"]) == bool(r["side0"]),loc+" 未测侧向开口被填零")
        check(bool(r["T"]) == yes(r["active"]),loc+" T 有效位不符")
        if r["rawRoofReference"]:
            check(int(r["coverage"]) & 2 and f(r["roof0"]) < .65 and
                  close(f(r["rawRoofReference"]),math.sqrt(max(0.,1-.78*f(r["roofStrength"])*f(r["roof0"])))),loc+" 屋顶对照量异常")
        if r["pass"] == "Opaque":
            lk = (int(r["frame"]),int(r["legacyEpoch"]),int(r["legacyActor"]),r["path"],r["legacyMode"])
            for _,old in self.legacy.get(lk,()):
                if abs(f(old["t"])-f(r["t"])) > .002:
                    continue
                fields = (("direct","legacyDirect"),("field","field"),("bright","bright"),("shade","shade"),
                          ("minimum","minimum"),("blocked0","blocked0"),("roof0","roof0"),("energy","E"))
                if all(close(f(old[a]),f(r[b]),.00005) for a,b in fields):
                    self.members.add(lk)

    def read_draws(self):
        unique, used = set(), set()
        for r,loc in self.rows("draws","drawOrder pass reason path device decision committed queryId legacyMode glassReuse actorDX field bright"):
            stamp = rowkey(r)
            subject, view = owner(r), viewkey(r)
            check(stamp[1] > 0 and view[2] > 0 and view[3] > 0 and r["stage"] == "Submit",loc+" 提交缺少标识")
            ident = (view,int(r["drawOrder"]))
            check(ident not in unique,loc+" 同一视图提交次序重复")
            unique.add(ident)
            used.add(view)
            self.frames.add(view[:2])
            self.batches.add(int(r["batch"]))
            self.paths[r["path"]+"/"+r["reason"]] += 1
            self.device[r["device"]+"/"+r["viewKind"]] += 1
            self.costs.append(int(r["elapsedUs"]))
            self.draw_links(r,loc,subject,view,stamp)
            self.check_values(r,loc)
            if not subject[1]:
                continue
            self.framemembers[view[:2]].add(subject[1])
            self.frameviews[view[:2]].add(view[2])
            if r["pass"] == "Opaque":
                self.order[view].append(subject[1])
            if r["actorDX"]:
                displacement(self.actor_pos,subject,vector(r,"actorD"))
            if r["viewDX"]:
                displacement(self.camera_pos,(view[0],view[2]),vector(r,"viewD"))
            if r["role"] == "Synthetic":
                self.fixture = True
            if r["pass"]!="Opaque" or r["path"]!="SceneReceiver" or not yes(r["hasLegacy"]):
                continue
            key = (subject, view[2], r["legacyMode"], r["device"],r["frozen"])
            self.owners[key] += 1
            val = self.values[key]
            val.append(tuple(f(r[name]) for name in ("D","E","field","bright","shade","minimum","roof0","blocked0")))
            if int(r["coverage"]) & 3 == 3 and f(r["roof0"])==0:
                blocked = int(f(r["blocked0"]) > .5)
                self.controls[key,blocked].append((f(r["D"]),f(r["E"]),f(r["bright"])))
            if r["area"] and r["viewArea"]:
                self.rooms[r["area"]+"/"+r["viewArea"]] += 1
        check(len(used) == int(self.summary["views"]), "视图计数不符")
        check(self.roll == int(self.summary["preRoll"]) and self.reuses == int(self.summary["reuses"]), "查询复用计数不一致")
        self.legacy_matched = len(self.members)

    def read(self):
        self.read_sources()
        self.read_queries()
        self.read_legacy()
        self.read_draws()
        return self

    def report(self, case):
        s = self.summary
        def peak(table):
            return max((v[1] for v in table.values()),default=0.)
        passes = sum(1 for key in self.framemembers if len(self.framemembers[key]) > 1 and len(self.frameviews[key]) > 1)
        orders = {tuple(dict.fromkeys(v)) for v in self.order.values() if len(set(v))>1}
        different = any(tuple(reversed(k)) in orders for k in orders)
        rayframes = Counter()
        for epoch,frame,_,n in self.querytimes:
            rayframes[epoch,frame] += n
        repeated = sum(max(0,x-1) for x in self.queryframes.values())
        unresolved = len(self.queries)-len(self.referenced)
        lines = [f"## {case}　{CASES[case]}　{md(self.base.name)}","",
                 f"会话 \x60{self.sid}\x60。{'合成夹具，仅验证数据链。' if self.fixture else '采集条件和同机位画面需要另行核对。'}",
                 f"共 {s['batches']} 批、{s['views']} 次视图提交、{self.counts['draws']} 条绘制。缺覆盖 {s['uncovered']}，晚阶段缺失 {s['missedLate']}，读取异常 {s['faults']}。",
                 f"世界样本 {len(self.world)} 份，位置探针尝试 {len(self.probes)} 次，别名 {self.aliases} 条。旧表 {self.legacy_total} 行，其中 {self.legacy_matched} 个键能在同一帧核对。两路采样相位可不同。",
                 f"实际查询组 {len(self.queries)}，同受光组同帧重复 {repeated}，复用提交 {self.reuses}，录制前复用 {self.roll}，无后续采样提交 {unresolved}。每帧射线峰值 {max(rayframes.values(),default=0)}。",
                 f"人物和相机距各自首个位置的最大位移分别为 {peak(self.actor_pos):.3f} m 和 {peak(self.camera_pos):.3f} m。多角色多视图同帧 {passes} 次，检测到角色逆序为 {different}。",
                 f"观测器分段累计 {s['observerUs']} μs，世界 {s['worldUs']} μs，视图 {s['viewUs']} μs，角色 {s['actorUs']} μs。线程托管分配计数差 {s['totalManagedBytes']} B。录制成本不代表帧耗或 GPU 时间。",
                 "", "| 检查项 | 分布 |", "|---|---|"]
        for name,values in (("SH 自检",self.self_test),("天空入口",self.links),("时段标志",self.phases),
                            ("渲染器记录位",self.flags),("太阳对象",self.sun_match),("局部灯",self.lamps),
                            ("区域与人物 / 镜头组合",self.rooms),("路径",self.paths),("设备",self.device),("缺失和拒绝",self.errors)):
            lines.append(f"| {name} | {counts(values)} |")
        for name,values in sorted(self.delta.items()):
            lines.append(f"| {md(name)} 同帧前后 +Y 绝对差 | {span(values)} |")
        lines.extend(["","### 原始方向变化","",
                      "三列均为最小值 / 中位数 / 最大值。方向颜色使用接收器 Y 系数，不转换色域。单色来源只显示第一列。未通过校验的样本不进数值统计。",
                      "", "| 来源 / 入口 / 阶段 | 世界 / 视图 / 人物 / 来源 / 代次 | 读取状态 | +Y 或单色 | −Y | 四侧均值 | 保留原因 |",
                      "|---|---|---|---|---|---|---|"])
        for key,trend in sorted(self.trends.items()):
            kind, route, stage, *ids = key
            lines.append(f"| {md(kind+'/'+route+'/'+stage)} | {'/'.join(map(str,ids))} | {counts(trend.states)} | "
                         f"{span(trend.up)} | {span(trend.down)} | {span(trend.side)} | {counts(trend.reasons)} |")
        lines.extend(["","### 普通可见光接收器的 CPU 提交","",
                      "| 世界 / 人物 / 组 / 镜头 / 模式 / 设备 / 冻结 | 行数 | D | E | 场强 | 亮部权重 | 零亮部行数 |",
                      "|---|---|---|---|---|---|---|"])
        for key,series in sorted(self.values.items()):
            name = "/".join(map(str,(*key[0],*key[1:])))
            cols = list(zip(*series))
            lines.append(f"| {md(name)} | {len(series)} | {span(cols[0])} | {span(cols[1])} | {span(cols[2])} | "
                         f"{span(cols[3])} | {cols[3].count(0)} |")
        if self.controls:
            lines.extend(["", "仅列出实测向阳和顶盖且顶盖原始遮挡为零的组。", "",
                          "| 人物 / 组 / 视图 / 模式 / 设备 / 冻结 | 太阳 | D | E | 亮部权重 |",
                          "|---|---|---|---|---|"])
            for (key,blocked),series in sorted(self.controls.items()):
                name = "/".join(map(str,(*key[0],*key[1:])))
                cols = list(zip(*series))
                lines.append(f"| {md(name)} | {'被挡' if blocked else '畅通'} | {span(cols[0])} | {span(cols[1])} | {span(cols[2])} |")
        lines += ["","### 文件 SHA-256",""]
        lines.extend(f"- {k}　\x60{v}\x60" for k,v in self.fingerprints.items())
        return "\n".join(lines)


def report(sessions):
    lines = ["# 战局环境光 P0.1 录制核对", "",
             "输出固定为 Legacy，来源门控为 NoVerifiedWorldSky。表中 Valid 和 ValidZero 只描述读数。录制标签由操作者指定，脚本不会认定地图、天气、曝光、光源归属或自动开启 Selected。",
             "", "| 组别 | 项目 | 独立录制数 | 验证进度 |", "|---|---|---|---|"]
    for code,name in CASES.items():
        group = [s for k,s in sessions if k == code]
        observed = sum(1 for s in group if not s.fixture and s.values)
        state = "需核对原图和控制变量" if observed else "待实测"
        lines.append(f"| {code} | {name} | {len(group)} | {state} |")
    lines += ["", "每轮数据独立统计。缺失值不插值，跨视图、跨战局和跨模式的点不连成曲线。"]
    for case,session in sessions:
        lines.extend(["",session.report(case)])
    return "\n".join(lines)+"\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--case",nargs=2,action="append",required=True,metavar=("A-E","FILE"))
    parser.add_argument("--report",type=Path,help="Create a new Markdown file without overwriting an existing file")
    args = parser.parse_args()
    try:
        sessions = []
        used = set()
        for code,path in args.case:
            code = code.upper()
            check(code in CASES,"请使用 A、B、C、D 或 E")
            data = Session(stem(Path(path))).read()
            check(data.sid not in used, "同一录制不能充作多轮对照")
            used.add(data.sid)
            sessions.append((code,data))
        output = report(sessions)
        if args.report:
            with args.report.open("x",encoding="utf-8",newline="\n") as file:
                file.write(output)
            print(f"P0.1 validated {len(used)} independent capture(s). Report {args.report}")
        else:
            print(output,end="")
    except (ValueError,OSError,KeyError,csv.Error,OverflowError) as e:
        print(f"P0.1 录制校验失败。{e}",file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
