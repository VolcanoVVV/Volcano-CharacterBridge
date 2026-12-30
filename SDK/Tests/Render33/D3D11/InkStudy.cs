using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using CharacterBridge;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Ticks=System.Diagnostics.Stopwatch;

// This file is injected only by the isolated test runner. Neither the plugin
// nor its C# callers are included in a player, SDK asset or role bundle.
internal static class InkStudy {
    [DllImport("CBRenderClock")] internal static extern IntPtr CBStudyEvent();
    [DllImport("CBRenderClock")] internal static extern int CBStudyRead([Out] double[] dst,int n);
    internal static ResolveArea Area;
    internal static IntPtr Pointer;
    internal static bool Profile;
    internal static readonly bool SkipDepth=Environment.GetEnvironmentVariable("CB_INK_NO_VEIL_DEPTH")=="1";
    internal static string Mode,Key;
    internal static StreamWriter DrawLog;
    internal static RenderTexture Guide;
    internal static void Mark(CommandBuffer cb,int i){
        if(Profile)cb.IssuePluginEvent(Pointer,i);
    }
    internal static bool Clip(CommandBuffer cb,int w,int h){
        if(Mode!="Bounds"||Area.Pixels>=w*h*.8f||Area.Pixels<=0)return false;
        var r=Area.CoverFlip(h);
        const int pad=36;
        int left=Math.Max(0,r.left-pad),bottom=Math.Max(0,r.bottom-pad);
        int right=Math.Min(w,r.right+pad),top=Math.Min(h,r.top+pad);
        cb.EnableScissorRect(new Rect(left,bottom,right-left,top-bottom));
        return true;
    }
    internal static InkPair Pair;
    internal static bool Paired=>Mode=="Mrt";
    internal static RenderTargetIdentifier[] Targets=new RenderTargetIdentifier[2];
    internal static readonly System.Collections.Generic.Dictionary<int,Material> Candidates=new System.Collections.Generic.Dictionary<int,Material>();
    internal static void ClearCandidates(){
        foreach(var m in Candidates.Values)Object.DestroyImmediate(m);
        Candidates.Clear();
    }
    internal static float Inner=>Mode=="Interior"?.25f:1;
    static readonly System.Collections.Generic.Dictionary<Material,Vector4> changed=new System.Collections.Generic.Dictionary<Material,Vector4>();
    internal static void Restore(){
        if(changed.Count==0)return;
        foreach(var p in changed)if(p.Key)p.Key.SetVector("_CBStrokeStyle",p.Value);
        changed.Clear();
    }
    internal static void Snapshot(CommandBuffer cb,int id){
        if(Guide)cb.CopyTexture(new RenderTargetIdentifier(id),new RenderTargetIdentifier(Guide));
    }
    internal static bool RemoveFine(Material m){
        if(Mode!="Fine")return false;
        int zone=m.HasProperty("_CBStrokeStyle")?Mathf.RoundToInt(m.GetVector("_CBStrokeStyle").x):0;
        return zone==4||zone==5||zone==6;
    }
    internal static bool Empty(Material m){
        return Mode=="Hidden"&&((m.HasProperty("_CBMmd")&&m.GetVector("_CBMmd").x>=3)||
            (m.HasProperty("_CBTint")&&m.GetVector("_CBTint").w<.005f));
    }
    internal static void Draw(string stage,CommandBuffer cb,SkinnedMeshRenderer s,Material m,int i,int pass){
        if(stage=="VeilDepth"&&SkipDepth)return;
        if(stage=="Main"&&(Paired||Mode=="Stock")){m=Candidates[i];pass=Paired?1:0;}
        if(Mode=="Interior"&&stage=="Trace"&&m.HasProperty("_CBStrokeStyle")&&!changed.ContainsKey(m)){
            var style=m.GetVector("_CBStrokeStyle");
            changed.Add(m,style); style.w*=Inner;m.SetVector("_CBStrokeStyle",style);
        }
        if(DrawLog!=null){
            var mesh=s.sharedMesh;
            var mat=stage=="Guide"||stage=="Trace"?s.sharedMaterials[i]:m;
            float V(string k,int c,float d=0)=>mat&&mat.HasProperty(k)?mat.GetVector(k)[c]:d;
            DrawLog.WriteLine(FormattableString.Invariant($"{Key},{stage},{i},{mesh.GetIndexCount(i)/3},{m.shader.name},{pass},{V("_CBStrokeStyle",0)},{V("_CBMmd",0)},{V("_CBTint",3,1)},{(mat&&mat.HasProperty("_CBRainCull")?mat.GetFloat("_CBRainCull"):0)}"));
        }
        cb.DrawRenderer(s,m,i,pass);
    }
}

