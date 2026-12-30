using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using Object = UnityEngine.Object;

// Fixed poses, real pilot assets and the production command buffers. Never
// use an editor camera's default depth, post stack or an installed game.
public static partial class RenderBudgetTests {
    static void Require(bool ok, string why) {
        if (!ok) throw new InvalidOperationException(why);
    }

    sealed class Subject : IDisposable {
        public GameObject root;
        public SkinnedMeshRenderer skin;
        public Portrait fx;
        public readonly Profile profile;
        AssetBundle pack;
        EyeDriver eyes;
        public Subject(string id, AssetBundle shared, PortraitStyle style) {
            string key = "characterbridge/" + id.ToLowerInvariant() + ".bundle";
            string path = Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),
                "SPT_Runtime/user/mods/Volcano-" + id, "bundles", key);
            pack = AssetBundle.LoadFromFile(path);
            try {
                var p = profile = CharacterAsset.Read(pack, key);
                root = Object.Instantiate(pack.LoadAllAssets<GameObject>().Single());
                root.SetActive(true);
                skin = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                skin.enabled = skin.updateWhenOffscreen = true;
                skin.gameObject.layer = 22;
                var shader = CharacterAsset.ResolveRenderer(p, pack, shared, skin);
                fx = new Portrait(p, shader);
                fx.SetCompositeContract(PreviewStageTests.RawCrc(id));
                fx.Track(skin, null);
                fx.SetPreview(skin, true);
                style.Apply(fx);
                eyes=new EyeDriver(p,skin,fx,null,new EyeSettings());
                eyes.shade.Begin(skin);
                var pose = new Mesh();
                try {
                    skin.BakeMesh(pose);
                    pose.RecalculateBounds();
                    skin.localBounds = pose.bounds;
                } finally { Object.DestroyImmediate(pose); }
            } catch { Dispose(); throw; }
        }
        public void Place(float x) {
            root.transform.position += new Vector3(x,0,0) - skin.bounds.center;
        }
        public void UpdateLids() => eyes.shade.Begin(skin);
        public void Dispose() {
            eyes?.Dispose();
            fx?.Dispose();
            if (root) Object.DestroyImmediate(root);
            if (pack) pack.Unload(true);
        }
    }

    public static void Run() {
        using var resources = new PortraitResources(part => AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-" + part.ToLowerInvariant() + ".bundle")));
        resources.LoadEyes(error => throw new InvalidOperationException(error));
        resources.Activate();
        var style = new PortraitStyle();
        style.Apply(resources.Contour, 1);
        var previous = RenderTexture.active;
        var scissor = PortraitPlatform.Scissor;
        var shared = AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam = new GameObject("Budget").AddComponent<Camera>();
        cam.enabled = false;
        cam.renderingPath = RenderingPath.DeferredShading;
        cam.allowHDR = cam.allowMSAA = false;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.09f,.12f,.15f,.27f);
        cam.transform.SetPositionAndRotation(new Vector3(0,0,3), Quaternion.LookRotation(Vector3.back));
        cam.cullingMask = 1 << 22;
        try {
            using var a = new Subject("Daniya", shared, style);
            using var b = new Subject("Perlica", shared, style);
            PortraitPlatform.Scissor = false;
            foreach (var dims in new[] { (1920,1080), (3840,2160), (5420,2464), (1280,720) })
                Compare(cam, a, b, dims.Item1, dims.Item2);
            MeasurePasses(cam,a,b,style);
            b.root.SetActive(false);
            MeasureActor(cam,a,style,"Daniya");
            DanceDepth(cam,a,"Daniya");
            a.root.SetActive(false);
            b.root.SetActive(true);
            MeasureActor(cam,b,style,"Perlica");
            DanceDepth(cam,b,"Perlica");
            a.root.SetActive(true);
            b.root.SetActive(false);
            Shadows(cam,a);
            a.fx.Detach(cam); b.fx.Detach(cam);
            Require(cam.commandBufferCount == 0, "Camera retained stale commands");
            Debug.Log("RENDER BUDGET PASS");
        } finally {
            PortraitPlatform.Scissor = scissor;
            RenderTexture.active = previous;
            Object.DestroyImmediate(cam.gameObject);
            shared.Unload(true);
        }
    }

    // A/B/C mirrored rounds. One readback drains the queue per frame so the
    // editor comparison includes GPU completion. Never report these as EFT FPS.
    public static void Lighting() {
        Require(Application.isBatchMode,"batch only");
        using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
        resources.LoadEyes(error => throw new InvalidOperationException(error));
        resources.Activate();
        var style=new PortraitStyle();
        style.rig.transition=0;
        style.Apply(resources.Contour,1);
        Portrait.SetSunZenith(115);
        foreach(var lamp in Object.FindObjectsByType<Light>())lamp.enabled=false;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight=Color.black;
        var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam=new GameObject("Incident budget").AddComponent<Camera>();
        cam.enabled=false;
        cam.renderingPath=RenderingPath.DeferredShading;
        cam.allowHDR=true;cam.allowMSAA=false;
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color(.09f,.12f,.15f,.27f);
        cam.transform.SetPositionAndRotation(new Vector3(0,0,3.2f),Quaternion.LookRotation(Vector3.back));
        cam.fieldOfView=50;cam.cullingMask=1<<22;
        var key=new GameObject("warm key").AddComponent<Light>();
        key.type=LightType.Point;key.range=4;key.intensity=4;
        key.transform.position=new Vector3(.36f,1.32f,.83f);
        key.color=new Color(1,.77f,.57f);
        var old=PortraitPlatform.Scissor;
        try {
            // Exercise the same shader crop used when the player strips scissor.
            PortraitPlatform.Scissor=false;
            foreach(var id in new[]{"Perlica","Daniya"}){
                using var subject=new Subject(id,shared,style);
                subject.Place(0);
                subject.fx.SetPreview(subject.skin,false);
                foreach(int height in new[]{1080,2160})LightRounds(cam,subject,id,height);
                Require(cam.commandBufferCount==0,"incident view leaked");
            }
            Debug.Log("LIGHT COST PASS");
        } finally {
            PortraitPlatform.Scissor=old;
            Portrait.SetLighting(null);
            Object.DestroyImmediate(key.gameObject);
            Object.DestroyImmediate(cam.gameObject);
            shared.Unload(true);
        }
    }

    static void LightRounds(Camera cam,Subject subject,string role,int h) {
        int w=h*16/9;
        var previous=RenderTexture.active;
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGBHalf);
        var sync=new Texture2D(1,1,TextureFormat.RGBA32,false);
        var group=new Portrait.Batch{Primary=true,Transient=true,Partition=true};
        var fx=subject.fx;
        var watch=new System.Diagnostics.Stopwatch();
        const int count=61;
        var submit=new double[count];
        var frame=new double[count];
        int draws=-1;
        long body=0,head=0;
        try {
            cam.targetTexture=target;
            int round=0;
            // Each mode occurs equally often at both ends and in the middle.
            foreach(char phase in "ABCCBABCAACBCABBAC"){
                round++;
                bool unified=phase!='A',native=phase=='C';
                group.UnifiedOverride=unified;
                group.DeferredOverride=native;
                group.CheckRound=native?round:0;
                for(int i=round==1?-70:-16;i<count;i++){
                    group.Reset();
                    group.VerifyIncident=native&&i<0;
                    watch.Restart();
                    bool ok=fx.PreparePlayer(cam,group,Portrait.Vision.Visible);
                    long prepared=watch.ElapsedTicks;
                    cam.Render();
                    RenderTexture.active=target;
                    sync.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    watch.Stop();
                    Require(ok&&fx.LastLocalLights==1&&(fx.LastUnified>0)==unified,"wrong light selection");
                    Require((fx.LastIncidentPixels>0)==native,fx.IncidentStatus??"native tile");
                    if(i<0){
                        if(i==-16&&native)UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                        continue;
                    }
                    Require(!native||fx.LastIncidentCheck>0,"missing native overlap");
                    if(draws<0){draws=fx.CasterDraws;body=fx.BodyPixels;head=fx.HeadPixels;}
                    Require(fx.CasterDraws==draws&&body==fx.BodyPixels&&head==fx.HeadPixels,"shadow workload changed");
                    submit[i]=prepared*1000d/System.Diagnostics.Stopwatch.Frequency;
                    frame[i]=watch.Elapsed.TotalMilliseconds;
                }
                Array.Sort(submit);Array.Sort(frame);
                Debug.Log(FormattableString.Invariant($"LIGHT COST role={role} h={h} round={round} mode={phase} n={count} prep={submit[30]:F4} total={frame[30]:F4} p95={frame[57]:F4} pixels={fx.LastIncidentPixels} hits={fx.LastIncidentCheck} casters={draws} body={body} head={head}"));
            }
        } finally {
            fx.Detach(cam);cam.targetTexture=null;RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(sync);
        }
    }

    // Offline attribution only. These interventions change the image and
    // are never applied to a live camera or written to workshop settings.
    static void MeasurePasses(Camera cam, Subject a, Subject b, PortraitStyle style) {
        if (Environment.GetEnvironmentVariable("CB_PASS_BENCH")!="1") return;
        var active=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(3840,2160,24,RenderTextureFormat.ARGB32);
        var sync=new Texture2D(1,1,TextureFormat.RGBA32,false);
        var batch=new Portrait.Batch { Transient=true, Partition=true };
        var timer=new System.Diagnostics.Stopwatch();
        double[] elapsed=new double[61], prepare=new double[61];
        try {
            cam.targetTexture=rt;
            cam.transform.position=new Vector3(0,0,3);
            cam.fieldOfView=60;
            cam.ResetProjectionMatrix();
            a.Place(-1.17f); b.Place(1.17f);
            // Balanced rows. Each intervention follows every other one once.
            foreach(char phase in "WABDCBCADCDBADACB") {
                bool ink=phase!='B'&&phase!='D', shadows=phase!='C'&&phase!='D';
                Portrait.SetIllustration(style.transmission,ink?style.line:0);
                a.fx.SetShadows(shadows?style.shadows:0,style.softness);
                b.fx.SetShadows(shadows?style.shadows:0,style.softness);
                for(int i=phase=='W'?-120:-12;i<elapsed.Length;++i) {
                    timer.Restart();
                    batch.Reset();
                    bool ok=a.fx.PrepareOverview(cam,batch)&&b.fx.PrepareOverview(cam,batch);
                    long submitted=timer.ElapsedTicks;
                    cam.Render();
                    RenderTexture.active=rt;
                    sync.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    timer.Stop();
                    Require(ok && batch.Groups==1,"pass benchmark layout");
                    if(i<0)continue;
                    prepare[i]=submitted*1000d/System.Diagnostics.Stopwatch.Frequency;
                    elapsed[i]=timer.Elapsed.TotalMilliseconds;
                }
                if(phase=='W')continue;
                Array.Sort(prepare);Array.Sort(elapsed);
                Debug.Log($"PASS COST {phase} ink={ink} shadows={a.fx.CasterDraws+b.fx.CasterDraws} prep={prepare[30]:F4} total={elapsed[30]:F4} p95={elapsed[57]:F4} ms");
            }
        } finally {
            a.fx.Detach(cam);b.fx.Detach(cam);
            Portrait.SetIllustration(style.transmission,style.line);
            style.Apply(a.fx);style.Apply(b.fx);
            cam.targetTexture=null;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(sync);
        }
    }

    // Synchronous 4K lab comparison. Read back one pixel to include GPU
    // completion. Never interpret this wall time as live raid or GPU time.
    static void MeasureActor(Camera cam,Subject a,PortraitStyle style,string id) {
        var mesh=a.skin.sharedMesh;
        var mats=a.fx.InstancePaint(a.skin);
        var textures=new System.Collections.Generic.HashSet<Texture>();
        long indices=0;
        for(int j=0;j<mats.Length;j++) {
            indices+=mesh.GetIndexCount(j);
            foreach(var key in mats[j].GetTexturePropertyNames()) {
                var texture=mats[j].GetTexture(key);
                if(texture)textures.Add(texture);
            }
        }
        bool orbit=mats[0].FindPass("CBOrbitVisibleV1")>=0;
        long bytes=indices*(mesh.indexFormat==UnityEngine.Rendering.IndexFormat.UInt16?2:4);
        long texels=textures.Sum(t=>(long)t.width*t.height);
        Debug.Log($"ACTOR COST {id} vertices={mesh.vertexCount} triangles={indices/3} indicesBytes={bytes} slots={mats.Length} shapes={mesh.blendShapeCount} bones={mesh.bindposes.Length} textures={textures.Count} texels={texels} orbit={orbit}");
        if(Environment.GetEnvironmentVariable("CB_ACTOR_BENCH")!="1")return;
        var active=RenderTexture.active;
        var pos=cam.transform.position;
        var rt=RenderTexture.GetTemporary(3840,2160,24,RenderTextureFormat.ARGB32);
        var sync=new Texture2D(1,1,TextureFormat.RGBA32,false);
        var batch=new Portrait.Batch { Transient=true,Partition=true };
        var timer=new System.Diagnostics.Stopwatch();
        double[] elapsed=new double[61];
        try {
            cam.targetTexture=rt;
            cam.transform.position=new Vector3(0,0,2.25f);
            a.Place(0);
            a.fx.SetPreview(a.skin,false);
            // A full, B no ink, C no shadows, D neither. R replays the
            // legacy depth draw on exactly the same mesh and pose.
            foreach(char phase in "WABDCBCADCDBADACB"+(orbit?"RAARARRA":"")) {
                bool ink=phase!='B'&&phase!='D',shadows=phase!='C'&&phase!='D';
                batch.ForceOrbitReplay=phase=='R';
                Portrait.SetIllustration(style.transmission,ink?style.line:0);
                a.fx.SetShadows(shadows?style.shadows:0,style.softness);
                for(int i=phase=='W'?-90:-10;i<elapsed.Length;i++) {
                    timer.Restart();
                    batch.Reset();
                    bool ok=a.fx.PreparePlayer(cam,batch,Portrait.Vision.Visible,a.skin);
                    cam.Render();
                    RenderTexture.active=rt;
                    sync.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    timer.Stop();
                    Require(ok&&a.fx.LastFusedOrbit==(orbit&&phase!='R'),"actor benchmark path");
                    if(i>=0)elapsed[i]=timer.Elapsed.TotalMilliseconds;
                }
                if(phase=='W')continue;
                Array.Sort(elapsed);
                Debug.Log($"COST {id} {phase} fused={a.fx.LastFusedOrbit} shadows={a.fx.CasterDraws} total={elapsed[30]:F4} p95={elapsed[57]:F4} ms");
            }
        } finally {
            a.fx.Detach(cam);
            a.fx.SetPreview(a.skin,true);
            Portrait.SetIllustration(style.transmission,style.line);
            style.Apply(a.fx);
            cam.transform.position=pos;
            cam.targetTexture=null;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(sync);
        }
    }

    // Suppress only the native scene draw, after the portrait has been
    // submitted. A solid occluder must still win with the repair active.
    static void DanceDepth(Camera cam,Subject a,string id) {
        const int w=640,h=360;
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
        var frame=new Texture2D(w,h,TextureFormat.RGBA32,false);
        var prior=RenderTexture.active;
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
        var mat=new Material(Shader.Find("Unlit/Color")){color=Color.green};
        var pos=cam.transform.position;
        var rot=cam.transform.rotation;
        var mask=cam.cullingMask;
        var fx=a.fx;
        try {
            wall.layer=21;
            wall.GetComponent<Renderer>().sharedMaterial=mat;
            wall.transform.localScale=new Vector3(12,12,.05f);
            cam.targetTexture=target;
            a.Place(0);
            fx.SetPreview(a.skin,false);
            var batch=new Portrait.Batch{Transient=true};
            Color32[] Draw(bool omit,bool repair,bool cover=false) {
                wall.SetActive(cover);
                cam.cullingMask=mask|(1<<21);
                batch.Reset();
                Require(fx.PreparePlayer(cam,batch,Portrait.Vision.Visible,repair?a.skin:null),"orbit prepare "+fx.Status);
                if(omit&&!cover)
                    cam.cullingMatrix=cam.projectionMatrix*Matrix4x4.Translate(new Vector3(100,0,0))*cam.worldToCameraMatrix;
                else if(omit)cam.cullingMask=1<<21;
                try { cam.Render(); }
                finally { cam.ResetCullingMatrix(); }
                RenderTexture.active=target;
                frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
                return frame.GetPixels32();
            }
            bool orbit=fx.InstancePaint(a.skin)[0].FindPass("CBOrbitVisibleV1")>=0;
            foreach(int yaw in new[]{0,45,90,135,180,225,270,315}){
                var angle=Quaternion.Euler(0,yaw,0);
                cam.transform.SetPositionAndRotation(angle*pos,angle*rot);
                wall.transform.SetPositionAndRotation(cam.transform.position*.5f,angle);
                var normal=Draw(false,false);
                var missing=Draw(true,false);
                var restored=Draw(true,true);
                Require(fx.LastFusedOrbit==orbit,"orbit depth path "+id);
                batch.ForceOrbitReplay=true;
                var replay=Draw(true,true);
                Require(!fx.LastFusedOrbit,"forced replay ignored");
                batch.ForceOrbitReplay=false;
                var intact=Draw(false,true);
                var covered=Draw(true,true,true);
                var baseline=Draw(true,false,true);
                var center=baseline[h/2*w+w/2];
                Require(center.g>150 && center.r<40 && center.b<40,"missing opaque wall");
                int lost=0,recovered=0,changed=0,leaks=0;
                int Diff(Color32 a0,Color32 b0)=>Math.Abs(a0.r-b0.r)+Math.Abs(a0.g-b0.g)+Math.Abs(a0.b-b0.b);
                for(int i=0;i<normal.Length;i++){
                    if(Diff(normal[i],missing[i])>60){
                        lost++;
                        if(Diff(normal[i],restored[i])<20)recovered++;
                    }
                    if(Diff(normal[i],intact[i])>10||Diff(restored[i],replay[i])>10)changed++;
                    if(Diff(covered[i],baseline[i])>10)leaks++;
                }
                Debug.Log($"ORBIT DEPTH {id} yaw={yaw} lost={lost} recovered={recovered} changed={changed} leaks={leaks} fused={orbit}");
                Require(lost>100&&recovered==lost&&changed==0&&leaks==0,"orbit occlusion "+id+" "+yaw);
            }
        } finally {
            fx.Detach(cam);
            fx.SetPreview(a.skin,true);
            cam.cullingMask=mask;
            cam.transform.SetPositionAndRotation(pos,rot);
            cam.targetTexture=null;
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(frame);
            Object.DestroyImmediate(wall);
            Object.DestroyImmediate(mat);
        }
    }

    static void Shadows(Camera cam, Subject a) {
        const int w=1920, h=1080;
        var rt = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
        var active = RenderTexture.active;
        var frame = new Texture2D(w,h,TextureFormat.RGBA32,false);
        cam.targetTexture=rt;
        var batch = new Portrait.Batch { Transient=true };
        var fx=a.fx;
        a.Place(0);
        fx.SetPreview(a.skin,false);
        try {
            byte[] Draw(float z,float fov,bool adaptive,float power=.31f,float x=.25f) {
                cam.transform.position=new Vector3(0,0,z);
                cam.fieldOfView=fov;
                cam.ResetProjectionMatrix();
                batch.Reset();
                fx.AdaptiveShadows=adaptive;
                fx.SetShadows(power,.56f,new Vector3(x,.4f,1));
                Require(fx.PreparePlayer(cam,batch,Portrait.Vision.Visible),"player "+fx.Status);
                cam.Render();
                RenderTexture.active=rt;
                frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
                Debug.Log($"SHADOW z={z} fov={fov} adaptive={adaptive} body={fx.BodyPixels} head={fx.HeadPixels} draws={fx.CasterDraws}");
                return frame.GetRawTextureData();
            }
            // The legacy and paired shadow passes must project identical casters.
            // Atlas rasterisation may round a near-edge texel differently.
            bool pair=SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 &&
                SystemInfo.supportsGeometryShaders && fx.InstancePaint(a.skin)[0].FindPass("CBPairedDepthV1")>=0;
            if(pair){
                void CompareFields(float z,float fov,float x){
                    batch.SeparateFields=true;
                    byte[] split;
                    try { split=Draw(z,fov,false,.31f,x); }
                    finally { batch.SeparateFields=false; }
                    int full=fx.CasterDraws;
                    var both=Draw(z,fov,false,.31f,x);
                    Require(full==2*a.skin.sharedMaterials.Length && fx.CasterDraws*2==full,"paired shadow submission");
                    int different=0,max=0;
                    for(int i=0;i<both.Length;i++){
                        int delta=Math.Abs(both[i]-split[i]);
                        if(delta>0){different++;max=Math.Max(max,delta);}
                    }
                    Require(different<both.Length/1000 && max<=8,"paired shadow drift "+different+" peak="+max);
                    Debug.Log($"PAIRED DEPTH PASS z={z} fov={fov} draws={full}/{fx.CasterDraws} different={different} peak={max}");
                }
                CompareFields(2.25f,60,.25f);
                CompareFields(2.25f,60,-.75f);
                fx.ShadowQuality=2;
                CompareFields(1.8f,18,.25f);
                fx.ShadowQuality=1;
            }
            var near=Draw(3,60,false);
            Require(near.SequenceEqual(Draw(3,60,true)) && fx.BodyPixels==1024L*1024 && fx.CasterDraws>0,"near shadows");
            Require(!near.SequenceEqual(Draw(3,60,true,.31f,-.75f)),"key change");
            Require(near.SequenceEqual(Draw(3,60,true)),"key restore");
            Draw(4.7f,34,false);
            Require(fx.HeadPixels==1024L*1024,"middle baseline");
            Draw(4.7f,34,true);
            Require(fx.HeadPixels==512L*512 && fx.BodyPixels==512L*512,"middle head");
            Draw(4.7f,18,true);
            Require(fx.CasterDraws==2*a.skin.sharedMaterials.Length,"different map sizes must split");
            Require(fx.HeadPixels==1024L*1024,"head zoom");
            var far=Draw(14,60,false);
            var reduced=Draw(14,60,true);
            int changed=0,peak=0;
            for(int i=0;i<far.Length;++i) {
                int d=Math.Abs(far[i]-reduced[i]);
                if(d>0){++changed;peak=Math.Max(peak,d);}
            }
            Require(fx.BodyPixels==256L*256 && fx.HeadPixels==0,"far budget");
            Require(peak<=10,"excessive shadow error "+peak);
            batch.ShadowOverride=false;
            Require(far.SequenceEqual(Draw(14,60,true)),"A shadow override");
            batch.ShadowOverride=true;
            Require(reduced.SequenceEqual(Draw(14,60,false)),"B shadow override");
            batch.ShadowOverride=null;
            fx.SetPerformanceLight(a.skin,true);
            Draw(14,60,true);
            Require(fx.BodyPixels==256L*256,"world lighting fallback");
            fx.SetPerformanceLight(a.skin,false);
            fx.ShadowQuality=2;
            Draw(14,60,true);
            Require(fx.BodyPixels==512L*512,"high quality");
            fx.ShadowQuality=1;
            Draw(14,18,true);
            Require(fx.BodyPixels==512L*512,"zoom");
            Draw(3,60,true,0);
            Require(fx.LastMaps==0 && fx.CasterDraws==0 && fx.BodyPixels+fx.HeadPixels==0,"zero strength");
            Require(near.SequenceEqual(Draw(3,60,true)),"near restore");
            Debug.Log($"SHADOW DELTA changedChannels={changed} peak={peak}");
            Debug.Log("SHADOW PASS");
        } finally {
            fx.Detach(cam);
            cam.targetTexture=null;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(frame);
        }
    }

    static void Compare(Camera cam, Subject a, Subject b, int w, int h) {
        var rt = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
        var active = RenderTexture.active;
        var frame = new Texture2D(w,h,TextureFormat.RGBA32,false);
        cam.targetTexture = rt;
        cam.fieldOfView = 60;
        cam.ResetProjectionMatrix();
        cam.transform.position = new Vector3(0,0,3);
        var batch = new Portrait.Batch();
        try {
            void Render(bool temp, bool partition, int groups, Subject first, Subject second) {
                batch.Reset();
                batch.Transient = temp;
                batch.Partition = partition;
                Require(first.fx.PrepareOverview(cam,batch), "first missing " + first.fx.Status);
                Require(second.fx.PrepareOverview(cam,batch), "second missing " + second.fx.Status);
                Require(batch.Active == 2 && batch.Groups == groups && second.fx.SharedWith(cam) == (groups == 1),
                    $"partition {w} groups={batch.Groups} expected={groups} first={first.fx.Status}/{first.fx.LastStrokeName}/{first.fx.Temporary(cam)} second={second.fx.Status}/{second.fx.LastStrokeName}/{second.fx.Temporary(cam)}");
                Require(first.fx.Temporary(cam) == temp && (groups == 1 || second.fx.Temporary(cam) == temp),
                    "Unexpected attachment lifetime");
                Require(first.fx.Regions(cam) == 3-groups, "Wrong resolve count");
                cam.Render();
                RenderTexture.active = rt;
                frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
            }
            void Match(byte[] reference,string label) {
                var actual = frame.GetRawTextureData<byte>();
                int changed=0,peak=0;
                for (int i=0; i<reference.Length; ++i) {
                    int diff=Math.Abs(reference[i]-actual[i]);
                    if(diff>0){++changed;peak=Math.Max(peak,diff);}
                }
                Require(changed==0,$"{label} {w} changed={changed} peak={peak}");
            }
            a.Place(-1.17f); b.Place(1.17f);
            Render(false,false,2,a,b);
            var expected=frame.GetRawTextureData();
            int left=0,right=0;
            for(int i=0;i<expected.Length;i+=4)
                if(expected[i]+2*expected[i+1]+expected[i+2]>=384){
                    if(i/4%w<w/2)++left;else ++right;
                }
            Require(left>400 && right>400,"Empty dual portrait");
            Render(true,false,2,a,b);
            Match(expected,"temporary");
            Render(true,true,1,a,b);
            Match(expected,"disjoint");
            Require(a.fx.ReadWork(cam,out long bytes,out int area) && bytes==4L*w*h &&
                !b.fx.ReadWork(cam,out _,out _) && !a.fx.PreviewCapture(cam) && !a.fx.LensTarget(cam),
                "Shared temporary exposed to a borrower");
            Render(true,true,1,b,a);
            Match(expected,"reverse");
            Debug.Log($"DUAL METRICS {w}x{h} bytes={2*bytes}->{bytes} regions={area} lit={left}/{right} diff=0");
            if (w==1920) {
                PortraitPlatform.Scissor=true;
                try {
                    Render(true,false,2,a,b);
                    Match(expected,"native pooled");
                    Render(true,true,1,a,b);
                    Match(expected,"native to partition");
                    Render(true,false,2,a,b);
                    Match(expected,"partition to native");
                } finally { PortraitPlatform.Scissor=false; }
            }
            Debug.Log($"DUAL CAPTURE PASS {w}x{h}");
            // Keep the same depth, post stack and pose. Synchronize with a
            // single pixel, excluding attachment changes and warmup frames.
            if (w==3840 && Environment.GetEnvironmentVariable("CB_RESOLVE_BENCH")=="1") {
                var sync=new Texture2D(1,1,TextureFormat.RGBA32,false);
                try {
                    var watch=new System.Diagnostics.Stopwatch();
                    // Warm the whole camera first. Two complementary blocks
                    // limit bias from clock ramp-up and ordering.
                    foreach(char phase in "WABBABAAB") {
                        bool grouped=phase=='B';
                        batch.Transient=batch.Partition=grouped;
                        double[] times=new double[61];
                        for(int i=phase=='W'?-120:-12;i<times.Length;i++) {
                            watch.Restart();
                            batch.Reset();
                            bool ok=a.fx.PrepareOverview(cam,batch)&&b.fx.PrepareOverview(cam,batch);
                            cam.Render();
                            RenderTexture.active=rt;
                            sync.ReadPixels(new Rect(0,0,1,1),0,0,false);
                            watch.Stop();
                            Require(ok&&batch.Groups==(grouped?1:2),"unexpected benchmark group");
                            if(i>=0)times[i]=watch.Elapsed.TotalMilliseconds;
                        }
                        Array.Sort(times);
                        if(phase!='W')Debug.Log($"DUAL BENCH {w} phase={phase} n={times.Length} median={times[30]:F3} p95={times[57]:F3} ms");
                    }
                } finally { Object.DestroyImmediate(sync); }
            }
            a.Place(-.19f);b.Place(.19f);
            Render(false,false,2,a,b);
            expected=frame.GetRawTextureData();
            Render(true,true,2,a,b);
            Match(expected,"overlap");
            Render(true,true,2,b,a);
            var reversed=frame.GetRawTextureData();
            Render(false,false,2,b,a);
            Match(reversed,"overlap reverse");
            Render(true,true,2,a,b);
            Match(expected,"overlap restore order");
            a.Place(-1.17f);b.Place(1.17f);
            Render(true,true,1,a,b);
            b.fx.Detach(cam);
            b.root.SetActive(false);
            batch.Reset();
            Require(a.fx.PrepareOverview(cam,batch) && a.fx.Regions(cam)==1,"stale follower");
            cam.Render();
            b.root.SetActive(true);
            Render(true,true,1,a,b);
            Debug.Log("OVERLAP RESTORE PASS "+w);
        } finally {
            a.fx.Detach(cam);b.fx.Detach(cam);
            cam.targetTexture=null;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(frame);
        }
    }
}
