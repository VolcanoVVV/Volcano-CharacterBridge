using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static partial class RenderBudgetTests {
    public static void DayShelter() {
        Require(Application.isBatchMode,"batch only");
        string folder=RenderProof.Start("DayShelter");
        using var metrics=new StreamWriter(Path.Combine(folder,"samples.csv"));
        metrics.WriteLine("actor,variant,scene,view,t,cover,blocked,enclosure,side,top,solar,minimum,glass,privateMix,sharedMix,shade");
        using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
        resources.LoadEyes(error=>throw new InvalidOperationException(error));
        resources.Activate();
        var style=new PortraitStyle();
        var rig=style.rig;
        rig.transition=0;
        rig.screenMeter=false;
        style.Apply(resources.Contour,1);
        var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam=new GameObject("Shelter").AddComponent<Camera>();
        var sun=new GameObject("Key").AddComponent<Light>();
        var lamp=new GameObject("Local").AddComponent<Light>();
        var stage=new GameObject("Yard walls").transform;
        var blocks=Enumerable.Range(0,10).Select(i=>{
            var item=new GameObject("Cover"+i);item.layer=18;item.transform.SetParent(stage);
            return item.AddComponent<BoxCollider>();
        }).ToArray();
        int used=0;
        void Block(float x,float y,float z,float w,float h,float d){
            var b=blocks[used++];b.transform.localPosition=new Vector3(x,y,z);b.size=new Vector3(w,h,d);
            b.enabled=true;
        }
        var prior=RenderTexture.active;
        var output=RenderTexture.GetTemporary(760,680,24,RenderTextureFormat.ARGBHalf);
        var read=new Texture2D(output.width,output.height,TextureFormat.RGB24,false);
        var observer=Portrait.ObserveLight;
        using var movement=new StreamWriter(Path.Combine(folder,"movement.csv"));
        movement.WriteLine("actor,variant,tick,time,x,actorX,cameraX,cheekY,cover0,cover,blocked0,blocked,side0,side,walls0,walls,level,age,open,solar,field,bright,reach,energy,shade,privateMix,sharedMix,rays");
        using var rates=new StreamWriter(Path.Combine(folder,"cadence.csv"));
        rates.WriteLine("actor,variant,hz,t,cheekY,rays,cover,sky,shade");
        using var headings=new StreamWriter(Path.Combine(folder,"headings.csv"));
        headings.WriteLine("actor,scene,yaw,phase,reach,side,shade,sky,minimum,enclosure,rays");
        using var dusk=new StreamWriter(Path.Combine(folder,"dusk.csv"));
        dusk.WriteLine("actor,zenith,level,available,shade,sky,minimum");
        var clock=ActorShadows.ReplayTime;
        var test=Portrait.DayOverride;
        var observeRays=Portrait.TraceSky;
        var holdSky=Portrait.FreezeSky;
        var previous35=Portrait.Benchmark35;
        var old33=Portrait.Compare33;var old2=Portrait.CompareV2;
        var batch=new Portrait.Batch{Primary=true,UnifiedOverride=true,DeferredOverride=false};
        Portrait.LightReport report=default;
        float time=0;
        try {
            foreach(var light in Object.FindObjectsByType<Light>())light.enabled=false;
            Portrait.FreezeSky=false;Portrait.Benchmark35=null;
            Portrait.Compare33=Portrait.CompareV2=false;
            Portrait.TraceSky=true;
            Portrait.ObserveLight=r=>report=r;
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=Color.black;
            Portrait.SetEnvironment(.72f,1,0,1<<18);
            cam.enabled=false;cam.targetTexture=output;
            cam.renderingPath=RenderingPath.DeferredShading;
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
            cam.allowHDR=true;cam.allowMSAA=false;cam.fieldOfView=25;cam.nearClipPlane=.015f;cam.cullingMask=1<<22;
            sun.type=LightType.Directional;sun.color=new Color(1,.89f,.76f);
            lamp.type=LightType.Point;lamp.range=3;lamp.intensity=2;lamp.color=Color.red;
            foreach(string id in new[]{"Daniya","Perlica"}){
                using var actor=new Subject(id,shared,style);
                var skin=actor.skin;
                var fx=actor.fx;
                fx.SetPreview(skin,false);
                var gaze=actor.profile.art.role.gaze;
                var bones=skin.bones;
                Transform Bone(params string[] names)=>bones.FirstOrDefault(t=>t&&names.Contains(t.name));
                var left=Bone(gaze?.left,"eye_l","L_eye","LeftEye","左目");
                var right=Bone(gaze?.right,"eye_r","R_eye","RightEye","右目");
                var root=Bone(actor.profile.root);
                Require(left&&right&&root,"anchors "+id);
                float h=skin.sharedMesh.bounds.size.y*skin.transform.lossyScale.y;
                var eyes=(left.position+right.position)*.5f;
                var forward=skin.transform.forward;
                var chest=root.position+Vector3.up*.27f;
                void Aim(bool whole,float yaw=0){
                    var target=eyes-Vector3.up*((whole?.41f:.14f)*h);
                    cam.transform.position=target+Quaternion.Euler(0,yaw,0)*forward*((whole?.53f:.255f)*h/Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad));
                    cam.transform.LookAt(target);
                }
                void Dome(string scene){
                    if(scene=="Unknown")Portrait.SetSunZenith(-1);
                    else if(scene=="Black"||scene.StartsWith("Night"))Portrait.SetDaySky(scene=="Black"?48:115,Color.black,Color.black);
                    else Portrait.SetDaySky(48,new Color(.22f,.32f,.38f),new Color(.38f,.43f,.55f));
                }
                void Place(string scene,float yaw){
                    foreach(var b in blocks)b.enabled=false;
                    used=0;
                    stage.position=chest;
                    stage.rotation=Quaternion.Euler(0,yaw,0);
                    lamp.enabled=scene=="NightRed"||scene=="DayRed";
                    lamp.transform.position=eyes+forward*.64f+Vector3.right*.35f;
                    sun.enabled=scene!="Cloud"&&scene!="CloudShelf"&&scene!="Black"&&scene!="Unknown"&&!scene.StartsWith("Night");
                    sun.intensity=1.1f;
                    sun.transform.forward=stage.rotation*new Vector3(.65f,-1,0);
                    if(scene=="Back")sun.transform.forward=new Vector3(.37f,-.82f,1);
                    RenderSettings.sun=sun.enabled?sun:null;
                    if(scene=="Shade"||scene=="Awning"||scene=="Alley"||scene=="Room"){
                        stage.position=skin.bounds.center;
                        Block(-.89f,.85f,0,.1f,5.4f,24);
                        if(scene!="Shade"){
                            Block(0,1.67f,0,6,.2f,6);
                            Block(0,.9f,2.7f,24,5.4f,.1f);Block(0,.9f,-2.7f,24,5.4f,.1f);
                            if(scene!="Awning")Block(scene=="Room"?2.7f:15,.85f,0,.1f,5.4f,24);
                        }
                    }
                    if(scene=="Shelf"||scene=="Far15"||scene=="Far25"||scene=="Near"||scene=="Sealed"||scene=="Deep"||
                       scene=="Door"||scene=="CloudShelf"||scene=="DayRed"||scene=="Slit"||scene=="Thin"){
                        // Depth measured from the chest to the front edge. A long roof and one back wall.
                        float depth=scene=="Deep"?9:3.8f;
                        Block((depth-2)*.5f,1.38f,0,depth+2,scene=="Thin"?.024f:.12f,25);
                        Block(-1.98f,.2f,0,.1f,5,25);
                        if(scene=="Far15"||scene=="Far25"||scene=="Near"||scene=="Sealed"||scene=="Door"||scene=="Slit"){
                            float wall=scene=="Far15"?15:scene=="Far25"?25:3.68f;
                            float top=scene=="Near"?.42f:scene=="Door"?1.54f:1.96f;
                            if(scene=="Door"||scene=="Slit"){
                                float gap=scene=="Slit"?.16f:2.8f;
                                for(int i=-1;i<=1;i+=2)Block(wall,.4f,i*(8+gap*.5f),.1f,5,16);
                                Block(wall,top+.72f,0,.1f,1.44f,6);
                            }else Block(wall,top-1.8f,0,.1f,3.6f,62);
                            Block(0,top-1.8f,wall,60,3.6f,.1f);Block(0,top-1.8f,-wall,60,3.6f,.1f);
                        }
                    }
                    Physics.SyncTransforms();
                    ActorShadows.ResetLights();
                }
                void Draw(Portrait.Vision vision=Portrait.Vision.Visible){
                    batch.Reset();report=default;
                    Require(fx.PreparePlayer(cam,batch,vision),"prepare "+id);
                    cam.Render();
                    Require(report.camera==cam&&report.width==output.width,"no observation "+id);
                }
                void Save(string variant,string state,string view){
                    var r=report;
                    metrics.WriteLine(FormattableString.Invariant($"{id},{variant},{state},{view},{time:F3},{r.cover:F4},{r.blocked:F4},{r.enclosure:F4},{r.side:F4},{Portrait.WorkingY(r.skyOut):F6},{r.sun:F5},{r.minimum:F5},{r.glass:F4},{r.dayMix:F4},{r.sharedMix:F4},{r.shade:F5}"));
                    RenderTexture.active=output;
                    read.ReadPixels(new Rect(0,0,output.width,output.height),0,0);
                    File.WriteAllBytes(Path.Combine(folder,$"{id}-{variant}-{state}-{view}.png"),read.EncodeToPNG());
                }
                void Mode(string label){
                    Portrait.DayOverride=label switch {
                        "A"=>Portrait.DayMode.Legacy,"B"=>Portrait.DayMode.Diffuse,
                        "C"=>Portrait.DayMode.Openings,"D"=>Portrait.DayMode.Combined,
                        _=>Portrait.DayMode.Configured
                    };
                }
                // The bright and dim curves can meet even with a moon below the
                // daylight window. A stronger sky must not turn off a skin grade.
                void CheckSkinBand(){
                    if(id!="Daniya"||RoleModule.Find(id)==null)return;
                    var patch=new Texture2D(11,11,TextureFormat.RGB24,false);
                    var samples=new float[121];
                    try{
                        Place("Night",0);Mode("D");Aim(false);
                        sun.enabled=true;RenderSettings.sun=sun;
                        sun.color=new Color(.63f,.74f,1);
                        sun.transform.forward=(new Vector3(.58f,-.85f,0)-forward*.55f).normalized;
                        RenderSettings.ambientMode=AmbientMode.Trilight;
                        float high=0;
                        time+=3;
                        for(int i=0;i<=20;i++){
                            float gain=1.55f+.02f*i;
                            RenderSettings.ambientSkyColor=new Color(.142f,.182f,.255f)*gain;
                            RenderSettings.ambientEquatorColor=new Color(.072f,.091f,.14f)*gain;
                            RenderSettings.ambientGroundColor=new Color(.048f,.058f,.088f)*gain;
                            sun.intensity=.165f*gain;
                            ActorShadows.ResetLights();ActorShadows.ReplayTime=time+=.1f;
                            Dome("Night");Draw();
                            Require(Shader.GetGlobalVector("_CBLowLightSkin")==Vector4.zero,"skin uniform leaked");
                            RenderTexture.active=output;
                            patch.ReadPixels(new Rect(349,505,11,11),0,0);
                            var pixels=patch.GetPixels32();
                            for(int j=0;j<samples.Length;j++)samples[j]=.2126f*pixels[j].r+.7152f*pixels[j].g+.0722f*pixels[j].b;
                            Array.Sort(samples);
                            float cheek=samples[60];
                            if(i==0)Require(cheek>93&&cheek<114,"unexpected moonlit skin "+cheek);
                            Require(cheek>=high-2,"skin lost light crossing the day curve "+high+" -> "+cheek);
                            high=Math.Max(high,cheek);
                        }
                        Debug.Log("SKIN BAND PASS "+id);
                    }finally{
                        Object.DestroyImmediate(patch);
                        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
                        sun.color=new Color(1,.89f,.76f);Place("Outdoor",0);
                    }
                }
                void Moving(int hz){
                    rig.transition=.38f;
                    var at=actor.root.transform.position;
                    var ys=new float[121];
                    int reference=0;
                    var patch=new Texture2D(11,11,TextureFormat.RGB24,false);
                    try{
                        foreach(var variant in new[]{"A","B","C","D"}){
                            if(hz!=30&&variant!="A"&&variant!="D")continue;
                            Mode(variant);time+=3;
                            float start=time;
                            Place("Far15",0);
                            Aim(false);
                            var view=cam.transform.position;
                            float initial=0,prev=0;
                            int rays=0;
                            int step=hz/30;
                            for(int frame=0;frame<=hz*6;frame++){
                                int tick=frame/step;
                                float t=(float)frame/hz;
                                float x=6.4f*(1-Mathf.Clamp01((t-.4f)/1.5f)+Mathf.Clamp01((t-3.6f)/1.5f));
                                actor.root.transform.position=at+Vector3.right*x;
                                cam.transform.position=view+Vector3.right*x;
                                time=start+t;ActorShadows.ReplayTime=time;
                                if(frame%((hz+2)/4)==0)Dome("Far15");
                                Draw();
                                rays+=fx.LastSkyQueries;
                                Require(fx.LastSkyQueries<=12,"day query ceiling "+id+" "+hz);
                                // Only compare equal 1/30 s intervals, including at 120 Hz.
                                if(frame%step!=0)continue;
                                RenderTexture.active=output;
                                patch.ReadPixels(new Rect(349,507,11,11),0,0);
                                var pixels=patch.GetPixels32();
                                for(int i=0;i<ys.Length;i++)ys[i]=.2126f*pixels[i].r+.7152f*pixels[i].g+.0722f*pixels[i].b;
                                Array.Sort(ys);
                                if(tick==0)initial=ys[60];
                                if(variant=="D"){
                                    if(tick>0)Require(Math.Abs(ys[60]-prev)<initial*.12f,"discontinuity "+id+" "+tick);
                                    if(tick>=95&&tick<=105)Require(ys[60]>initial*.52f&&ys[60]<initial*.84f,"retention "+id);
                                    if(tick==180)Require(ys[60]>initial*.95f,"exit recovery "+id);
                                }
                                prev=ys[60];
                                var r=report;
                                var v=r.dayReading;
                                Require(v!=null&&fx.LastSkyQueries<=12&&v.hits<=12,"query budget "+id);
                                rates.WriteLine(FormattableString.Invariant($"{id},{variant},{hz},{t:F4},{ys[60]:F4},{rays},{r.cover:F4},{r.sky:F5},{r.shade:F5}"));
                                if(hz!=30)continue;
                                movement.WriteLine(FormattableString.Invariant($"{id},{variant},{tick},{t:F4},{x:F4},{v.center.x:F4},{v.camera.x:F4},{ys[60]:F4},{v.rawCover:F3},{r.cover:F4},{v.rawBlocked:F3},{r.blocked:F4},{v.rawSide:F4},{r.side:F4},{v.rawEnclosure:F4},{r.enclosure:F4},{v.skyLevel:F5},{v.skyAge:F4},{v.open:F5},{v.solar:F5},{v.field:F5},{v.bright:F5},{v.reach:F5},{v.energy:F5},{r.shade:F5},{r.dayMix:F4},{r.sharedMix:F4},{fx.LastSkyQueries}"));
                                if(tick==0||tick==34||tick==40||tick==48||tick==96||tick==134||tick==144||tick==180){
                                    read.ReadPixels(new Rect(0,0,output.width,output.height),0,0);
                                    File.WriteAllBytes(Path.Combine(folder,$"{id}-{variant}-frame{tick}.png"),read.EncodeToPNG());
                                }
                            }
                            if(variant=="A")reference=rays;
                            else Require(rays<=reference,"crossing query count "+id+" "+variant);
                            actor.root.transform.position=at;
                        }
                    }finally{actor.root.transform.position=at;Object.DestroyImmediate(patch);rig.transition=0;}
                }
                void Headings(){
                    // A long courtyard can lie between two cardinal rays. Check
                    // the whole quadrant in both phases of the angular filter.
                    Mode("D");Aim(false);
                    foreach(var state in new[]{"Shelf","Far15","Far25","Near","Deep","Awning","Alley","Room","Slit","Door","Sealed"}){
                        for(int yaw=0;yaw<=90;yaw+=5){
                            Place(state,yaw);
                            Mode("A");ActorShadows.ReplayTime=time+=3;Dome(state);Draw();
                            int limit=fx.LastSkyQueries;
                            Mode("D");time+=3;
                            float first=0;
                            for(int phase=0;phase<4;phase++){
                                time+=.12f;ActorShadows.ReplayTime=time;Dome(state);
                                Draw();
                                var v=report.dayReading;
                                Require(v!=null&&v.measured&&fx.LastSkyQueries<=12,"heading budget "+id+" "+state);
                                Require(fx.LastSkyQueries<=limit,"extra heading ray "+id+" "+state+" "+yaw);
                                if(phase<2)continue;
                                var signal=report.shade;
                                if(phase==2)first=signal;
                                Require(Math.Abs(first-signal)<.003f,"alternating day response "+id+" "+state+" "+yaw);
                                switch(state){
                                    case "Sealed":case "Room":
                                        Require(signal==0&&report.sky==0&&report.minimum==0,"closed wall leak "+id+" "+yaw);break;
                                    case "Slit":
                                        Require(signal<.10f,"slit treated as a wide entrance "+id+" "+yaw);break;
                                    case "Shelf":case "Far15":case "Far25":
                                        Require(signal>.55f,"open yard lost "+id+" "+state+" "+yaw);break;
                                    default:
                                        Require(signal>.15f&&signal<.5f,"blocked or overexposed opening "+id+" "+state+" "+yaw);break;
                                }
                                headings.WriteLine(FormattableString.Invariant($"{id},{state},{yaw},{phase},{v.reach:F4},{report.side:F4},{report.shade:F5},{report.sky:F5},{report.minimum:F5},{report.enclosure:F4},{fx.LastSkyQueries}"));
                            }
                        }
                    }
                }
                void CheckDepot(){
                    // Beyond the 26 m wall test a closed shed and an open dock
                    // look identical on the horizon. Keep the original plates'
                    // clock independent from this additional regression suite.
                    var resume=time;
                    rig.transition=0;
                    Aim(false);
                    foreach(int yaw in new[]{0,30,45}){
                        foreach(float up in new[]{1.38f,2.4f,12.5f}){
                            foreach(var shape in new[]{"Box","Lane","Portal"}){
                                float before=1;
                                foreach(float length in new[]{8f,15f,20f,35f,80f}){
                                    Place("Depot",yaw);
                                    float half=shape=="Lane"?4:length;
                                    Block(0,up,0,2*length+.16f,.12f,2*half+.16f);
                                    Block(-length,up*.5f-1,0,.16f,up+2,2*half+.3f);
                                    if(shape!="Portal")Block(length,up*.5f-1,0,.16f,up+2,2*half+.3f);
                                    for(int k=-1;k<=1;k+=2)Block(0,up*.5f-1,k*half,length*2+.3f,up+2,.16f);
                                    Physics.SyncTransforms();
                                    Mode("A");ActorShadows.ReplayTime=time+=3;Dome("Depot");Draw();
                                    int budget=fx.LastSkyQueries;
                                    Mode("D");time+=3;
                                    float stable=-1;
                                    string label=$"{id} {shape} {length} m roof={up} yaw={yaw}";
                                    for(int phase=0;phase<6;phase++){
                                        ActorShadows.ReplayTime=time+=.13f;Dome("Depot");Draw();
                                        var v=report.dayReading;
                                        Require(v!=null&&v.measured&&fx.LastSkyQueries<=budget&&budget<=12,"depot query budget "+label);
                                        if(shape!="Portal"){
                                            Require(v.reach==0&&report.shade==0&&report.sky==0&&report.minimum==0,"distant wall leak "+label);
                                        }
                                        if(phase==2)stable=report.shade;
                                        if(phase>2)Require(Math.Abs(stable-report.shade)<.003f,"depot pulse "+label);
                                    }
                                    if(shape!="Portal"||up>2.4f)continue;
                                    Require(stable<=before+.003f,"deep doorway brighter than near "+label);
                                    if(length<=20)Require(stable>.04f,"lost entrance "+label);
                                    if(length>=35)Require(stable==0,"overextended entrance "+label);
                                    before=stable;
                                }
                            }
                        }
                    }
                    // A continuous opening must not become a hard brightness
                    // step as the last low-angle sector leaves the entrance.
                    var at=actor.root.transform.position;
                    var view=cam.transform.position;
                    rig.transition=.38f;
                    try{
                        foreach(int angle in new[]{0,45}){
                            Place("Depot",angle);
                            Block(-35,2.4f,0,70.16f,.12f,70.16f);
                            Block(-70,.2f,0,.16f,4.4f,70.3f);
                            for(int k=-1;k<=1;k+=2)Block(-35,.2f,k*35,70.3f,4.4f,.16f);
                            Physics.SyncTransforms();
                            float start=time+3,last=0;
                            for(int frame=0;frame<=510;frame++){
                                float depth=Math.Clamp(Math.Min(frame-15,495-frame)*.15f-2,-2,31);
                                var offset=stage.rotation*Vector3.left*depth;
                                actor.root.transform.position=at+offset;
                                cam.transform.position=view+offset;
                                ActorShadows.ReplayTime=time=start+frame/30f;
                                if(frame%8==0)Dome("Depot");
                                Draw();
                                Require(fx.LastSkyQueries<=12,"depot walk budget");
                                if(depth>4)Require(Math.Abs(last-report.shade)<.17f,"sudden loss at "+depth+" m "+id);
                                if(frame==255)Require(report.shade==0&&report.sky==0,"deep depot "+id);
                                if(frame==50||frame==455)Require(report.shade>.5f,$"lost dock {id} yaw={angle} frame={frame} reach={report.dayReading.reach} shade={report.shade}");
                                last=report.shade;
                            }
                            actor.root.transform.position=at;cam.transform.position=view;
                        }
                    }finally{
                        actor.root.transform.position=at;cam.transform.position=view;
                        rig.transition=0;
                    }
                    time=resume;
                }
                void Lifetime(){
                    Mode("D");Aim(false);
                    void Step(float dt,string state,bool sky=true){
                        ActorShadows.ReplayTime=time+=dt;
                        if(sky)Dome(state);
                        Draw();
                        var v=report.dayReading;
                        Require(v!=null&&v.hits<=12&&fx.LastSkyQueries<=12,"diagnostic budget "+id);
                        Debug.Log($"SHELTER {id} {state} ray={fx.LastSkyQueries} side={report.side:F4} cover={report.cover:F3} field={v.field:F4} shade={report.shade:F4} freeze={v.frozen} held={v.held}");
                    }
                    Place("Shelf",0);Step(3,"Shelf");
                    Require(report.shade>.50f&&report.dayReading.measured&&report.dayReading.hits==fx.LastSkyQueries,"day signal "+id);
                    Require(report.dayReading.path.Take(report.dayReading.hits).Any(r=>r.layer==18&&r.distance>0),"hit witness "+id);
                    float exposure=report.shade;
                    Step(0,"second");
                    Require(fx.LastSkyQueries==0&&Math.Abs(report.shade-exposure)<.001f,"same clock reuse");
                    // A second real camera, not just a second draw on the primary.
                    var main=cam;
                    var lens=new GameObject("DayScope").AddComponent<Camera>();
                    try{
                        lens.CopyFrom(main);lens.enabled=false;
                        lens.transform.position=eyes+forward*20;
                        lens.transform.LookAt(eyes);lens.fieldOfView=9;
                        cam=lens;batch.Primary=false;Draw();
                        Require(report.distance>0&&report.distance<10&&fx.LastSkyQueries==0&&Math.Abs(report.shade-exposure)<.001f,
                                "scope shares body sky "+id);
                        // The LOD metric includes projection zoom. Only the
                        // wide view at 20 m lies in the distant tier.
                        lens.fieldOfView=48;
                        Step(3,"Shelf");
                        Require(report.distance>10&&fx.LastSkyQueries>0,"far view samples "+id);
                        Step(.2f,"Shelf");
                        Require(fx.LastSkyQueries==0,"far cadence "+id);
                        Step(.16f,"Shelf");
                        Require(fx.LastSkyQueries>0&&Math.Abs(report.shade-exposure)<.001f,"far refresh "+id);
                        cam=main;batch.Primary=true;Draw();
                        Require(fx.LastSkyQueries==0&&Math.Abs(report.shade-exposure)<.001f,"restore main "+id);
                        Draw(Portrait.Vision.Night);
                        Require(report.shade==0,"sensor bypass "+id);
                        Draw();
                        Require(fx.LastSkyQueries==0&&Math.Abs(report.shade-exposure)<.001f,"visible after sensor "+id);
                    }finally{
                        cam=main;batch.Primary=true;fx.Detach(lens);lens.targetTexture=null;Object.DestroyImmediate(lens.gameObject);
                    }
                    Portrait.SetSunZenith(-1);Step(.27f,"hold",false);
                    Require(report.dayReading.held&&report.shade>.50f&&!report.skyValid,"brief missing sky "+id);
                    Step(.4f,"expired",false);
                    Require(!report.dayReading.held&&report.shade==0,"expired cache "+id);
                    Step(.15f,"Shelf");Step(.15f,"Black");
                    Require(!report.dayReading.held&&!report.dayReading.measured&&report.shade==0&&report.skyValid,"measured zero "+id);
                    Step(.15f,"Shelf");Step(.7f,"old",false);
                    Require(!report.dayReading.available&&report.shade==0,"source expired "+id);
                    Step(.15f,"Shelf");Portrait.ResetDayWorld();Step(.01f,"world",false);
                    Require(!report.dayReading.held&&report.shade==0,"scene lifetime "+id);
                    Step(.15f,"Shelf");
                    var original=actor.root.transform.position;
                    actor.root.transform.position+=Vector3.right*7;cam.transform.position+=Vector3.right*7;
                    Portrait.SetSunZenith(-1);Step(.01f,"jump",false);
                    Require(!report.dayReading.held&&report.shade==0&&fx.LastSkyQueries>0,"teleport "+id);
                    actor.root.transform.position=original;Aim(false);
                    Place("Outdoor",0);Step(3,"Outdoor");
                    Portrait.FreezeSky=true;Step(.14f,"Outdoor");
                    float energy=report.dayReading.energy;
                    Place("Awning",0);Step(.14f,"Awning");
                    Require(report.dayReading.frozen&&report.sun==0&&Mathf.Abs(report.dayReading.energy-energy)<1e-6f,"diffuse-only hold "+id);
                    lamp.enabled=true;ActorShadows.ResetLights();Step(.14f,"plusLamp");
                    Require(report.count>0&&report.dayReading.frozen,"live local light "+id);
                    rig.transition=.38f;
                    Place("Sealed",0);Step(.14f,"Sealed");
                    Require(!report.dayReading.frozen&&report.shade==0&&report.minimum==0&&report.sky==0&&report.sun==0,"closed room must cancel hold "+id);
                    Portrait.FreezeSky=false;rig.transition=0;
                    Place("Shelf",0);Step(.15f,"Shelf");
                    Draw(Portrait.Vision.Night);
                    Require(report.shade==0&&!report.unified,"night sensor "+id);
                    Step(.2f,"Shelf");
                    Require(report.shade>.5f,"restore after night "+id);
                    batch.Reset();report=default;
                    Require(fx.PreparePlayer(cam,batch,Portrait.Vision.Thermal),"prepare thermal "+id);
                    cam.Render();
                    Require(fx.LastRequested35==0&&fx.LastSkyQueries==0&&fx.LastUnified==0&&report.dayReading==null,"thermal isolated "+id);
                    Step(.2f,"Shelf");
                    Require(report.shade>.5f,"restore after thermal "+id);
                    // A short wall should not turn skipped horizon tests into
                    // extra queries. Repeat close to the 0.85 * distance cutoff.
                    foreach(var distance in new[]{.68f,1.13f,1.48f}){
                        Place("Shelf",0);
                        Block(0,0,distance,.65f,3,.06f);Physics.SyncTransforms();
                        Mode("A");Step(3,"Shelf");int baseline=fx.LastSkyQueries;
                        Mode("D");Step(3,"Shelf");
                        Require(fx.LastSkyQueries<=baseline,"probe substitution "+distance);
                    }
                    Place("Shelf",0);Mode("D");Step(3,"Shelf");
                    float expected=report.shade;
                    // A spot with an obstacle close to its emitter must not
                    // pierce it, or change the character's available daylight.
                    lamp.type=LightType.Spot;lamp.spotAngle=34;lamp.color=Color.white;
                    lamp.transform.position=eyes+forward*1.05f;
                    lamp.transform.LookAt(eyes);lamp.enabled=true;
                    ActorShadows.ResetLights();Step(.3f,"Shelf");
                    Require(report.count>0&&Math.Abs(report.shade-expected)<.001f,"lit spot "+id);
                    Save("D","Spot","face");
                    var shield=eyes+forward*.87f;
                    Block(0,0,0,.56f,.56f,.04f);
                    blocks[used-1].transform.SetPositionAndRotation(shield,Quaternion.LookRotation(forward));
                    Physics.SyncTransforms();ActorShadows.ResetLights();Step(3,"Shelf");
                    Require(report.count==0,"blocked spot "+id+" count="+report.count);
                    Save("D","BlockedSpot","face");
                    var blocked=read.GetPixels32();
                    // Compare the exact same baffle. It can affect both a
                    // sky ray and the spot, so keep it for the unlit control.
                    lamp.enabled=false;ActorShadows.ResetLights();Step(3,"Shelf");
                    Save("D","Baffle","face");
                    Require(read.GetPixels32().SequenceEqual(blocked),"blocked spot pixels "+id);
                    blocks[used-1].transform.localRotation=Quaternion.identity;
                    lamp.type=LightType.Point;lamp.enabled=false;lamp.color=Color.red;
                    ActorShadows.ResetLights();
                    Place("Shelf",0);Step(3,"Shelf");
                    Portrait.FreezeSky=true;Step(.15f,"Shelf");
                    Require(report.dayReading.frozen,"has hold");
                    Place("Hall",0);
                    Block(0,2,0,20,.1f,20);
                    for(int k=-1;k<=1;k+=2){
                        Block(k*8,0,0,.16f,8,17);
                        Block(0,0,k*8,17,8,.16f);
                    }
                    Physics.SyncTransforms();rig.transition=.38f;
                    Step(.15f,"Hall");Step(.15f,"Hall");
                    Require(!report.dayReading.frozen&&report.shade==0&&report.sky==0,"fully enclosed hall "+id);
                    Portrait.FreezeSky=false;rig.transition=0;
                    Place("Shelf",0);Step(3,"Shelf");
                    Portrait.SampleDaySky(48,new Color(-1,-1,-1),new Color(.38f,.43f,.55f));
                    Step(.16f,"scatter",false);
                    Require(report.skyValid&&report.shade>.45f,"scatter alone "+id);
                    Portrait.SampleDaySky(48,new Color(.38f,.43f,.55f),null);
                    Step(.16f,"ambient",false);
                    Require(report.skyValid&&report.shade>.45f,"ambient alone "+id);
                    Portrait.SampleDaySky(111,new Color(.38f,.43f,.55f),null);
                    Step(.16f,"moon",false);
                    Require(report.skyValid&&report.shade==0&&!report.dayReading.held,"night ambient is not daylight "+id);
                    Place("Shelf",0);Step(3,"Shelf");
                    fx.SetPerformanceLight(skin,true);Draw();
                    Require(report.shade==0&&!report.unified,"studio "+id);
                    fx.SetPerformanceLight(skin,false);
                    Portrait.Compare33=true;Step(.15f,"old33");
                    Require(fx.LastRequested35==0,"3.3 control");
                    Portrait.Compare33=false;Portrait.CompareV2=true;Step(.15f,"legacy");
                    Require(fx.LastRequested35==0,"V2 control");
                    Portrait.CompareV2=false;
                    Mode("A");Portrait.Benchmark35=true;Step(.15f,"timing");
                    Require(report.shade>.5f&&fx.LastRequested35==3,"timing override "+id);
                    Portrait.Benchmark35=false;Step(.15f,"restore");
                    Require(fx.LastRequested35==0,"timing off "+id);
                    Portrait.Benchmark35=null;Mode("config");
                }
                foreach(var scene in new[]{"Outdoor","Back","Cloud","Shade","Shelf","Far15","Far25","Near","Deep","Awning","Alley","Room","Thin","Door","Slit","Sealed","CloudShelf","DayRed","Unknown","Black","Night","NightRed"}){
                    bool rotate=scene=="Shelf"||scene=="Far15"||scene=="Near"||scene=="Sealed";
                    for(int yaw=0;yaw<=(rotate?90:0);yaw+=45){
                        Place(scene,yaw);
                        string label=scene+(yaw==0?"":yaw.ToString());
                        foreach(var variant in new[]{"A","B","C","D"}){
                            Mode(variant);
                            time+=3;
                            Aim(false);
                            for(int i=0;i<3;i++){
                                time+=.12f;ActorShadows.ReplayTime=time;Dome(scene);
                                Draw();
                            }
                            Save(variant,label,"face");
                            if(yaw==0&&(scene=="Outdoor"||scene=="Back"||scene=="Cloud"||scene=="Shelf"||scene=="Shade"||scene=="Room")){
                                Aim(true);Draw();Save(variant,label,"body");
                            }
                        }
                    }
                }
                Moving(30);Moving(60);Moving(120);
                Lifetime();Headings();
                Aim(false);Place("CloudShelf",0);Mode("D");
                float last=1;
                for(int angle=72;angle<=104;angle+=2){
                    ActorShadows.ReplayTime=time+=3;
                    Portrait.SetDaySky(angle,new Color(.22f,.32f,.38f),new Color(.38f,.43f,.55f));
                    Draw();
                    var v=report.dayReading;
                    Require(report.shade<=last+.001f&&report.shade>=0,"solar window continuity "+angle);
                    if(angle>=97)Require(!v.available&&report.shade==0,"no day at night");
                    last=report.shade;
                    dusk.WriteLine(FormattableString.Invariant($"{id},{angle},{v.skyLevel:F6},{v.available},{report.shade:F6},{report.sky:F6},{report.minimum:F6}"));
                }
                CheckDepot();
                CheckSkinBand();
                Portrait.DayOverride=Portrait.DayMode.Configured;
                fx.Detach(cam);
            }
            Debug.Log("DAY SHELTER PASS");
        }finally{
            Portrait.DayOverride=test;Portrait.TraceSky=observeRays;Portrait.FreezeSky=holdSky;
            Portrait.Benchmark35=previous35;Portrait.Compare33=old33;Portrait.CompareV2=old2;
            Portrait.ObserveLight=observer;ActorShadows.ReplayTime=clock;
            cam.targetTexture=null;RenderTexture.active=prior;RenderTexture.ReleaseTemporary(output);
            foreach(var obj in new Object[]{stage.gameObject,cam.gameObject,sun.gameObject,lamp.gameObject,read})Object.DestroyImmediate(obj);
            shared.Unload(true);Portrait.SetLighting(null);
        }
    }
}