public static partial class RenderBudgetTests {
    public static void InkProfile(){
        Require(Application.isBatchMode&&SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11,"D3D11 batch only");
        int samples=int.Parse(Environment.GetEnvironmentVariable("CB_INK_N")??"2");
        int rounds=int.Parse(Environment.GetEnvironmentVariable("CB_INK_BLOCKS")??"1");
        var modes=(Environment.GetEnvironmentVariable("CB_INK_CASES")??"Clone,Bounds,Interior,Mrt").Split(',');
        var heights=(Environment.GetEnvironmentVariable("CB_INK_SIZES")??"1080").Split(',').Select(int.Parse).ToArray();
        var depths=(Environment.GetEnvironmentVariable("CB_INK_DEPTHS")??"3").Split(',').Select(int.Parse).ToArray();
        var allowed=new[]{"Clone","Bounds","Interior","Mrt","Hidden","Fine"};
        Require(modes.All(m=>allowed.Contains(m))&&modes.Distinct().Count()==modes.Length,"Invalid or duplicate study mode");
        Require(samples>0&&rounds>0&&heights.All(h=>h==1080||h==2160)&&depths.All(d=>d>0&&d<28),"Invalid study dimensions");
        string path=RenderProof.Start("InkProfile");
        using var table=new StreamWriter(Path.Combine(path,"frames.csv"));
        using var picture=new StreamWriter(Path.Combine(path,"coverage.csv"));
        using var mrt=new StreamWriter(Path.Combine(path,"paired.csv"));
        mrt.WriteLine("actor,height,depth,slots,covered,protected,missingOrAdded,protectionMismatch,idMismatch,hairMismatch,depthMismatch,maxDz,alphaMismatch,rgbMismatch");
        using var draws=new StreamWriter(Path.Combine(path,"draws.csv"));
        table.WriteLine("actor,height,depth,pair,block,leg,mode,index,cpuUs,renderSubmitUs,syncUs,gpuUs,status,marks,"+string.Join(",",Enumerable.Range(0,16).Select(t=>"us"+t)));
        draws.WriteLine("actor,height,depth,mode,stage,slot,triangles,shader,pass,zone,blend,alpha,cull");
        picture.WriteLine("actor,height,depth,mode,stroke,roiPixels,screenPixels,guideBytes,bodyPixels,headPixels,covered,protected,guideDiff,protectedDiff,colorDiff,maxColorError,absError");
        using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
        resources.LoadEyes(error=>throw new InvalidOperationException(error));resources.Activate();
        var style=new PortraitStyle();style.rig.transition=0;style.Apply(resources.Contour,1);
        var shared=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam=new GameObject("Cost").AddComponent<Camera>();
        var point=new GameObject("Warm").AddComponent<Light>();
        UnityEditor.ShaderUtil.allowAsyncCompilation=false;
        InkStudy.Pointer=InkStudy.CBStudyEvent();
        var start=new CommandBuffer{name="Open GPU query"};
        var stop=new CommandBuffer{name="Close GPU query"};
        var collect=new CommandBuffer{name="Collect retired GPU query"};
        var stamp=new double[16];
        var batch=new Portrait.Batch{Primary=true,UnifiedOverride=true,DeferredOverride=false};
        var active=RenderTexture.active;
        var single=new Texture2D(1,1,TextureFormat.RGBA32,false);
        try {
            Debug.Log("INK MEASURE "+SystemInfo.graphicsDeviceName+" "+SystemInfo.graphicsDeviceVersion);
            foreach(var light in Object.FindObjectsByType<Light>())light.enabled=false;
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
            RenderSettings.sun=null;Portrait.SetSunZenith(-1);Portrait.SetEnvironment(.72f,1,0,0);
            point.type=LightType.Point;point.intensity=3.2f;point.range=4;
            point.color=new Color(1,.80f,.64f);point.enabled=true;
            cam.enabled=false;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
            cam.renderingPath=RenderingPath.DeferredShading;cam.fieldOfView=52;
            cam.allowHDR=true;cam.allowMSAA=false;cam.nearClipPlane=.02f;cam.cullingMask=1<<22;
            start.IssuePluginEvent(InkStudy.Pointer,0);stop.IssuePluginEvent(InkStudy.Pointer,15);
            collect.IssuePluginEvent(InkStudy.Pointer,16);
            cam.AddCommandBuffer(CameraEvent.BeforeGBuffer,start);
            cam.AddCommandBuffer(CameraEvent.AfterEverything,stop);
            foreach(var id in new[]{"Perlica","Daniya"}){
                using var actor=new Subject(id,shared,style);
                var skin=actor.skin;var fx=actor.fx;fx.SetPreview(skin,false);
                var center=skin.bounds.center;
                point.transform.position=center+skin.transform.forward*.86f+Vector3.up*.76f+Vector3.right*.6f;
                ActorShadows.ResetLights();
                ActorShadows.ReplayTime=0;
                foreach(int h in heights)foreach(int d in depths){
                    int w=h*16/9;var key=id+","+h+","+d;
                    var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGBHalf);
                    var guide=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.RGHalf,RenderTextureReadWrite.Linear);
                    var read=new Texture2D(w,h,TextureFormat.RGBA32,false);
                    var ids=new Texture2D(w,h,TextureFormat.RGFloat,false,true);
                    try{
                        cam.targetTexture=rt;
                        cam.transform.position=center+skin.transform.forward*d;cam.transform.LookAt(center);
                        bool Prepare(){batch.Reset();return fx.PreparePlayer(cam,batch,Portrait.Vision.Visible);}
                        Color32[] original=null;float[] cls=null;
                        void Inspect(string mode){
                            InkStudy.Mode=mode;InkStudy.Key=key+","+mode;
                            InkStudy.Restore();
                            InkStudy.DrawLog=draws;InkStudy.Guide=guide;
                            using var pair=mode=="Base"?new InkPair(w,h):null;
                            InkStudy.Pair=pair;
                            Require(Prepare(),"profile view");
                            InkStudy.DrawLog=null;InkStudy.Guide=null;
                            if(pair!=null){cam.Render();Fence();}
                            cam.Render();
                            RenderTexture.active=rt;
                            read.ReadPixels(new Rect(0,0,w,h),0,0,false);
                            var colors=read.GetPixels32();
                            RenderTexture.active=guide;
                            ids.ReadPixels(new Rect(0,0,w,h),0,0,false);
                            var p=ids.GetRawTextureData<float>();
                            if(mode=="Stock"){original=colors;cls=p.ToArray();}
                            if(original==null){original=colors;cls=p.ToArray();pair.Compare(mrt,key,cls);InkStudy.Pair=null;}
                            int covered=0,protect=0,changed=0,special=0,different=0,mx=0;long abs=0;
                            for(int i=0;i<w*h;i++){
                                var tag=p[2*i+1];
                                if(tag!=0)covered++;
                                if(tag<0)protect++;
                                if(tag!=cls[2*i+1]||p[2*i]!=cls[2*i])changed++;
                                if((tag<0)!=(cls[2*i+1]<0))special++;
                                var a=colors[i];var b=original[i];
                                int err=Math.Max(Math.Abs(a.r-b.r),Math.Max(Math.Abs(a.g-b.g),Math.Abs(a.b-b.b)));
                                if(err>0){different++;mx=Math.Max(mx,err);abs+=err;}
                            }
                            if(covered==0)Debug.LogWarning("INVALID EMPTY GUIDE "+mode+" "+key);
                            picture.WriteLine($"{InkStudy.Key},{fx.LastStrokeName},{InkStudy.Area.Pixels},{w*h},{w*h*4},{fx.BodyPixels},{fx.HeadPixels},{covered},{protect},{changed},{special},{different},{mx},{abs}");
                            picture.Flush();draws.Flush();
                            if(mode=="Base"||different>0)File.WriteAllBytes(Path.Combine(path,key.Replace(',','-')+"-"+mode+".png"),read.EncodeToPNG());
                        }
                        var dot=new Rect(0,0,1,1);
                        void Fence(){
                            RenderTexture.active=rt;
                            single.ReadPixels(dot,0,0,false);
                        }
                        void Measure(string pair,int block,int leg,string mode,int index,bool profile){
                            if(InkStudy.Mode!=mode)InkStudy.Restore();
                            InkStudy.Mode=mode;InkStudy.Profile=profile;
                            long t=Ticks.GetTimestamp();
                            if(!Prepare())throw new Exception("render prepare");
                            long a=Ticks.GetTimestamp();
                            cam.Render();
                            long b=Ticks.GetTimestamp();
                            Fence();
                            long c=Ticks.GetTimestamp();
                            if(index<0)return;
                            Graphics.ExecuteCommandBuffer(collect);
                            Fence();
                            int status=InkStudy.CBStudyRead(stamp,16);
                            double s=1e6/Ticks.Frequency;
                            table.Write(FormattableString.Invariant($"{key},{pair},{block},{leg},{mode},{index},{(a-t)*s:F3},{(b-a)*s:F3},{(c-b)*s:F3},{(status==1?stamp[15]:-1):F3},{status},{(profile?1:0)}"));
                            for(int f=0;f<16;f++)table.Write(FormattableString.Invariant($",{(status==1?stamp[f]:-1):F3}"));
                            table.WriteLine();
                            if(status!=1&&index==0){table.Flush();Debug.LogWarning("GPU clock "+status);}
                        }
                        InkStudy.Mode="Base";
                        Require(Prepare(),"initial view");
                        cam.Render();ActorShadows.ReplayTime=.15f;
                        for(int j=0;j<6;j++)Measure("Warm",0,0,"Base",-1,false);
                        Inspect("Base");
                        foreach(var m in modes.Where(m=>m!="Mrt"))Inspect(m);
                        if(modes.Contains("Mrt")){Inspect("Stock");Inspect("Mrt");}
                        foreach(var m in (modes.Contains("Mrt")?new[]{"Base","Stock"}:new[]{"Base"}).Concat(modes))
                            for(int j=-2;j<Math.Max(samples,5);j++)Measure("Phases",0,0,m,j,true);
                        for(int block=0;block<rounds;block++)
                            for(int k=0;k<modes.Length;k++){
                                var pair=modes[(k+block)%modes.Length];
                                for(int leg=0;leg<4;leg++){
                                    var mode=leg==0||leg==3?(pair=="Mrt"?"Stock":"Base"):pair;
                                    for(int j=-3;j<samples;j++)Measure(pair,block,leg,mode,j,false);
                                }
                                table.Flush();
                            }
                        Debug.Log("INK FINISHED "+key+" "+fx.LastStrokeName);
                    }finally{
                        InkStudy.Restore();InkStudy.ClearCandidates();
                        cam.targetTexture=null;RenderTexture.active=active;
                        RenderTexture.ReleaseTemporary(rt);RenderTexture.ReleaseTemporary(guide);
                        Object.DestroyImmediate(read);Object.DestroyImmediate(ids);
                    }
                }
            }
            Debug.Log("INK COST PASS");
        }finally{
            InkStudy.Guide=null;InkStudy.DrawLog=null;ActorShadows.ReplayTime=null;ActorShadows.ResetLights();
            RenderTexture.active=active;cam.RemoveAllCommandBuffers();start.Release();stop.Release();collect.Release();
            Object.DestroyImmediate(single);Object.DestroyImmediate(cam.gameObject);Object.DestroyImmediate(point.gameObject);
            shared.Unload(true);Portrait.SetLighting(null);
        }
    }
}

