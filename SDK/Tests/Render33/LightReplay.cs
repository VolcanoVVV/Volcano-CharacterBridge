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
    public static void LightReplay() {
        Require(Application.isBatchMode,"batch only");
        string path=RenderProof.Start("LightReplay");
        using var csv=new StreamWriter(Path.Combine(path,"lights.csv"));
        csv.WriteLine("actor,state,t,n,owner,x,y,z,strength,head,chest,eyeX,skyValid,probeValid,energy,eyeYmean,cheekL,cheekR,body,minimum");
        using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
        resources.LoadEyes(error=>throw new InvalidOperationException(error));
        resources.Activate();
        var style=new PortraitStyle();
        style.rig.transition=0;
        style.Apply(resources.Contour,1);
        var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam=new GameObject("Light playback").AddComponent<Camera>();
        var a=new GameObject("A").AddComponent<Light>();
        var b=new GameObject("B").AddComponent<Light>();
        var wall=new GameObject("Occluder").AddComponent<BoxCollider>();
        var rt=RenderTexture.GetTemporary(480,540,24,RenderTextureFormat.ARGBHalf);
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        var old=RenderTexture.active;
        Portrait.LightReport sample=default;
        var observer=Portrait.ObserveLight;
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
                float eyeY=0,bodyY=0;
                Portrait.LightReport Frame(float t,string state,bool save=true){
                    ActorShadows.ReplayTime=t;
                    Physics.SyncTransforms();
                    batch.Reset();sample=default;
                    Require(fx.PreparePlayer(cam,batch,Portrait.Vision.Visible),"prepare "+state);
                    cam.Render();
                    Require(sample.camera==cam&&sample.unified&&sample.width==rt.width,"missing observation "+id+" "+state);
                    RenderTexture.active=rt;
                    image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    var pixels=image.GetPixels32();
                    float Mean(int x,int y,int dx,int dy){
                        float sum=0;
                        for(int i=x-dx;i<=x+dx;i++)for(int j=y-dy;j<=y+dy;j++){
                            var p=pixels[i+(539-j)*480];
                            sum+=p.r*.2126f+p.g*.7152f+p.b*.0722f;
                        }
                        return sum/((2*dx+1)*(2*dy+1));
                    }
                    eyeY=Mean(240,211,82,20);
                    bodyY=Mean(240,495,198,39);
                    var r=sample;
                    csv.WriteLine(FormattableString.Invariant($"{id},{state},{t:F4},{r.count},{r.lamp},{r.axis.x:F4},{r.axis.y:F4},{r.axis.z:F4},{r.weight:F4},{r.head:F4},{r.chest:F4},{r.eye.x:F4},{r.skyValid},{r.probeValid},{r.energy:F5},{eyeY:F3},{Mean(184,245,6,6):F3},{Mean(296,245,6,6):F3},{bodyY:F3},{r.minimum:F5}"));
                    csv.Flush();
                    if(save)File.WriteAllBytes(Path.Combine(path,id+"-"+state+".png"),image.EncodeToPNG());
                    return r;
                }
                var dark=Frame(0,"Black");
                Require(!dark.skyValid&&dark.count==0&&dark.lamp==0&&dark.minimum>0,"missing sky fallback");
                Portrait.SetDaySky(110,Color.black,Color.black);
                a.enabled=true;
                var flash=Frame(.04f,"Flash");
                Require(flash.skyValid&&flash.count==1&&flash.lamp==0,"first exposure");
                Require(Frame(.12f,"Sweep",false).lamp==0,"short flash");
                var own=Frame(.15f,"Held");
                Require(own.lamp!=0&&own.axis.x<-.25f,"left takeover "+id);
                CameraAt(Quaternion.AngleAxis(20,Vector3.up)*forward);
                var side=Frame(.15f,"Orbit");
                Require(side.lamp==own.lamp&&Vector3.Dot(own.axis,side.axis)>.9999f,"camera must not steer light");
                CameraAt(forward);
                b.enabled=true;
                var twin=Frame(.2f,"Twin");
                Require(twin.count==2&&twin.lamp==own.lamp,"competing lights");
                a.intensity=.6f;
                Require(Frame(.25f,"Challenge",false).lamp==own.lamp,"short challenger");
                var other=Frame(.36f,"Switched");
                Require(other.lamp!=0&&other.lamp!=own.lamp&&other.axis.x>.25f,"right takeover");
                a.enabled=false;
                wall.enabled=true;
                var blocked=Frame(.365f,"Wall");
                Require(blocked.lamp==0&&blocked.count==0&&eyeY<.1f&&bodyY<.1f,"wall must reject beam");
                wall.enabled=false;
                b.enabled=false;
                var off=Frame(.37f,"Off");
                Require(off.lamp==0&&off.minimum==0&&eyeY<.1f&&bodyY<.1f,"switch off");
                float darkEye=eyeY;
                a.intensity=3.2f;a.enabled=true;
                a.type=LightType.Spot;a.spotAngle=18;a.innerSpotAngle=10;
                a.transform.position=chest+forward*.85f;
                a.transform.LookAt(chest);
                Frame(.42f,"Low",false);
                var low=Frame(.54f,"Chest");
                Require(low.count==1&&low.lamp==0&&eyeY<=darkEye+1&&bodyY>3,"chest response without lighting eyes");
                a.transform.position=center+forward*.86f;
                a.transform.LookAt(center);
                var high=Frame(.545f,"Eyes");
                Require(high.count==1&&high.lamp==0&&eyeY>darkEye+2,"instant spot response");
                // A low source has line of sight to the sternum, but not to
                // the eyes. The wall itself isn't in the portrait target.
                var eyes=(left.position+right.position)*.5f;
                a.type=LightType.Point;
                a.transform.position=chest+forward*.86f;
                var exposed=Frame(.58f,"BothOpen");
                float openEye=eyeY,openTorso=bodyY;
                Require(exposed.count==1&&openEye>10&&openTorso>10,"half-wall reference");
                var lip=(eyes.y-chest.y)*.24f;
                wall.size=new Vector3(3,2,.02f);
                void ShadeHead(){
                    wall.enabled=true;
                    var at=(eyes+a.transform.position)*.5f;
                    wall.transform.position=at+Vector3.up*(1-lip);
                }
                ShadeHead();
                var occluded=Frame(.59f,"HeadBehind");
                Debug.Log($"UPPER WALL {id} open eye={openEye} body={openTorso} hidden eye={eyeY} body={bodyY} lights={occluded.count} lift={lip}");
                Require(occluded.count==1&&occluded.lamp==0&&eyeY<1&&bodyY>openTorso*.25f,"partial wall shading");
                a.transform.position=eyes+forward*.86f;
                ShadeHead();
                var alternate=Frame(.63f,"UpperOrigin");
                Debug.Log($"ALTERNATE {id} eye={eyeY} body={bodyY} lights={alternate.count}");
                Require(alternate.count==1&&alternate.lamp==0&&eyeY<1&&bodyY>openTorso*.25f,"strongest anchor blocked");
                wall.transform.position=(chest+a.transform.position)*.5f-Vector3.up*(1-lip);
                var lower=Frame(.64f,"ChestBehind");
                Debug.Log($"LOWER WALL {id} eye={eyeY} body={bodyY} lights={lower.count}");
                Require(lower.count==1&&lower.lamp==0&&eyeY>openEye*.75f&&bodyY<1,"lower wall shading");
                a.type=LightType.Spot;a.spotAngle=64;
                a.transform.LookAt((eyes+chest)*.5f);
                ShadeHead();
                var cone=Frame(.67f,"SpotBehind");
                Debug.Log($"LOWER WALL SPOT {id} eye={eyeY} body={bodyY} lights={cone.count}");
                Require(cone.count==1&&cone.lamp==0&&eyeY<1&&bodyY>openTorso*.25f,"spot must stay behind wall");
                wall.enabled=false;
                wall.size=new Vector3(4,5,.03f);
                a.type=LightType.Point;a.transform.position=chest+forward*.86f;
                Frame(.68f,"ClearAgain");
                Require(Math.Abs(eyeY-openEye)<.1f&&Math.Abs(bodyY-openTorso)<.1f,"wall removal");
                a.type=LightType.Point;a.transform.position=center+Vector3.up;
                Frame(.7f,"Top",false);
                Require(Frame(.81f,"Overhead").axis.y>.9f,"vertical direction");
                a.enabled=false;
                Frame(.87f,"Exit");
                var emitter=new GameObject("Weapon").AddComponent<Light>();
                try{
                    emitter.type=LightType.Point;emitter.range=4;emitter.intensity=3;
                    emitter.transform.position=center+forward;
                    ActorShadows.TrackEmitters(emitter.transform);
                    ActorShadows.TrackEmitters(emitter.transform);
                    Require(Frame(.875f,"Equipped").count==1,"weapon light next view / no duplicates");
                    emitter.enabled=false;
                    Require(Frame(.88f,"Disabled",false).count==0,"disabled emitter");
                }finally{Object.DestroyImmediate(emitter.gameObject);}
                var late=new GameObject("Late").AddComponent<Light>();
                try{
                    late.type=LightType.Point;late.range=4;late.intensity=3;
                    late.transform.position=center+forward;
                    int j=1;
                    for(;j<=18;j++)if(Frame(.87f+j/60f,"Late"+j,false).count>0)break;
                    Require(j<=18,"new light missed");
                    Debug.Log("LIGHT DISCOVERY "+id+" "+j+" frames @60Hz");
                }finally{Object.DestroyImmediate(late.gameObject);}
            }
            Debug.Log("LIGHT REPLAY PASS");
        }finally{
            Portrait.ObserveLight=observer;
            ActorShadows.ReplayTime=null;
            ActorShadows.ResetLights();
            cam.targetTexture=null;
            RenderTexture.active=old;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image);
            foreach(var o in new Component[]{wall,a,b,cam})Object.DestroyImmediate(o.gameObject);
            shared.Unload(true);
        }
    }
}
