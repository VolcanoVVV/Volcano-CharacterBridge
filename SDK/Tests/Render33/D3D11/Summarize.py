"""Aggregate the editor GPU/CPU measurements. Times remain in microseconds.
The independent phase sweep never enters the ABBA comparisons.
"""
import csv
import math
import pathlib
import statistics as stats
import sys
from collections import defaultdict

base = pathlib.Path(sys.argv[1])
def read(name):
    with (base / (name + '.csv')).open(encoding='utf-8-sig', newline='') as f:
        return list(csv.DictReader(f))

def save(name, head, rows):
    with (base / (name + '.csv')).open('w', newline='', encoding='utf-8') as f:
        writer = csv.writer(f)
        writer.writerow(head.split())
        writer.writerows(rows)

def quant(xs, p):
    s = sorted(xs)
    if not s: return ''
    j = p * (len(s) - 1)
    i = int(j)
    return round(s[i] + (s[math.ceil(j)] - s[i]) * (j-i), 4)

def spread(xs):
    return [len(xs), quant(xs, .5), quant(xs, .95), quant(xs, .99)]

def ident(row):
    return (row['actor'], row['height'], row['depth'])

frames = read('frames')
if not frames: raise ValueError('no frames')
invalid = [r for r in frames if int(r['status']) != 1 or float(r['gpuUs']) <= 0]
if invalid: print('Invalid GPU samples', len(invalid))
profiles = defaultdict(list)
results = defaultdict(list)
paired = defaultdict(lambda: defaultdict(list))
timings = ('gpuUs', 'cpuUs', 'renderSubmitUs', 'syncUs')
for row in frames:
    subject = ident(row)
    ok = int(row['status']) == 1 and float(row['gpuUs']) > 0
    if int(row['marks']):
        if ok:
            for i,label in enumerate(['Before','Projection','Main','Features','Relight','GuideSetup','GuideClear','Guide','Trace','Finish','Glass']):
                t,u=float(row['us'+str(i)]),float(row['us'+str(i+1)])
                if u>=t>=0:profiles[subject+(row['mode'],label)].append(u-t)
            if float(row['us11'])>=0: profiles[subject+(row['mode'],'CompositeAndRest')].append(float(row['us15'])-float(row['us11']))
        continue
    for metric in timings:
        if not ok and metric=='gpuUs':continue
        t=float(row[metric])
        label = subject+(row['pair'],metric)
        results[label+(row['mode'],)].append(t)
        paired[label+(int(row['block']),)][int(row['leg'])].append(t)
save('phases','actor height depth mode stage n p50 p95 p99',[(*k,*spread(v)) for k,v in sorted(profiles.items())])
save('stats','actor height depth variant metric mode n p50 p95 p99',[(*k,*spread(v)) for k,v in sorted(results.items())])
diff=defaultdict(list)
blocks=[]
for key, legs in sorted(paired.items()):
    if set(legs) != {0,1,2,3}: raise ValueError('incomplete '+str(key))
    a,b,c,d=[stats.median(legs[j]) for j in range(4)]
    delta=(a+d-b-c)*.5
    diff[key[:-1]].append(delta)
    blocks.append((*key,a,b,c,d,round(delta,4)))
save('blocks','actor height depth variant metric block a b c d savedUs',blocks)
deltas=[]
for k,v in sorted(diff.items()):
    control=diff.get(k[:3]+('Clone',k[-1]),[])
    noise=quant([abs(x) for x in control],.95)
    deltas.append((*k,len(v),sum(x>0 for x in v),quant(v,.1),quant(v,.5),quant(v,.9),noise))
save('comparison','actor height depth variant metric blocks positive p10Saved p50Saved p90Saved aaAbs95',deltas)
counts=defaultdict(list)
for r in read('draws'):
    counts[ident(r)+(r['mode'],r['stage'])].append((r['slot'],int(r['triangles'])))
save('submissions','actor height depth mode phase commands slots triangles', [(*k,len(v),len(set(i[0] for i in v)),sum(i[1] for i in v)) for k,v in sorted(counts.items())])
bad=[r for r in read('coverage') if r['mode'] in {'Base','Clone','Bounds','Hidden'} and any(int(r[x]) for x in ('guideDiff','protectedDiff','colorDiff'))]
empty=[r for r in read('paired') if not int(r['covered'])]
print('frames',len(frames),'groups',len(diff),'unexpected image differences',len(bad),'MRT empty',len(empty))
if empty or bad or len(invalid)*100>len(frames): raise ValueError('inspect raw traces')