// Probe the same meshes and actual camera depth in a second attachment.
// Always compare to the independent guide, even on apparently matching slots.
internal sealed class InkPair : IDisposable {
    readonly RenderTexture a,b,ids;
    readonly System.Collections.Generic.List<Material> copy=new System.Collections.Generic.List<Material>();
    readonly Shader template;
    internal InkPair(int w,int h){
        if(SystemInfo.supportedRenderTargetCount<2||!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf))throw new NotSupportedException("MRT");
        template=Shader.Find("Hidden/CharacterBridge/InkStudy");
        if(!template||UnityEditor.ShaderUtil.ShaderHasError(template))throw new InvalidOperationException("MRT shader");
        a=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
        b=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
        ids=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.RGHalf,RenderTextureReadWrite.Linear);
    }
    public void Begin(CommandBuffer cb,Rect viewport){
        cb.SetRenderTarget(a,BuiltinRenderTextureType.CameraTarget);
        cb.ClearRenderTarget(false,true,Color.clear);
        cb.SetViewport(viewport);
    }
    public void Slot(CommandBuffer cb,SkinnedMeshRenderer skin,int slot,Material m,float depth,float id){
        var clone=new Material(template);copy.Add(clone);clone.CopyPropertiesFromMaterial(m);
        // GeneralBrush supplies these neutral values for legacy materials
        // without a PMX morph stream. CopyProperties may write zero to a
        // property which only exists on the new shader.
        if(!m.HasProperty("_CBTint")||!m.HasProperty("_CBEdge")){
            clone.SetVector("_CBTint",Vector4.one);
            clone.SetVector("_CBEdge",Vector4.one);
        }
        if(!m.HasProperty("_CBMmd"))clone.SetVector("_CBMmd",new Vector4(0,1,.32f,1));
        clone.SetVector("_ProbeOwner",new Vector4(depth,id,0,0));
        // Keep exactly the same material for both timed variants, including
        // all texture transforms, keywords and values not declared by the old role.
        InkStudy.Candidates.Add(slot,clone);
        UnityEditor.ShaderUtil.CompilePass(clone,0,true);
        UnityEditor.ShaderUtil.CompilePass(clone,1,true);
        cb.DrawRenderer(skin,clone,slot,0);
    }
    public void Submit(CommandBuffer cb,SkinnedMeshRenderer skin,int[] indices,Rect viewport){
        cb.SetRenderTarget(new RenderTargetIdentifier[]{b,ids},BuiltinRenderTextureType.CameraTarget);
        cb.ClearRenderTarget(false,true,Color.clear);
        cb.SetViewport(viewport);
        for(int i=0;i<copy.Count;i++)cb.DrawRenderer(skin,copy[i],indices[i],1);
    }
    public void Compare(StreamWriter log,string key,float[] reference){
        int w=a.width,h=a.height;
        var read=new Texture2D(w,h,TextureFormat.RGBAHalf,false,true);
        var tags=new Texture2D(w,h,TextureFormat.RGFloat,false,true);
        var old=RenderTexture.active;
        try{
            var rect=new Rect(0,0,w,h);
            RenderTexture.active=a;read.ReadPixels(rect,0,0,false);
            var orig=read.GetRawTextureData<ushort>().ToArray();
            RenderTexture.active=b;read.ReadPixels(rect,0,0,false);
            var now=read.GetRawTextureData<ushort>();
            RenderTexture.active=ids;tags.ReadPixels(rect,0,0,false);
            var next=tags.GetRawTextureData<float>();
            int alpha=0,zero=0,neg=0,owner=0,color=0,depth=0,hair=0,visible=0,protectedCount=0;
            float maxZ=0;
            for(int i=0;i<w*h;i++){
                int k=4*i,j=2*i;
                float p=reference[j+1],q=next[j+1];
                if(now[k+3]!=orig[k+3])alpha++;
                if(now[k]!=orig[k]||now[k+1]!=orig[k+1]||now[k+2]!=orig[k+2])color++;
                if(q!=0)visible++;
                if(q<0)protectedCount++;
                if((p==0)!=(q==0))zero++;
                if((p<0)!=(q<0))neg++;
                if(p!=q){
                    owner++;if((p>0&&p<1)||(p>512&&p<1025))hair++;
                }
                if(p!=0&&q!=0&&reference[j]!=next[j]){depth++;maxZ=Mathf.Max(maxZ,Mathf.Abs(reference[j]-next[j]));}
            }
            Debug.Log("MRT INPUT "+copy[0].GetVector("_CBTint")+" "+copy[0].GetVector("_CBMmd")+" "+copy[0].GetTexture("_MainTex")+" ran="+copy[0].passCount);
            Debug.Log("MRT TEST "+key+" slots="+copy.Count+" pixels="+visible+" orig="+orig.Count(x=>x!=0)+" paired="+now.ToArray().Count(x=>x!=0)+" tag="+copy[0].GetVector("_ProbeOwner")+" cull="+copy[0].GetFloat("_CBRainCull"));
            log.WriteLine(FormattableString.Invariant($"{key},{copy.Count},{visible},{protectedCount},{zero},{neg},{owner},{hair},{depth},{maxZ:G8},{alpha},{color}"));
            log.Flush();
        }finally{RenderTexture.active=old;Object.DestroyImmediate(read);Object.DestroyImmediate(tags);}
    }
    public void Dispose(){
        // Candidates own the borrowed material until the last A/B draw.
        RenderTexture.ReleaseTemporary(a);RenderTexture.ReleaseTemporary(b);RenderTexture.ReleaseTemporary(ids);
    }
}
