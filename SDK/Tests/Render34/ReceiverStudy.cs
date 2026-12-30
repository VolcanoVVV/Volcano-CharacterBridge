using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Real role, shader and command-buffer replay. Only the light clock is virtual.
// SceneReceiverTests.LocalKey exercises the same vote at 30 / 60 / 120 Hz.
public static partial class RenderBudgetTests {
    public static void ReceiverStudy() {
        Require(Application.isBatchMode,"batch only");
        string path=RenderProof.Start("ReceiverStudy");
        using var csv=new StreamWriter(Path.Combine(path,"study.csv"));
        csv.WriteLine("actor,scene,t,count,owner,dx,dy,dz,weight,cover,enclosure,side,head,chest,skyValid,probeValid,minimum,renderMix,F,C,N,eyes,cheek,shoulder,neck,chestMean,cheekR,cheekG,cheekB,hairR,hairG,hairB,coatR,coatG,coatB,skyR,skyG,skyB,sourceR,sourceG,sourceB,floorR,floorG,floorB,workingY,age,space,hdr");
        using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
        resources.LoadEyes(error=>throw new InvalidOperationException(error));
        resources.Activate();
        var style=new PortraitStyle();
        style.rig.transition=0;
        style.rig.headTransition=0;
        style.rig.screenMeter=false;
        style.rig.localShadows=true;
        style.rig.smoothSelfShadow=false;
        style.Apply(resources.Contour,1);
        var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam=new GameObject("Light playback").AddComponent<Camera>();
        var a=new GameObject("A").AddComponent<Light>();
        var b=new GameObject("B").AddComponent<Light>();
        var wall=new GameObject("Occluder").AddComponent<BoxCollider>();
        var room=new GameObject("Enclosure");
        BoxCollider Block(Vector3 size){
            var o=new GameObject("Surface");
            o.transform.SetParent(room.transform);
            o.layer=18;
            var block=o.AddComponent<BoxCollider>();
            block.size=size;
            block.enabled=false;
            return block;
        }
        var awning=Block(new Vector3(8,.05f,8));
        var walls=Enumerable.Range(0,4).Select(_=>Block(new Vector3(7,6,.04f))).ToArray();
        var rt=RenderTexture.GetTemporary(480,540,24,RenderTextureFormat.ARGBHalf);
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        var old=RenderTexture.active;
        Portrait.LightReport sample=default;
        var observer=Portrait.ObserveLight;
        var filter=Portrait.Benchmark34;
        var panel=Portrait.Compare33;var legacy=Portrait.CompareV2;
        var batch=new Portrait.Batch{Primary=true,UnifiedOverride=true,DeferredOverride=false};
        try {
            Portrait.ObserveLight=r=>sample=r;
            foreach(var light in Object.FindObjectsByType<Light>())light.enabled=false;
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=Color.black;
            RenderSettings.sun=null;
            Portrait.SetEnvironment(.72f,1,0,1<<18);
            wall.gameObject.layer=18;
            wall.size=new Vector3(4,5,.03f);
            cam.enabled=false;
            cam.renderingPath=RenderingPath.DeferredShading;
            cam.targetTexture=rt;
            cam.backgroundColor=Color.black;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.allowHDR=true;cam.allowMSAA=false;
            cam.fieldOfView=25;cam.nearClipPlane=.02f;cam.cullingMask=1<<22;
            foreach(string id in new[]{"Perlica","Daniya"}){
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
                var center=(left.position+right.position)*.5f-Vector3.up*(.02f*h);
                var forward=skin.transform.forward;
                var chest=root.position+Vector3.up*.27f;
                void CameraAt(Vector3 dir){
                    cam.transform.position=center+dir*(.1f*h/Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad));
                    cam.transform.LookAt(center);
                }
                CameraAt(forward);
                wall.enabled=false;
                wall.transform.position=center+forward*.43f;
                wall.transform.forward=forward;
                foreach(var light in new[]{a,b}){
                    light.transform.position=center+forward*.86f+Vector3.up*.1f+Vector3.right*(light==a?-.85f:.85f);
                    light.enabled=false;
                    light.range=4;light.type=LightType.Point;
                    light.intensity=3.2f;light.color=Color.white;
                }
                ActorShadows.ResetLights();
                Portrait.SetSunZenith(-1);
                float time=0;
                bool first=id=="Daniya";
                var rig=style.rig;
                var eyes=(left.position+right.position)*.5f;
                float yEye=0,yCheek=0,yChest=0,yShoulder=0,yNeck=0;
                const float f=2.2f,c=.15f,n=.25f;
                int passed=0;
                Portrait.Vision vision=Portrait.Vision.Visible;
                void Set(float face=0,float dye=0,float sky=0){
                    rig.overheadDiffuse=face;rig.lampPigment=dye;rig.nightSkyTint=sky;
                }
                void Paint(){
                    ActorShadows.ReplayTime=time;
                    Physics.SyncTransforms();
                    batch.Reset();sample=default;
                    Require(fx.PreparePlayer(cam,batch,vision),"prepare "+id);
                    cam.Render();
                    Require(sample.camera==cam&&sample.width==rt.width&&(sample.unified||vision==Portrait.Vision.Night),"missing observation "+id);
                }
                byte[] Take(string state){
                    Paint();
                    RenderTexture.active=rt;
                    image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    var px=image.GetPixels32();
                    Vector3 Region(int x,int y,int dx,int dy){
                        Vector3 sum=default;
                        for(int i=x-dx;i<=x+dx;i++)for(int j=y-dy;j<=y+dy;j++){
                            var p=px[i+(539-j)*480];
                            sum.x+=p.r;sum.y+=p.g;sum.z+=p.b;
                        }
                        return sum/((2*dx+1)*(2*dy+1));
                    }
                    float Y(Vector3 p)=>p.x*.2126f+p.y*.7152f+p.z*.0722f;
                    var cheeks=(Region(184,245,6,6)+Region(296,245,6,6))*.5f;
                    var hair=Region(205,109,6,7);
                    var coat=first?Region(303,515,5,5):Region(325,508,5,5);
                    yEye=Y(Region(240,211,82,20));
                    yChest=Y(Region(240,495,198,39));
                    yCheek=Y(cheeks);
                    yShoulder=Y(first?(Region(92,420,14,11)+Region(386,420,14,11))*.5f:(Region(61,463,12,10)+Region(411,463,12,10))*.5f);
                    yNeck=Y(first?Region(240,342,21,6):Region(240,369,14,5));
                    var r=sample;
                    csv.WriteLine(FormattableString.Invariant($"{id},{state},{time:F3},{r.count},{r.lamp},{r.axis.x:F4},{r.axis.y:F4},{r.axis.z:F4},{r.weight:F4},{r.cover:F3},{r.enclosure:F3},{r.side:F3},{r.head:F4},{r.chest:F4},{r.skyValid},{r.probeValid},{r.minimum:F5},{r.sharedMix:F5},{r.topMix:F4},{r.dyeMix:F4},{r.skyTint:F4},{yEye:F3},{yCheek:F3},{yShoulder:F3},{yNeck:F3},{yChest:F3},{cheeks.x:F2},{cheeks.y:F2},{cheeks.z:F2},{hair.x:F2},{hair.y:F2},{hair.z:F2},{coat.x:F2},{coat.y:F2},{coat.z:F2},{r.skyOut.r:F6},{r.skyOut.g:F6},{r.skyOut.b:F6},{r.upper.r:F6},{r.upper.g:F6},{r.upper.b:F6},{r.lower.r:F6},{r.lower.g:F6},{r.lower.b:F6},{Portrait.WorkingY(r.skyOut):F7},{r.skyAge:F4},{QualitySettings.activeColorSpace},{r.hdr}"));
                    csv.Flush();
                    var bytes=image.EncodeToPNG();
                    if(!state.EndsWith("-repeat"))File.WriteAllBytes(Path.Combine(path,id+"-"+state+".png"),bytes);
                    return bytes;
                }
                void Trial(string scenario,bool identical,float face=0,float dye=0,float sky=0,Action verify=null){
                    Set();
                    time+=.43f;
                    Paint();time+=.16f;
                    var x=Take(scenario+"-A");
                    var a0=sample;
                    float shoulder=yShoulder;
                    Set(face,dye,sky);
                    var y=Take(scenario+"-B");
                    string label=id+" "+scenario;
                    Require(a0.count==sample.count&&a0.lamp==sample.lamp&&a0.axis==sample.axis,"lamp vote "+label);
                    Require(Mathf.Abs(Portrait.WorkingY(a0.skyOut)-Portrait.WorkingY(sample.skyOut))<.00001f,"upper luma "+label);
                    if(identical)Require(x.SequenceEqual(y),"inactive branch "+label);
                    if(scenario=="Overhead"&&first){
                        Debug.Log($"TOP {id} {yCheek:F3}/{yShoulder:F3}={yCheek/yShoulder:F3} neck {yNeck:F2} chest {yChest:F3} ratio {sample.topMix:F3}");
                        Require(Mathf.Abs(yShoulder-shoulder)<.05f&&yCheek/yShoulder>.55f&&yCheek/yShoulder<.75f&&sample.topMix>.1f,"shoulder "+label);
                    }
                    verify?.Invoke();
                    Require(y.SequenceEqual(Take(scenario+"-B-repeat")),"B repeat "+label);
                    Set();
                    Require(x.SequenceEqual(Take(scenario+"-A-repeat")),"A restore "+label);
                    passed++;
                }
                void Ambient(float zenith,Color color,AmbientMode mode=AmbientMode.Trilight){
                    RenderSettings.ambientMode=mode;
                    RenderSettings.ambientSkyColor=color;
                    RenderSettings.ambientEquatorColor=color*.68f;
                    RenderSettings.ambientGroundColor=color*.4f;
                    ActorShadows.ReplayTime=time;
                    Portrait.SetDaySky(zenith,color,Color.black);
                }
                void Fresh()=>Ambient(111,new Color(.124f,.121f,.118f));
                void NotLit()=>Require(yEye<.1f&&yChest<.1f&&yCheek<.1f&&sample.count==0,"black "+id);
                Portrait.SetEnvironment(.72f,1,0,1<<18);
                wall.size=new Vector3(4,5,.03f);
                wall.transform.position=center+forward*.43f;
                awning.enabled=false;
                foreach(var surf in walls)surf.enabled=false;
                RenderSettings.ambientMode=AmbientMode.Flat;
                RenderSettings.ambientLight=Color.black;
                Trial("Missing",true,f,c,n,()=>Require(sample.minimum>0&&!sample.skyValid,"missing sky"));
                Ambient(110,Color.black,AmbientMode.Flat);
                Trial("Off",true,f,c,n,NotLit);
                a.enabled=true;
                a.transform.position=center+forward;
                Trial("Front",true,f,c,n);
                wall.enabled=true;
                Trial("Wall",true,f,c,n,NotLit);
                wall.enabled=false;
                a.transform.position=center+Vector3.up;
                Trial("Top075",!first,.75f);
                Trial("Top150",!first,1.5f);
                Trial("Overhead",!first,f);
                Trial("Top250",!first,2.5f);
                CameraAt(Quaternion.AngleAxis(21,Vector3.up)*forward);
                Trial("Orbit",!first,f,c,0,()=>Require(sample.axis.y>.9f,"camera steering"));
                CameraAt(forward);
                a.type=LightType.Spot;a.spotAngle=65;
                a.transform.LookAt(center);
                Trial("TopSpot",true,f,c);
                a.type=LightType.Point;
                rig.localShadows=false;
                Trial("NoTrack",true,f);
                rig.localShadows=true;
                Portrait.SetEnvironment(.72f,1,0,0);
                Trial("NoMask",true,f);
                Portrait.SetEnvironment(.72f,1,0,1<<18);
                // Check the real distance guard even when visual LOD is disabled.
                var fov=cam.fieldOfView;
                bool distanceLod=fx.DistanceLod;
                fx.DistanceLod=false;
                void Zoom(float range){
                    cam.fieldOfView=2*Mathf.Atan(.1f*h/range)*Mathf.Rad2Deg;
                    CameraAt(forward);
                }
                Zoom(24);
                Trial("FarZoom",true,f,0,0,()=>Require(sample.topMix==0&&sample.count==1,"distant zoom"));
                Zoom(16);
                Trial("MidZoom",!first,f,0,0,()=>Require(!first||sample.topMix>.4f&&sample.topMix<1.2f,"distance blend"));
                fx.DistanceLod=distanceLod;
                cam.fieldOfView=fov;CameraAt(forward);
                // Fix the input *after* lamp compression. Changing the number of
                // sources must not change a point's independent diffuse response.
                float roll=rig.lampShoulder;
                rig.lampShoulder=0;
                a.intensity=1.6f;
                float candidate=0;
                Trial("HalfTop",!first,f,0,0,()=>candidate=yCheek);
                b.transform.position=center+forward;
                b.intensity=.008f;b.enabled=true;
                Trial("WeakFill",!first,f,0,0,()=>Require(sample.count==2&&yCheek>=candidate-.1f&&yCheek<candidate+2,"second lamp"));
                b.intensity=.18f;
                Trial("SmallFill",!first,f,0,0,()=>Require(yCheek>=candidate-.1f,"second lamp brighter"));
                b.intensity=.8f;a.intensity=.8f;
                b.transform.position=a.transform.position;
                Trial("EqualSplit",!first,f,0,0,()=>Require(sample.count==2&&Mathf.Abs(yCheek-candidate)<.08f,"split face"));
                b.enabled=false;
                a.intensity=3.2f;
                rig.lampShoulder=roll;
                b.transform.position=a.transform.position;b.intensity=a.intensity=1.6f;b.enabled=true;
                Trial("Pair",!first,f,c,0,()=>Require(sample.count==2,"two points"));
                b.enabled=false;a.intensity=3.2f;
                a.transform.position=chest+forward*.86f;
                var lip=(eyes.y-chest.y)*.24f;
                wall.size=new Vector3(3,2,.02f);
                wall.enabled=true;
                wall.transform.position=(eyes+a.transform.position)*.5f+Vector3.up*(1-lip);
                void HeadDark()=>Require(yEye<1&&yCheek<1&&yChest>2&&sample.topMix==0,"head behind "+id);
                Trial("HeadBehind",true,f,c,n,HeadDark);
                a.transform.position=eyes+forward*.86f;
                wall.transform.position=(chest+a.transform.position)*.5f-Vector3.up*(1-lip);
                Trial("ChestBehind",true,f,c,n,()=>Require(yChest<1&&yEye>5,"chest behind"));
                a.type=LightType.Spot;a.spotAngle=64;a.transform.LookAt((eyes+chest)*.5f);
                wall.transform.position=(eyes+a.transform.position)*.5f+Vector3.up*(1-lip);
                Trial("SpotBehind",true,f,c,n,HeadDark);
                wall.enabled=false;
                a.type=LightType.Point;a.transform.position=center+forward;
                Trial("ClearAgain",true,f,c,n);
                a.color=Color.red;
                Trial("Red15",!first,0,.15f,0,()=>Require(!first||sample.dyeMix>0,"dye"));
                Trial("Red30",!first,0,.30f);
                a.color=Color.green;
                Trial("Green",!first,0,c);
                a.color=new Color(1,.65f,.31f);
                Trial("Amber",!first,0,c);
                a.color=Color.red;b.color=Color.blue;b.intensity=3.2f;
                b.transform.position=center+forward*.86f+Vector3.right*.66f;
                a.transform.position=center+forward*.86f-Vector3.right*.66f;
                b.enabled=true;
                Trial("Cross",!first,0,c);
                b.type=LightType.Spot;b.spotAngle=18;
                b.transform.position=center+forward;
                b.transform.LookAt(center);b.color=Color.white;
                Trial("FlashRed",!first,0,c);
                a.enabled=false;
                Trial("WhiteSpot",true,f,c,n);
                b.enabled=false;a.enabled=true;
                a.transform.position=center+Vector3.up;
                Trial("Combined",!first,f,c,n);
                vision=Portrait.Vision.Night;
                Trial("NV",true,f,c,n);
                vision=Portrait.Vision.Visible;
                Ambient(50,new Color(.67f,.65f,.63f));
                a.transform.position=center+forward;
                Trial("WindowRed",!first,0,c,n);
                a.color=Color.white;
                Trial("Window",true,f,c,n);
                a.enabled=false;
                float roof=rig.roof,skyGain=rig.sky;
                rig.roof=0;
                Fresh();Trial("NoRoof",true,0,0,n);
                rig.roof=roof;rig.sky=0;
                Fresh();Trial("NoSky",true,0,0,n);
                rig.sky=skyGain;
                Fresh();RenderSettings.ambientSkyColor=new Color(.23f,.035f,.018f);
                Trial("Unrelated",true,0,0,n);
                Fresh();Trial("Night25",false,0,0,.25f,()=>Require(sample.skyTint>.1f,"night sky"));
                Fresh();Trial("Night50",false,0,0,.5f);
                Trial("Stale",true,0,0,n);
                Ambient(110,new Color(.04f,.1f,.32f));
                Trial("BlueAlready",true,f,c,n);
                Ambient(110,new Color(.12f,.12f,.12f),AmbientMode.Flat);
                Trial("Flat",true,f,c,n);
                Fresh();
                awning.transform.position=chest+Vector3.up*3;
                awning.enabled=true;
                Trial("Canopy",true,0,0,n,()=>Require(sample.cover>.99f&&sample.skyTint==0,"canopy"));
                for(int i=0;i<4;i++){
                    var w=walls[i];
                    w.transform.forward=Quaternion.AngleAxis(90*i,Vector3.up)*forward;
                    w.transform.position=chest+w.transform.forward*2;
                    w.enabled=i!=0;
                }
                Fresh();Trial("Door",true,f,c,n);
                walls[0].enabled=true;
                Fresh();Trial("Sealed",true,f,c,n,()=>Require(sample.enclosure>.9f&&sample.skyTint==0,"sealed"));
                foreach(var surf in walls)surf.enabled=false;
                awning.enabled=false;
                Portrait.SetEnvironment(.72f,.76f,.65f,1<<18);
                Ambient(110,Color.black,AmbientMode.Flat);
                a.enabled=true;a.transform.position=center+Vector3.up;
                Trial("FieldTop",!first,f,c,n);
                a.transform.position=center+forward;a.color=Color.red;
                Trial("FieldRed",!first,f,c,n);
                Fresh();Trial("FieldNightRed",false,f,c,n);
                a.enabled=false;
                Ambient(110,Color.black,AmbientMode.Flat);
                Trial("Exit",true,f,c,n,NotLit);
                // With a stable owner, a tie must not pick whichever eye
                // source happened to be enumerated first after the refresh.
                void Twins(Light held,Light other,float sign){
                    held.transform.position=center+forward+Vector3.right*sign;
                    other.transform.position=center+forward-Vector3.right*sign;
                    held.color=other.color=Color.white;
                    held.type=other.type=LightType.Point;
                    held.intensity=other.intensity=1.4f;
                    held.enabled=true;other.enabled=false;
                    time+=.43f;Paint();time+=.15f;Paint();
                    int owner=sample.lamp;
                    Require(owner!=0&&sign*sample.eye.x>.4f,"eye owner "+id);
                    other.enabled=true;
                    for(int j=0;j<10;j++){
                        other.intensity=1.4f*(1+(j%2==0?.006f:-.006f));
                        time+=.04f;Paint();
                        Require(sample.lamp==owner&&sample.count==2&&sign*sample.eye.x>.4f,"eye tie "+id);
                    }
                    held.enabled=false;time+=.04f;Paint();
                    Require(sample.count==1&&sign*sample.eye.x<-.4f,"eye release "+id);
                    other.enabled=false;time+=.04f;Paint();
                    Require(sample.count==0&&sample.lamp==0,"eye extinction "+id);
                }
                Twins(a,b,-1);Twins(b,a,1);
                // ABBA must override a temporary panel choice and restore
                // that exact choice when the benchmark ends.
                Portrait.CompareV2=true;
                a.enabled=true;
                a.transform.position=center+Vector3.up;
                a.color=Color.red;
                Set(f,c);
                time+=.44f;
                foreach(bool on in new[]{false,true,true,false}){
                    Portrait.Benchmark34=on;
                    Paint();
                    Require(!Portrait.CompareV2&&Portrait.Compare33!=on&&fx.LastRequested34==(on&&first?6:0),"ABBA "+id);
                }
                Portrait.Benchmark34=null;
                Require(Portrait.CompareV2&&!Portrait.Compare33,"panel restore");
                Portrait.CompareV2=false;
                Set();a.enabled=false;
                Require(passed==49,"case coverage "+id+" "+passed);
                Debug.Log("RECEIVER CASES "+id+" "+passed);
            }
            Debug.Log("RECEIVER STUDY PASS");
        }finally{
            Portrait.Benchmark34=filter;
            Portrait.Compare33=panel;Portrait.CompareV2=legacy;
            Portrait.ObserveLight=observer;
            ActorShadows.ReplayTime=null;
            ActorShadows.ResetLights();
            cam.targetTexture=null;
            RenderTexture.active=old;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image);
            foreach(var o in new Component[]{wall,a,b,cam})Object.DestroyImmediate(o.gameObject);
            Object.DestroyImmediate(room);
            shared.Unload(true);
        }
    }
}
