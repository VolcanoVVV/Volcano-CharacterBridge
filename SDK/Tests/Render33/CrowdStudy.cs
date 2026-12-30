#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using CharacterBridge;
using Object = UnityEngine.Object;

// Batch-mode, CPU only. Never uses an EFT player, global Time or real-time audio.
// The same input clock drives simultaneous independent rigs, including a shared action.
public static partial class CrowdStudy {
    static void Check(bool ok, string msg) { if (!ok) throw new InvalidDataException(msg); }
    static string Game => Environment.GetEnvironmentVariable("CB_GAME");

    sealed class Role : IDisposable {
        public readonly Profile p;
        public readonly AssetBundle pack;
        public readonly RigAssets assets;
        public readonly Dictionary<string, ClipData> clips;
        public readonly Emote action;
        public readonly SkinnedMeshRenderer[] originals = new SkinnedMeshRenderer[3];
        readonly List<AssetBundle> sources = new List<AssetBundle>();
        public Role(string id, Library common) {
            var dir = Path.Combine(Game, "SPT_Runtime/user/mods/Volcano-"+id+"/bundles");
            pack=AssetBundle.LoadFromFile(Path.Combine(dir,"characterbridge",id.ToLowerInvariant()+".bundle"));
            p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
            assets=new RigAssets(pack,id);
            clips=OverviewMotion.ReadClips(p,pack,assets,true);
            var books=new[]{ new KeyValuePair<string,Library>(Library.Key("test-shared"), common) };
            var moves=Library.Merge(p,assets.Avatar.sharedMesh,clips,Array.Empty<Emote>(),books.ToList(),Debug.Log);
            action=moves.First(m=>!m.IsIdle && m.data.bone.Length>0 && m.data.shape.Length>0);
            int index=0;
            foreach (var part in new[]{"head","top","bottom"}) {
                var source=AssetBundle.LoadFromFile(Path.Combine(dir,"volcano_"+id.ToLowerInvariant(),part+".bundle"));
                sources.Add(source);
                originals[index++]=source.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
            }
            Debug.Log($"CROWD ROLE {id} action={action.clip} joints={p.secondary.Length} face={action.data.shape.Length}");
        }
        public void Dispose() { foreach (var src in sources) src.Unload(true); pack.Unload(true); }
    }

    sealed class Actor : IDisposable {
        readonly GameObject root = new GameObject("crowd actor");
        readonly List<SkinnedMeshRenderer> parts = new List<SkinnedMeshRenderer>();
        readonly Rig rig;
        readonly OverviewMotion motion;
        readonly Transform[] chain;
        readonly Vector3 initial;
        readonly int id,action;
        readonly MotionProfile sample=new MotionProfile();
        readonly SecondaryMotion solver;
        bool sleeping;
        public int wakes, jumps, full, medium, far, steps;
        public SkinnedMeshRenderer Skin=>rig.Skin;
        public Actor(Role role,int index,bool draw=false) {
            id=index;
            var paths=File.ReadAllLines("../upper.paths");
            var bones=paths.Select(x=>new GameObject(x.Split('/').Last()).transform).ToArray();
            foreach(var orig in role.originals) {
                var sm=new GameObject("host").AddComponent<SkinnedMeshRenderer>();
                if(draw)sm.gameObject.layer=22;
                sm.sharedMesh=orig.sharedMesh;sm.bones=bones;sm.rootBone=bones[0];sm.sharedMaterials=orig.sharedMaterials;
                parts.Add(sm);
            }
            var bind=parts[0].sharedMesh.bindposes;
            for(int i=0;i<bones.Length;i++){
                var m=bind[i].inverse;bones[i].SetParent(root.transform,false);bones[i].SetPositionAndRotation(m.GetColumn(3),m.rotation);
            }
            for(int i=0;i<paths.Length;i++){
                var parent=paths.Where(x=>paths[i].StartsWith(x+"/",StringComparison.Ordinal)).OrderByDescending(x=>x.Length).FirstOrDefault();
                if(parent!=null)bones[i].SetParent(bones[Array.IndexOf(paths,parent)],true);
            }
            var p=role.p;
            rig=new Rig(p,role.assets.Prefab,new Matcher(p).Groups(parts).Single());
            rig.SetPreview(false);rig.Show();
            initial=rig.Anchor.position+Vector3.right*(index*(draw?1:2));
            if(draw&&index>0&&index%4==3)initial+=new Vector3(-.47f,0,-.52f);
            var map=rig.Skin.bones.ToDictionary(b=>b.name);
            chain=p.secondary.Select(n=>map[n.bone]).Distinct().ToArray();
            motion=new OverviewMotion(rig,role.pack,role.assets,23+index,role.clips){DistanceLod=true};
            motion.Presentation.AddActions(role.clips);
            action=role.action.id;
            Check(motion.Presentation.Supports(action)&&chain.Length>0,"missing action or motion joints");
            // No Attach. A separately seeded instance exposes the existing profile;
            // it is the only spring solver for this rig.
            solver=new SecondaryMotion(rig,18657+index);
        }

