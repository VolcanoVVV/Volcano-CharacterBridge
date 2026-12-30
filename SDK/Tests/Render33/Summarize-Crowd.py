"""Summarize the offline simultaneous crowd test. No GPU or live FPS claims."""
import argparse
import csv
from collections import defaultdict
from math import ceil, isfinite
from pathlib import Path
from statistics import median

def require(x, message):
    if not x:
        raise ValueError(message)

def quantiles(v):
    a = sorted(v)
    require(a and all(isfinite(x) for x in a), "invalid timings")
    return [round(n,6) for n in (median(a),a[ceil(.95*len(a))-1],a[ceil(.99*len(a))-1])]

def load(folder):
    rows = defaultdict(list)
    with (folder/"frames.csv").open(encoding="utf-8-sig") as src:
        for r in csv.DictReader(src):
            name,n,hz = key = (r["group"],int(r["count"]),int(r["hz"]))
            require(int(r["frame"])==len(rows[key]), (key,"unexpected frame index"))
            require(sum(int(r[f]) for f in ("full","medium","far"))==n and int(r["steps"])<=n, (key,"bad cadence"))
            require(0 <= float(r["write"]) <= float(r["contacts"])+float(r["panels"])+1e-5,(key,"bad write"))
            rows[key].append(r)
    expected = {(t,n,hz) for hz in (30,60,120) for t in ("Perlica","Daniya","mixed") for n in (1,4,8) if n>1 or t!="mixed"}
    require(rows.keys()==expected,("unexpected groups",rows.keys()))
    for key,group in rows.items():
        require(len(group)==key[2]*4 and float(group[-1]["residualMm"])>=0,(key,"incomplete replay"))
    return rows

fields="pose animation springs reduced setup chain fit panels contacts write arms".split()
trace="readBind integrate push limit commit".split()
identity="full medium far steps wakes resets nodes candidates pushes pairs digest residualMm".split()

def analyze(folder):
    groups=load(folder)
    with (folder/"stats.csv").open("w",encoding="utf-8",newline="") as dst:
        w=csv.writer(dst)
        w.writerow(["group","count","hz","frames","metric","medianMs","p95Ms","p99Ms","bytes","steps","resets","endGapMm"])
        for key,group in groups.items():
            for metric in [*fields,*trace]:
                if metric not in group[0]:
                    continue
                ms=quantiles([float(r[metric]) for r in group])
                w.writerow([*key,len(group),metric,*ms,*[sum(int(r[k]) for r in group) for k in ("bytes","steps","resets")],group[-1]["residualMm"]])
                if key[2]==60 and key[1] in (1,8) and metric=="springs":
                    print(folder.name,*key,"springs ms",*ms,"residual mm",group[-1]["residualMm"])
    return groups

def check(a,other):
    for key,base in a.items():
        for f,(x,y) in enumerate(zip(base,other[key])):
            for name in identity:
                require(x[name]==y[name],(key,f,name,x[name],y[name]))
    print("identical pose digests, counters and final residual across",sum(len(v) for v in a.values()),"frames")

def compare(a,b,c,d,path):
    with path.open("w",encoding="utf-8",newline="") as dst:
        w=csv.writer(dst)
        w.writerow(["group","count","hz","metric","pairedMedianSavedMs","p95SavedMs","p99SavedMs","aaP95AbsMs","bbP95AbsMs","aMedianMs","bMedianMs","aP95Ms","bP95Ms","aP99Ms","bP99Ms"])
        for key in a:
            for field in fields:
                x,y,z,u=([float(row[field]) for row in data[key]] for data in (a,b,c,d))
                aa=quantiles([abs(i-j) for i,j in zip(x,u)])[1]
                bb=quantiles([abs(i-j) for i,j in zip(y,z)])[1]
                delta=quantiles([.5*(i-j-k+l) for i,j,k,l in zip(x,y,z,u)])
                before,after=quantiles(x+u),quantiles(y+z)
                w.writerow([*key,field,*delta,aa,bb,*[v for p in zip(before,after) for v in p]])

if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("groups",type=Path,nargs="+",help="one or more run folders in order A, B, B, A")
    parser.add_argument("--paired",type=Path,help="destination csv, requires exactly four runs")
    args=parser.parse_args()
    sets=[analyze(folder) for folder in args.groups]
    for other in sets[1:]:
        check(sets[0],other)
    if args.paired:
        require(len(sets)==4,"paired summary needs A B B A")
        compare(*sets,args.paired)
