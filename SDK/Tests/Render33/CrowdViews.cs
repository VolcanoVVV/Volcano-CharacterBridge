#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using CharacterBridge;
using Object=UnityEngine.Object;

// Separate from the timing loop. Both views read exactly the same animated rigs.
public static partial class CrowdStudy {
    sealed class Performer : IDisposable {
        public readonly Actor Body;
        public readonly Portrait Paint;
        public readonly string Id;
        public Performer(Role role,int index,AssetBundle shared,PortraitStyle style) {
            Id=role.p.id;
            Body=new Actor(role,index,true);
            try {
                var skin=Body.Skin;
                var shader=CharacterAsset.ResolveRenderer(role.p,role.pack,shared,skin);
                Paint=new Portrait(role.p,shader);
                Paint.SetCompositeContract(PreviewStageTests.RawCrc(Id));
                Paint.Track(skin,null);
                Paint.SetPreview(skin,false);
                style.Apply(Paint);
            } catch { Dispose(); throw; }
        }
        public void Dispose(){Paint?.Dispose();Body.Dispose();}
    }

    public static void Samples() {
        var output=RenderProof.Start("CrowdViews");
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        var pack=AssetBundle.LoadFromFile(Path.Combine(Game,"shared-actions.bundle"));
        var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var main=new GameObject("Main").AddComponent<Camera>();
        var scope=new GameObject("Optic").AddComponent<Camera>();
        var key=new GameObject("Directional").AddComponent<Light>();
        var saved=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(1920,1080,24,RenderTextureFormat.ARGBHalf);
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        var group=new List<Performer>();
        void Clear() {foreach(var member in group)member.Dispose();group.Clear();}
        try {
            using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
                Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
            resources.LoadEyes(error=>throw new InvalidOperationException(error));resources.Activate();
            var style=new PortraitStyle();style.rig.transition=0;style.Apply(resources.Contour,1);
            var book=Library.Read(pack);
            using var perlica=new Role("Perlica",book);
            using var daniya=new Role("Daniya",book);
            using var log=new StreamWriter(Path.Combine(output,"crowd-views.csv"));
            log.WriteLine("count,state,actors,views,groups,submitted,pixels,pose");
            foreach(var cam in new[]{main,scope}){
                cam.enabled=false;cam.renderingPath=RenderingPath.DeferredShading;
                cam.allowHDR=true;cam.allowMSAA=false;cam.useOcclusionCulling=false;
                cam.cullingMask=1<<22;cam.targetTexture=rt;
                cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.048f,.068f,.09f);
            }
            foreach(var light in Object.FindObjectsByType<Light>())light.enabled=false;
            key.enabled=true;key.type=LightType.Directional;key.intensity=1.1f;
            key.transform.rotation=Quaternion.LookRotation(new Vector3(-.52f,-.6f,-.75f));RenderSettings.sun=key;
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.gray*.18f;
            Portrait.SetEnvironment(.72f,1,0,0);
            var batch=new Portrait.Batch{Transient=true,Partition=true,UnifiedOverride=true,DeferredOverride=false};
            ulong Pose() {
                Row state=new Row{digest=14695981039346656037UL};
                foreach(var actor in group)actor.Body.CheckPose(ref state,false);
                return state.digest;
            }
            Color32[] Draw(Camera view,string state,int expected){
                var pose=Pose();
                batch.Reset();batch.Primary=view==main;
                int submitted=0;
                foreach(var actor in group) {
                    if(actor.Paint.PreparePlayer(view,batch,Portrait.Vision.Visible))submitted++;
                }
                Check(submitted==expected&&batch.Active==expected,"draw count "+state+" "+submitted+"/"+expected);
                view.Render();RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);image.Apply(false,false);
                var pixels=image.GetPixels32();
                int coverage=0;
                foreach(var p in pixels) {
                    if(!p.Equals(pixels[0]))coverage++;
                    if(p.r>248&&p.g<6&&p.b>248)throw new InvalidDataException("error shader "+state);
                }
                Check(coverage>3000&&coverage<pixels.Length*9/10,"missing crowd "+state+" "+coverage);
                Check(pose==Pose(),"view advanced simulation "+state);
                File.WriteAllBytes(Path.Combine(output,group.Count+"-"+state+".png"),image.EncodeToPNG());
                log.WriteLine($"{group.Count},{state},{string.Join("+",group.Select(p=>p.Id))},{view.name},{batch.Groups},{submitted},{coverage},{pose:X16}");
                log.Flush();
                return pixels;
            }
            foreach(int n in new[]{1,4,8}){
                try {
                    for(int i=0;i<n;i++)group.Add(new Performer(i%2==0?perlica:daniya,i,shared,style));
                    var target=new Vector3((n-1)*.50f,.95f,0);
                    main.fieldOfView=40;main.transform.position=target+Vector3.forward*(n==1?4.1f:n==4?5.45f:8.3f);
                    main.transform.LookAt(target);
                    scope.fieldOfView=15;scope.transform.position=target+Vector3.forward*20;scope.transform.LookAt(target);
                    for(int frame=-30;frame<240;frame++) {
                        Row r=default;
                        foreach(var actor in group)actor.Body.Tick(ref r,frame,60,n>1);
                        if(frame!=0&&frame!=59&&frame!=119&&frame!=120&&frame!=179&&frame!=180&&frame!=239)continue;
                        // In executeMethod many simulated ticks share one Unity frame.
                        // Refresh the skinned vertex cache once per new pose only. Do not
                        // invalidate it between the main, optic or hide/restore reads.
                        foreach(var actor in group){actor.Body.Skin.enabled=false;actor.Body.Skin.enabled=true;}
                        if(frame==0||frame==59||frame==119||frame==180||frame==239)Draw(main,"main"+frame,n);
                        if(frame==120||frame==179) {
                            var first=Draw(main,"main"+frame,n);
                            Draw(scope,"lens"+frame,n);
                            Check(first.SequenceEqual(Draw(main,"repeat"+frame,n)),"scope changed main "+frame);
                        }
                    }
                    if(n>1) {
                        var first=Draw(main,"before",n);
                        var tail=group[n-1];
                        tail.Body.Skin.enabled=false;
                        var fewer=Draw(main,"hidden",n-1);
                        Check(!first.SequenceEqual(fewer),"last actor invisible");
                        tail.Body.Skin.enabled=true;
                        Check(first.SequenceEqual(Draw(main,"restored",n)),"reappearance mismatch");
                        // Drop both command streams before changing the role at the same slot.
                        foreach(var member in group){member.Paint.Detach(main);member.Paint.Detach(scope);}
                        group.RemoveAt(n-1);tail.Dispose();
                        var fresh=new Performer(perlica,n-1,shared,style);
                        group.Add(fresh);
                        Row scratch=default;
                        for(int frame=-30;frame<240;frame++)fresh.Body.Tick(ref scratch,frame,60,true);
                        fresh.Body.Skin.enabled=false;fresh.Body.Skin.enabled=true;
                        Check(!first.SequenceEqual(Draw(main,"changed",n)),"swap failed");
                    }
                }finally{Clear();}
                Check(main.commandBufferCount==0&&scope.commandBufferCount==0,"stale crowd camera");
            }
        }finally{
            Clear();main.targetTexture=null;scope.targetTexture=null;RenderTexture.active=saved;RenderSettings.sun=null;
            RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(image);
            Object.DestroyImmediate(main.gameObject);Object.DestroyImmediate(scope.gameObject);Object.DestroyImmediate(key.gameObject);
            shared.Unload(true);pack.Unload(true);
        }
        Debug.Log("CROWD VIEWS PASS");
    }
}
#endif