        static float Distance(int index, int frame, int hz, bool mixed) {
            if(!mixed || index%3==0) return 5;
            // Hysteresis band, simulated optical promotion, hysteresis again.
            if(frame>=hz*2 && frame<hz*3)
                return CharacterDetail.FocusRange(20,20,7.596f,1080);
            if(index%3==1)return frame%5==0 ? 16 : 11;
            return frame%5==0 ? 34 : 25;
        }
        public void Tick(ref Row r,int frame,int hz,bool mixed) {
            float dt=1f/hz, t=Mathf.Max(frame,0)*dt;
            var phase=t+id*.12f;
            rig.Anchor.position=initial+new Vector3(.04f*Mathf.Sin(phase*6),.024f*Mathf.Sin(phase*9),frame>=hz?1:0);
            long start=MotionProfile.Now();
            float step=motion.AdvanceDetail(Distance(id,frame,hz,mixed),dt);
            rig.UpdatePose();
            long posed=MotionProfile.Now();
            bool dance=frame>=hz/2 && frame<7*hz/2;
            motion.Animate(dt,true,true,dance?action:0,dance?phase-.5f:0,0,0,false);
            long animated=MotionProfile.Now();
            Check(!dance || motion.Presentation.BodyAction,"missed action");
            bool sleep=motion.Far;
            bool reduced=sleep || !sleeping && step<=0;
            solver.CollisionQuality=rig.Detail==CharacterDetail.Level.Medium?MotionContacts.Quality.Medium:MotionContacts.Quality.High;
            long before=GC.GetAllocatedBytesForCurrentThread();
            long a=MotionProfile.Now();
            if(reduced)solver.ReducedPose(sleep,true);
            else solver.Step(sleeping ? .15f : step,1,1,1,true,true,sample);
            long b=MotionProfile.Now();
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            bool wake=sleeping&&!sleep;
            sleeping=sleep;
            if(frame<0) return;
            r.pose+=posed-start; r.animation+=animated-posed; r.springs+=b-a; r.allocated+=allocated;
            if(sleep) { r.far++;far++; }
            else if(rig.Detail==CharacterDetail.Level.Full) { r.full++;full++; }
            else { r.medium++;medium++; }
            if(reduced) { r.reduced+=b-a;return; }
            ++steps; ++r.steps;
            if(wake) { Check(solver.LastReset && solver.LastSeconds==.15f,"stale history at wake");wakes++;r.wakes++; }
            if(solver.LastReset){jumps++;r.resets++;}
            Check(sample.Nodes==solver.Count && sample.Write<=sample.Panels+sample.Contacts,"bad solver profile");
            r.nodes+=sample.Nodes; r.setup+=sample.Setup; r.chain+=sample.Chains; r.fit+=sample.Fit;
            r.panels+=sample.Panels; r.contacts+=sample.Contacts; r.write+=sample.Write; r.arms+=sample.Arms;
            r.candidates+=sample.Candidates; r.pushes+=sample.Pushes; r.pairs+=sample.Pairs;
        }
        public void CheckPose(ref Row r,bool inspect) {
            // Readbacks and formatting are outside every timed interval.
            foreach(var bone in chain){
                var q=bone.rotation;var a=bone.position;
                Check(a.sqrMagnitude<float.PositiveInfinity&&Mathf.Abs(Quaternion.Dot(q,q)-1)<.001f,"nonfinite pose");
                r.Hash(q.x);r.Hash(q.y);r.Hash(q.z);r.Hash(q.w);r.Hash(a.x);r.Hash(a.y);r.Hash(a.z);
            }
            if(inspect) {
                float gap=0;
                solver.Contacts?.Inspect((_,d)=>gap=Mathf.Max(gap,d));
                r.residual=Mathf.Max(r.residual,gap*1000);
            }
        }
        public void Dispose() {
            solver.Stop();motion.Dispose();rig.Dispose();
            foreach(var sm in parts)Object.DestroyImmediate(sm.gameObject);
            Object.DestroyImmediate(root);
        }
    }
    struct Row {
        public int full,medium,far,steps,wakes,resets,nodes,candidates,pushes,pairs;
        public long pose,animation,springs,reduced,allocated;
        public double setup,chain,fit,panels,contacts,write,arms;
        public ulong digest;
        public float residual;
        public void Hash(float f) { digest=unchecked((digest^(uint)BitConverter.SingleToInt32Bits(f))*1099511628211UL); }
        public const string Header="group,count,hz,frame,full,medium,far,steps,wakes,resets,nodes,pose,animation,springs,reduced,setup,chain,fit,panels,contacts,write,arms,candidates,pushes,pairs,bytes,digest,residualMm";
        public string Line(string name,int count,int hz,int frame) => FormattableString.Invariant(
            $"{name},{count},{hz},{frame},{full},{medium},{far},{steps},{wakes},{resets},{nodes},{MotionProfile.Ms(pose):F6},{MotionProfile.Ms(animation):F6},{MotionProfile.Ms(springs):F6},{MotionProfile.Ms(reduced):F6},{setup:F6},{chain:F6},{fit:F6},{panels:F6},{contacts:F6},{write:F6},{arms:F6},{candidates},{pushes},{pairs},{allocated},{digest:X16},{residual:F6}");
    }
    static void Trial(StreamWriter output,Role a,Role b,int count,int hz) {
        bool mixed=b!=null;
        string name=mixed?"mixed":a.p.id;
        int frames=hz*4;
        var actors=new List<Actor>();
        var rows=new Row[frames];
        try {
            for(int i=0;i<count;i++)actors.Add(new Actor(mixed&&i%2==1?b:a,i));
            for(int f=-30;f<frames;f++){
                Row r=new Row{digest=14695981039346656037UL,residual=-1};
                foreach(var actor in actors)actor.Tick(ref r,f,hz,mixed);
                if(f<0)continue;
                // Inspect updates the sweep history; only call it at the very end.
                foreach(var actor in actors)actor.CheckPose(ref r,f==frames-1);
                rows[f]=r;
            }
            for(int f=0;f<frames;f++)output.WriteLine(rows[f].Line(name,count,hz,f));
            output.Flush();
            for(int i=0;i<actors.Count;i++){
                var x=actors[i];
                int expected=mixed&&i%3!=0?hz+(i%3==1?90:0):frames;
                Check(x.full+x.medium+x.far==frames&&x.steps==expected,$"cadence {name} hz={hz} actor={i} got={x.steps} expected={expected}");
                Check(x.wakes==(mixed&&i%3==2?1:0),"wrong wake count");
            }
            Debug.Log($"CROWD TRIAL {name} actors={count} hz={hz} frames={frames} steps={rows.Sum(r=>r.steps)} resets={rows.Sum(r=>r.resets)} bytes={rows.Sum(r=>r.allocated)} gap={rows[frames-1].residual:F4}");
        } finally {foreach(var actor in actors)actor.Dispose();}
    }
    public static void Run(){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        var file=RenderProof.Start("Crowd");
        var pack=AssetBundle.LoadFromFile(Path.Combine(Game,"shared-actions.bundle"));
        try {
            var book=Library.Read(pack);
            using var a=new Role("Perlica",book);
            using var b=new Role("Daniya",book);
            using var output=new StreamWriter(Path.Combine(file,"frames.csv"));
            output.WriteLine(Row.Header);
            foreach(int hz in new[]{30,60,120}){
                foreach(int count in new[]{1,4,8}){
                    Trial(output,a,null,count,hz);Trial(output,b,null,count,hz);
                    if(count>1)Trial(output,a,b,count,hz);
                }
            }
        }finally{pack.Unload(true);}
        Debug.Log("CROWD PASS");
    }
}
#endif
