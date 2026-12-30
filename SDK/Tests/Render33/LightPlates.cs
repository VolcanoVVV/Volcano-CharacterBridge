using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
public static partial class RenderBudgetTests {
    // Frozen framing from the 3.2 measurements. "Off" disables unified
    // reception only; Rollback additionally disables new shadow budgets.
    public static void LightPlates()=>CapturePlates(false);
    public static void RollbackPlates()=>CapturePlates(true);
    static void CapturePlates(bool rollback) {
        Require(Application.isBatchMode, "batch only");
        string folder=RenderProof.Start(rollback?"RollbackPlates":"LightPlates");
        var observer=Portrait.ObserveLight;
        using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
          Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
        resources.LoadEyes(error=>throw new InvalidOperationException(error));
        resources.Activate();
        var style=new PortraitStyle();
        style.rig.transition=0;
        if(rollback){
            style.rig.extinguish=style.rig.localShadows=false;
            style.lensShadows=style.lensMotion=false;
        }
        style.Apply(resources.Contour,1);
        var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam=new GameObject("Probe").AddComponent<Camera>();
        var sun=new GameObject("Sun").AddComponent<Light>();
        var point=new GameObject("Point").AddComponent<Light>();
        var prior=RenderTexture.active;
        var target=RenderTexture.GetTemporary(760,680,24,RenderTextureFormat.ARGBHalf);
        var read=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
        try {
            foreach (var other in Object.FindObjectsByType<Light>())other.enabled=false;
            RenderSettings.ambientMode=AmbientMode.Flat;
            sun.type=LightType.Directional;sun.intensity=1.10f;sun.color=new Color(1,.89f,.76f);
            point.type=LightType.Point;point.range=4;
            cam.enabled=false;cam.targetTexture=target;
            cam.renderingPath=RenderingPath.DeferredShading;
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
            cam.allowHDR=true;cam.allowMSAA=false;cam.fieldOfView=25;cam.nearClipPlane=.015f;cam.cullingMask=1<<22;
            foreach(string id in new[]{"Perlica","Daniya"}){
               void Take(string s,float y,float p,float dy,float size,string mode="Keep"){
                using var actor=new Subject(id,shared,style);
                var fx=actor.fx;
                var skin=actor.skin;
                fx.SetPreview(skin,false);
                if(rollback)fx.LensShadows=false;
                var gaze=actor.profile.art.role.gaze;
                var bones=skin.bones;
                Transform Find(params string[] opts)=>bones.FirstOrDefault(b=>b&&opts.Contains(b.name));
                var head=Find(gaze?.head,"head","Head","頭");
                var left=Find(gaze?.left,"eye_l","L_eye","LeftEye","左目");
                var right=Find(gaze?.right,"eye_r","R_eye","RightEye","右目");
                var paint=actor.fx.InstancePaint(skin);
                var h=skin.sharedMesh.bounds.size.y*skin.transform.lossyScale.y;
                var eyes=(left.position+right.position)*.5f;
                var forward=skin.transform.forward;
                void Setup(string scene,float yaw,float pitch,float offset,float crop){
                    bool red=scene.Contains("Red"),dark=scene.Contains("Dark"),rear=scene.Contains("Rear"),lamp=scene.Contains("Lamp");
                    var center=eyes-Vector3.up*(offset*h);
                    var view=Quaternion.Euler(pitch,yaw,0)*forward;
                    cam.transform.position=center+view*(crop*h/Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad));
                    cam.transform.LookAt(center);
                    sun.enabled=!red&&!dark&&!lamp;
                    sun.transform.forward=new Vector3(.37f,-.82f,rear?1:-1);
                    RenderSettings.sun=sun.enabled?sun:null;
                    RenderSettings.ambientLight=sun.enabled?new Color(.032f,.034f,.04f):Color.black;
                    Portrait.SetSunZenith(sun.enabled?48:110);
                    point.enabled=red||lamp;point.intensity=red?2.5f:2;
                    point.color=red?Color.red:new Color(1,.70f,.40f);
                    point.transform.position=center+forward*.70f+Vector3.up*(red?-.78f:-.22f)+Vector3.right*.46f;
                    ActorShadows.ResetLights();
                }
                var blocks=new System.Collections.Generic.List<GameObject>();
                var original=skin.sharedMaterials;
                Material[] plain=null;
                try{
                   Setup(s,y,p,dy,size);
                   Portrait.SetEnvironment(.72f,1,0,1<<18);
                   if(s=="GlowLamp"){
                    point.transform.position=eyes+Vector3.up*.68f+forward*.23f;
                    point.color=Color.white;point.intensity=2.4f;
                   }
                   void Block(float x,float v,float z,float sx,float sy,float sz){
                    var b=new GameObject("block");blocks.Add(b);b.layer=18;
                    b.transform.position=skin.bounds.center+new Vector3(x,v,z);
                    b.AddComponent<BoxCollider>().size=new Vector3(sx,sy,sz);
                   }
                   if(s=="Shade"||s=="Awning"||s=="Alley"||s=="Room"||s=="Outdoor"){
                    Portrait.SetDaySky(48,new Color(.22f,.32f,.38f),new Color(.38f,.43f,.55f));
                    sun.transform.forward=new Vector3(.65f,-1,0);
                    RenderSettings.ambientLight=Color.black;
                    if(s!="Outdoor")Block(-.89f,.85f,0,.1f,5.4f,24);
                    if(s=="Awning"||s=="Alley"||s=="Room"){
                     Block(0,1.67f,0,6,.2f,6);
                     Block(0,.9f,2.7f,24,5.4f,.1f);Block(0,.9f,-2.7f,24,5.4f,.1f);
                     if(s=="Room"||s=="Alley")Block(s=="Room"?2.7f:15,.85f,0,.1f,5.4f,24);
                    }
                   }
                   Physics.SyncTransforms();
                   ActorShadows.ResetLights();
                   Portrait.ObserveLight=r=>{if(!r.preview)Debug.Log($"AUDIT {id} {s} {mode} sky={r.sky:F5} sun={r.sun:F5} roof={r.cover:F3} walls={r.enclosure:F3} blocked={r.blocked:F3} unified={r.unified}");};
                   if(mode=="Raw"){
                     var flat=Shader.Find("Unlit/Texture");
                     Require(flat&&flat.isSupported,"unlit");
                     plain=paint.Select(m=>new Material(flat){mainTexture=m&&m.HasProperty("_MainTex")?m.GetTexture("_MainTex"):Texture2D.whiteTexture}).ToArray();
                     skin.sharedMaterials=plain;
                   }else{
                    if(mode=="Studio")fx.SetPerformanceLight(skin,true);
                    for(int run=0;run<2;++run){
                     fx.Detach(cam);
                     var batch=new Portrait.Batch{Primary=true,UnifiedOverride=mode!="Off",DeferredOverride=false};
                     Require(fx.PreparePlayer(cam,batch,Portrait.Vision.Visible),"no view "+s);
                     if(run==0)cam.Render();
                    }
                   }
                   cam.Render();RenderTexture.active=target;
                   read.ReadPixels(new Rect(0,0,target.width,target.height),0,0);read.Apply();
                   var png=read.EncodeToPNG();
                   if(mode=="Again")Require(png.SequenceEqual(File.ReadAllBytes(Path.Combine(folder,id+"-"+s+"-Keep.png"))),
                                            "unstable replay "+id+" "+s);
                   File.WriteAllBytes(Path.Combine(folder,id+"-"+s+"-"+mode+".png"),png);
                }finally{
                  Portrait.ObserveLight=observer;fx.Detach(cam);
                  if(plain!=null){skin.sharedMaterials=original;foreach(var m in plain)Object.DestroyImmediate(m);}
                  foreach(var b in blocks)Object.DestroyImmediate(b);
                  Physics.SyncTransforms();
                }
               }
               foreach(var mode in new[]{"Keep","Again","Off","Studio"}){
                 foreach(string s in new[]{"Front","Rear","Dark","GlowRed","GlowLamp","Outdoor","Shade","Awning","Alley","Room"})
                    Take(s,0,0,.14f,.255f,mode);
                 Take("SunFull",0,0,.41f,.53f,mode);Take("RearFull",0,0,.41f,.53f,mode);
                 Take("Jaw",-24,25,.034f,.085f,mode);
                 Take("Lamp",-19,24,.034f,.085f,mode);
                 Take("Red",38,33,.034f,.085f,mode);
               }
               Take("Jaw",-24,25,.034f,.085f,"Raw");
               Take("Red",38,33,.034f,.085f,"Raw");
            }
            Require(Directory.GetFiles(folder,"*.png").Length==124,"incomplete set");
            Debug.Log("LIGHT PLATES PASS");
        }finally{
            cam.targetTexture=null;RenderTexture.active=prior;RenderTexture.ReleaseTemporary(target);
            foreach(var item in new Object[]{cam.gameObject,sun.gameObject,point.gameObject,read})Object.DestroyImmediate(item);
            shared.Unload(true);Portrait.SetLighting(null);
        }
    }
}
