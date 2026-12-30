#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static partial class RenderBudgetTests {
    // Inspect the source colour presented to sensors, before any EFT post stack.
    public static void Surfaces(){
        Require(Application.isBatchMode,"batch only");
        string folder=RenderProof.Start("Surfaces");
        var curve=new LightingRig{minimumVisibility=.11f};
        Require(curve.DiffuseMinimum(false,0)==.11f&&curve.DiffuseMinimum(true,float.NaN)==.11f,"unknown ambient");
        Require(curve.DiffuseMinimum(true,0)==0&&curve.DiffuseMinimum(true,.012f)==.11f,"ambient endpoints");
        float prev=0;
        for(int i=1;i<=120;i++){
            float level=curve.DiffuseMinimum(true,i*.0001f);
            Require(level>=prev&&level-prev<.0015f,"ambient ramp");
            prev=level;
        }
        curve.extinguish=false;Require(curve.DiffuseMinimum(true,0)==.11f,"legacy floor");
        using var csv=new StreamWriter(Path.Combine(folder,"surface.csv"));
        csv.WriteLine("id,frame,mode,time,lamps,lampKey,shadow,sky,energy,level,meanY,p95Y,maxY,over32");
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
        const int size=640;
        var prior=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(size,size,24,RenderTextureFormat.ARGBHalf);
        var heat=RenderTexture.GetTemporary(size,size,0,RenderTextureFormat.ARGB32);
        var image=new Texture2D(size,size,TextureFormat.RGB24,false);
        var tiles=new Texture2D(size,size,TextureFormat.RGBA32,false);
        var black=new Color32(0,0,0,255);var white=new Color32(255,255,255,255);
        bool LightSquare(int x,int y)=>((x/32+y/32)&1)!=0;
        var pattern=new Color32[size*size];
        var bg=new CommandBuffer{name="surface background"};
        var sensor=new CommandBuffer{name="GBuffer sample"};
        var main=new GameObject("world").AddComponent<Camera>();
        var lens=new GameObject("optic").AddComponent<Camera>();
        var key=new GameObject("side white").AddComponent<Light>();
        var oldObserver=Portrait.ObserveLight;
        Portrait.LightReport sample=default;
        var batch=new Portrait.Batch{Primary=true,UnifiedOverride=true,DeferredOverride=false};
        var problems=new System.Collections.Generic.List<string>();
        void Test(bool ok,string message){if(!ok)problems.Add(message);}
        try{
            foreach(var l in Object.FindObjectsByType<Light>())l.enabled=false;
            RenderSettings.sun=null;
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=Color.black;
            Portrait.SetEnvironment(.72f,1,0,0);
            Portrait.SetDaySky(115,Color.black,Color.black);
            Portrait.ObserveLight=r=>sample=r;
            foreach(var cam in new[]{main,lens}){
                cam.enabled=false;cam.renderingPath=RenderingPath.DeferredShading;
                cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
                cam.allowHDR=true;cam.allowMSAA=cam.useOcclusionCulling=false;
                cam.targetTexture=rt;cam.cullingMask=1<<22;cam.nearClipPlane=.01f;
                cam.fieldOfView=27;
            }
            main.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,bg);
            sensor.Blit(BuiltinRenderTextureType.GBuffer0,heat);
            sensor.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            key.type=LightType.Point;key.range=4;key.intensity=3.2f;key.color=Color.white;
            float saved=rig.minimumVisibility;
            foreach(string id in new[]{"Perlica","Daniya"}){
                using var actor=new Subject(id,shared,style);
                var fx=actor.fx;var skin=actor.skin;
                fx.SetPreview(skin,false);
                var gaze=actor.profile.art.role.gaze;
                var bones=skin.bones;
                Transform Bone(params string[] names)=>bones.FirstOrDefault(t=>t&&names.Contains(t.name));
                var left=Bone(gaze?.left,"eye_l","L_eye","LeftEye","左目");
                var right=Bone(gaze?.right,"eye_r","R_eye","RightEye","右目");
                var root=Bone(actor.profile.root);
                var forward=skin.transform.forward;
                var center=(left.position+right.position)*.5f;
                float h=skin.sharedMesh.bounds.size.y*skin.transform.lossyScale.y;
                void Aim(Camera cam,Vector3 point,float distance,float fov){
                    cam.transform.position=point+forward*distance;cam.transform.LookAt(point);
                    cam.fieldOfView=fov;cam.ResetProjectionMatrix();
                }
                var middle=center-Vector3.up*(.118f*h);
                Aim(main,middle,.215f*h/Mathf.Tan(13.5f*Mathf.Deg2Rad),27);
                key.transform.position=middle+forward*.91f+Vector3.right*.47f;
                key.enabled=false;
                ActorShadows.ResetLights();
                float t=0;
                Color32[] Shot(string label,Camera cam,Portrait.Vision mode=Portrait.Vision.Visible,int background=-1,bool save=true){
                    ActorShadows.ReplayTime=t;
                    bg.Clear();
                    if(background>=0){
                        for(int i=0;i<pattern.Length;i++)
                            pattern[i]=(background==1||background==2&&LightSquare(i%size,i/size))?white:black;
                        tiles.SetPixels32(pattern);tiles.filterMode=FilterMode.Point;tiles.Apply(false);
                        bg.Blit(tiles,BuiltinRenderTextureType.CameraTarget);
                    }
                    batch.Reset();batch.Primary=cam==main;sample=default;
                    Require(fx.PreparePlayer(cam,batch,mode),"prepare "+label+" "+fx.Status);
                    bool thermal=mode==Portrait.Vision.Thermal;
                    if(thermal)cam.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,sensor);
                    try{cam.Render();}finally{if(thermal)cam.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,sensor);}
                    RenderTexture.active=thermal?heat:rt;
                    image.ReadPixels(new Rect(0,0,size,size),0,0,false);image.Apply(false,false);
                    var pixels=image.GetPixels32();
                    if(save)File.WriteAllBytes(Path.Combine(folder,id+"-"+label+".png"),image.EncodeToPNG());
                    var lum=new float[pixels.Length];
                    for(int i=0;i<lum.Length;i++){
                        var p=pixels[i];lum[i]=p.r*.2126f+p.g*.7152f+p.b*.0722f;
                    }
                    Array.Sort(lum);
                    csv.WriteLine(FormattableString.Invariant($"{id},{label},{mode},{t:F3},{sample.count},{sample.lamp},{sample.weight:F3},{sample.sky:F4},{sample.energy:F4},{sample.level:F4},{lum.Average():F3},{lum[lum.Length*95/100]:F3},{lum.Last():F3},{lum.Count(v=>v>32)}"));
                    csv.Flush();
                    return pixels;
                }
                int Diff(Color32 a,Color32 b)=>Math.Max(Math.Abs(a.r-b.r),Math.Max(Math.Abs(a.g-b.g),Math.Abs(a.b-b.b)));
                int Changed(Color32[] a,Color32[] b,int gate=1){
                    int n=0;for(int i=0;i<a.Length;i++)if(Diff(a[i],b[i])>gate)n++;return n;
                }
                rig.minimumVisibility=saved;rig.extinguish=false;
                var legacy=Shot("legacy",main);
                rig.extinguish=true;
                var dark=Shot("dark",main);
                rig.minimumVisibility=0;
                var zero=Shot("zero",main);
                Test(Changed(legacy,zero)>20000&&Changed(dark,zero)==0&&dark.All(p=>Diff(p,black)<=1),"zero visibility "+id);
                rig.minimumVisibility=saved;
                Portrait.SetSunZenith(-1);
                var missing=Shot("missing",main);
                Test(Changed(missing,legacy)==0&&!sample.skyValid,"unknown sky fallback "+id);
                var invalid=new Color(float.NaN,0,0);
                Portrait.SampleDaySky(115,invalid,null);
                Test(Changed(Shot("noDome",main,save:false),legacy)==0&&!sample.skyValid,"skipped scattering "+id);
                Portrait.SampleDaySky(115,Color.black,null);
                Test(Changed(Shot("ambientZero",main,save:false),zero)==0&&sample.skyValid,"measured zero ambient "+id);
                Portrait.SetDaySky(115,invalid,Color.black);
                Test(Changed(Shot("skyZero",main,save:false),zero)==0&&sample.skyValid,"measured zero sky "+id);
                Portrait.SetDaySky(115,Color.black,Color.black);
                RenderSettings.ambientLight=new Color(.02f,.02f,.02f);
                var weak=Shot("weak",main);
                rig.extinguish=false;
                var oldWeak=Shot("weakBefore",main,save:false);
                Test(Changed(weak,oldWeak)==0,"existing low light "+id);
                rig.extinguish=true;
                RenderSettings.ambientLight=Color.black;
                Debug.Log($"SURFACE DARK {id} changed={Changed(dark,zero)} old={Changed(legacy,zero)}");
                t=.15f;key.enabled=true;
                Shot("enter",main,save:false);
                t=.27f;
                var ink=Shot("black",main,background:0);
                var whiteBack=Shot("white",main,background:1);
                var checker=Shot("checker",main,background:2);
                int leak=0,clear=0,covered=0,partial=0;
                for(int i=0;i<ink.Length;i++){
                    var delta=Diff(ink[i],whiteBack[i]);
                    if(delta>=254)clear++;else if(delta<=1)covered++;else partial++;
                    if(Diff(checker[i],LightSquare(i%size,i/size)?whiteBack[i]:ink[i])>2)leak++;
                }
                Debug.Log($"SURFACE OVER {id} background={clear} covered={covered} blended={partial} mismatch={leak}");
                Test(clear>1200&&covered>5000&&leak==0,"coverage "+id);
                var visible=Shot("before",main);
                var night=Shot("night",main,Portrait.Vision.Night);
                Test(main.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==0&&sample.lamp==0&&!sample.unified,"NV route "+id);
                var hot=Shot("heat",main,Portrait.Vision.Thermal);
                Test(main.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==0&&main.GetCommandBuffers(CameraEvent.AfterGBuffer).Length==1,"thermal route "+id);
                Test(hot.Count(p=>p.r>20&&Math.Abs(p.r-p.g)<3)>100,"thermal buffer "+id);
                var after=Shot("after",main);
                Test(Changed(visible,after)==0&&main.GetCommandBuffers(CameraEvent.AfterGBuffer).Length==0,"stale sensor "+id);
                var again=Shot("night2",main,Portrait.Vision.Night,save:false);
                Test(Changed(night,again)==0,"NV repeat "+id);
                fx.SetPreview(skin,true);Shot("studio",main);
                Test(sample.preview&&sample.count==0,"studio isolation "+id);
                fx.SetPreview(skin,false);
                foreach(float d in new[]{20f,48f}){
                    ActorShadows.ResetLights();
                    var target=root.position+Vector3.up*.16f;
                    Aim(main,target,d,60);Aim(lens,target,d,d>30?6:15);
                    for(int i=0;i<5;i++){
                        t=(d+i)*.04f;
                        Shot("world"+d+"-"+i,main,save:i==4);
                        Test(sample.lamp==0,"world projection outside range "+id);
                        Shot("lens"+d+"-"+i,lens,save:i==4);
                        Test((sample.lamp!=0)==(i>=3),"scope projection "+id+" "+d+" frame "+i);
                    }
                    key.enabled=false;t+=.01f;
                    Shot("extinguish"+d,lens,save:false);
                    Test(sample.count==0&&sample.lamp==0,"delayed switch-off "+id);
                    key.enabled=true;
                }
                fx.Detach(main);fx.Detach(lens);
                Test(main.commandBufferCount==1&&lens.commandBufferCount==0,"camera lifetime "+id);
            }
        } finally {
            ActorShadows.ReplayTime=null;ActorShadows.ResetLights();
            Portrait.ObserveLight=oldObserver;Portrait.SetLighting(null);
            main.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,bg);bg.Release();sensor.Release();
            RenderTexture.active=prior;
            main.targetTexture=lens.targetTexture=null;
            RenderTexture.ReleaseTemporary(rt);RenderTexture.ReleaseTemporary(heat);
            Object.DestroyImmediate(image);Object.DestroyImmediate(tiles);
            foreach(var x in new Component[]{main,lens,key})Object.DestroyImmediate(x.gameObject);
            shared.Unload(true);
        }
        if(problems.Count>0){Debug.Log("SURFACE CHECK "+string.Join(" | ",problems));return;}
        Debug.Log("SURFACE PASS");
    }
}
#endif
