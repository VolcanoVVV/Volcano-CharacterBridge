using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using CharacterBridge;
using Object=UnityEngine.Object;

public static partial class RenderBudgetTests {
    // Fixed geometry without any character textures. This runs the compiled
    // seven-pass receiver from the packaged scene asset. Local powers enter
    // after selection/shoulder so a split lamp has exactly the same energy.
    public static void LightBench(){
        Require(Application.isBatchMode,"editor test only");
        string path=RenderProof.Start("LightBench");
        CheckChroma();
        var bank=AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-scene.bundle"));
        var shader=bank.LoadAllAssets<Shader>().Single(x=>x.name=="Hidden/CharacterBridge/SceneReceiver");
        var receiver=new Material(shader);
        Require(receiver.passCount==7&&receiver.FindPass("Relight")==0,"receiver");
        var solid=new Material(Shader.Find("Unlit/Color"));
        var camera=new GameObject("Plate").AddComponent<Camera>();
        var cb=new CommandBuffer {name="Check fixed-input material response"};
        var rt=RenderTexture.GetTemporary(512,512,24,RenderTextureFormat.ARGBHalf);
        var before=RenderTexture.active;
        var output=new Texture2D(512,512,TextureFormat.RGB24,false);
        var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
        var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cube.SetActive(false);sphere.SetActive(false);
        var flat=cube.GetComponent<MeshFilter>().sharedMesh;
        var ball=sphere.GetComponent<MeshFilter>().sharedMesh;
        var face=new Vector4(1,0,0,1);var skin=new Vector4(0,0,0,1);
        var grey=new Vector4(0,0,0,0);var hard=new Vector4(0,0,1,0);
        var parts=new[]{
            (flat,new Vector3(0,.32f,0),new Vector3(.52f,.54f,.1f),face,1f),
            (flat,new Vector3(0,-.08f,.02f),new Vector3(.2f,.26f,.1f),skin,.76f),
            (ball,new Vector3(-.32f,-.245f,0),new Vector3(.54f,.44f,.45f),skin,.94f),
            (ball,new Vector3(.32f,-.245f,0),new Vector3(.54f,.44f,.45f),skin,.94f),
            (flat,new Vector3(0,-.285f,0),new Vector3(.72f,.235f,.12f),grey,.5f),
            (flat,new Vector3(-.42f,-.625f,0),new Vector3(.31f,.16f,.12f),grey,.5f),
            (flat,new Vector3(0,-.625f,0),new Vector3(.31f,.16f,.12f),hard,.5f),
            (flat,new Vector3(.42f,-.625f,0),new Vector3(.31f,.16f,.12f),grey,0f)
        };
        using var results=new StreamWriter(Path.Combine(path,"readings.csv"));
        results.WriteLine("case,face,neck,shoulder,greyR,greyG,greyB,metalR,metalG,metalB,black");
        try {
            camera.enabled=false;camera.orthographic=true;camera.orthographicSize=.8f;
            camera.transform.position=new Vector3(0,0,-3);camera.transform.forward=Vector3.forward;
            camera.targetTexture=rt;camera.renderingPath=RenderingPath.Forward;
            camera.cullingMask=0;camera.allowHDR=true;camera.allowMSAA=false;
            camera.backgroundColor=Color.black;camera.clearFlags=CameraClearFlags.SolidColor;
            camera.AddCommandBuffer(CameraEvent.AfterForwardOpaque,cb);
            var overhead=new Vector3(0,1.32f,-.05f);var front=new Vector3(0,.32f,-1.05f);
            Color32[] Take(string name,Vector3 pos,Color col,int count=1,float f=0,float c=0,bool cone=false,bool day=false,float sheltered=0){
                cb.Clear();
                var p=new Vector4(pos.x,pos.y,pos.z,.0625f);
                var rgb=new Vector4(col.r,col.g,col.b,2.7f/Math.Max(1,count));
                var axis=cone?new Vector4(0,-1,0,0):new Vector4(0,0,1,-2);
                var delta=Portrait.DyeDelta(rgb);
                cb.SetGlobalVector("_CBSceneState",new Vector4(.72f,day?1:0,count,0));
                cb.SetGlobalVector("_CBDayShade",Portrait.DayShade(new Color(.067f,.076f,.092f),.075f,0,.72f,sheltered));
                cb.SetGlobalVector("_CBSceneSky",day?new Vector4(.62f,.61f,.6f,1):Vector4.zero);
                cb.SetGlobalVector("_CBSceneFloor",Vector4.zero);
                cb.SetGlobalVector("_CBSceneSun",Vector4.zero);
                cb.SetGlobalVector("_CBSceneAxis",new Vector4(0,1,0,day?1:0));
                cb.SetGlobalFloat("_CBSceneVisibility",0);
                cb.SetGlobalVector("_CBHeadPlane",new Vector4(0,0,-1,.95f));
                cb.SetGlobalVectorArray("_CBLampPos",new[]{p,p,p,p});
                cb.SetGlobalVectorArray("_CBLampAxis",new[]{axis,axis,axis,axis});
                cb.SetGlobalVectorArray("_CBLampRGB",new[]{rgb,rgb,rgb,rgb});
                cb.SetGlobalVectorArray("_CBLampDye",new[]{delta,delta,delta,delta});
                foreach(var (mesh,at,scale,region,level) in parts){
                    var mpb=new MaterialPropertyBlock();
                    mpb.SetColor("_Color",new Color(level,level,level));
                    var matrix=Matrix4x4.TRS(at,Quaternion.identity,scale);
                    cb.DrawMesh(mesh,matrix,solid,0,0,mpb);
                }
                foreach(var (mesh,at,scale,region,level) in parts){
                    cb.SetGlobalVector("_CBReceiver",region);
                    cb.SetGlobalVector("_CBLocalSurface",new Vector4(0,region.x*.72f*f,0,region.z>0?0:c));
                    cb.DrawMesh(mesh,Matrix4x4.TRS(at,Quaternion.identity,scale),receiver,0,0);
                }
                cb.SetGlobalVector("_CBLocalSurface",Vector4.zero);
                cb.SetGlobalVector("_CBReceiver",Vector4.zero);
                cb.SetGlobalVector("_CBSceneState",Vector4.zero);
                cb.SetGlobalVector("_CBHeadPlane",Vector4.zero);
                cb.SetGlobalVector("_CBDayShade",Vector4.zero);
                camera.Render();RenderTexture.active=rt;
                output.ReadPixels(new Rect(0,0,512,512),0,0);
                var pixels=output.GetPixels32();
                File.WriteAllBytes(Path.Combine(path,name+".png"),output.EncodeToPNG());
                var greySample=pixels[56*512+122];var metal=pixels[56*512+256];
                results.WriteLine($"{name},{pixels[358*512+256].r},{pixels[230*512+256].r},{pixels[222*512+152].r},{greySample.r},{greySample.g},{greySample.b},{metal.r},{metal.g},{metal.b},{pixels[56*512+390].r}");
                Require(pixels[56*512+390].r==0&&pixels[56*512+390].g==0&&pixels[56*512+390].b==0,"painted black "+name);
                return pixels;
            }
            void Same(Color32[] x,Color32[] y,string why){
                Require(x.SequenceEqual(y),why);
            }
            var off=Take("Off",front,Color.white,0);
            Require(off.All(x=>x.r+x.g+x.b==0),"black floor");
            var t0=Take("Top",overhead,Color.white);
            var t1=Take("Top075",overhead,Color.white,f:.75f);
            var t2=Take("Top150",overhead,Color.white,f:1.5f);
            var t3=Take("Top220",overhead,Color.white,f:2.2f);
            int mid=358*512+256;
            Require(t0[mid].r>0&&t0[mid].r<t1[mid].r&&t1[mid].r<t2[mid].r&&t2[mid].r<t3[mid].r,"damped face response");
            Require(t0.Take(256*512).SequenceEqual(t3.Take(256*512)),"outside mask");
            var white=Take("Front",front,Color.white);
            Same(white,Take("FrontF",front,Color.white,f:2.2f,c:.15f),"front changed");
            Same(t0,Take("TwoHalf",overhead,Color.white,2),"split energy");
            Same(t3,Take("SplitTop",overhead,Color.white,2,f:2.2f),"split face energy");
            Same(t3,Take("QuarterTop",overhead,Color.white,4,f:2.2f),"four point energy");
            Same(Take("RedTop",overhead,Color.red,f:2.2f,c:.15f),
                Take("RedTopSplit",overhead,Color.red,2,f:2.2f,c:.15f),"split colour and face");
            Same(Take("TopClip",overhead,Color.white,cone:true),Take("ClipGuard",overhead,Color.white,f:2.2f,cone:true),"clipped");
            Same(Take("Day",overhead,Color.white,day:true),Take("DayF",overhead,Color.white,f:2.2f,day:true),"day");
            Same(off,Take("Outside",new Vector3(0,.3f,-7),Color.red,f:2.2f,c:.15f),"range cutoff");
            foreach(var pair in new[]{("Red",Color.red),("Green",Color.green),("Blue",Color.blue),("Amber",new Color(1,.58f,.28f))}){
                var baseline=Take(pair.Item1,front,pair.Item2);
                var dyed=Take(pair.Item1+"C",front,pair.Item2,c:.15f);
                var mix=Take(pair.Item1+"Split",front,pair.Item2,2,c:.15f);
                Same(dyed,mix,"split colour "+pair.Item1);
                int card=56*512+122;
                Require(!baseline[card].Equals(dyed[card]),"colour protection "+pair.Item1);
                Require(baseline[card+134].Equals(dyed[card+134]),"excluded card "+pair.Item1);
            }
            // Same seven passes and neutral cards, with no role-specific grade.
            var half=Take("Diffuse50",front,Color.white,0,sheltered:.5f);
            var sky=Take("Diffuse75",front,Color.white,0,sheltered:.75f);
            int greyCard=56*512+122;
            Require(half[greyCard].r>0&&sky[greyCard].r>half[greyCard].r&&sky[greyCard].b>sky[greyCard].r,
                    "bounded sky chroma and strength");
            Same(sky,Take("DiffuseRange",new Vector3(0,.3f,-7),Color.red,c:.15f,sheltered:.75f),"sheltered range cutoff");
            var spot=Take("DiffuseSpot",front,Color.red,cone:true,sheltered:.75f);
            Require(spot.Skip(370*512).SequenceEqual(sky.Skip(370*512))&&spot[greyCard].r>sky[greyCard].r,
                    "spot modifies the lit side only");
            Require(spot[greyCard].g==sky[greyCard].g&&spot[greyCard].b==sky[greyCard].b,"red channel only");
            var paint=Take("DiffuseRed",front,Color.red,c:.15f,sheltered:.75f);
            Same(paint,Take("DiffuseSplit",front,Color.red,2,c:.15f,sheltered:.75f),"split red lamp in shade");
            Same(off,Take("Exit",front,Color.white,0),"state restore");
            Debug.Log("LIGHT BENCH PASS");
        } finally {
            camera.RemoveCommandBuffer(CameraEvent.AfterForwardOpaque,cb);
            camera.targetTexture=null;RenderTexture.active=before;
            cb.Release();RenderTexture.ReleaseTemporary(rt);
            foreach(var o in new Object[]{camera.gameObject,receiver,solid,output,cube,sphere})Object.DestroyImmediate(o);
            bank.Unload(true);
        }
    }

    static void CheckChroma(){
        int tested=0;
        for(int i=0;i<=16;i++)for(int j=0;j<=16;j++)for(int k=0;k<=16;k++){
            var a=new Color(i/16f,j/16f,k/16f);
            var delta=Portrait.DyeDelta(a);
            float y=Portrait.WorkingY(a);
            Require(Math.Abs(Portrait.WorkingY(delta))<2e-6f&&delta.w>=0&&delta.w<=1,"dye energy");
            if(i==j&&j==k)Require(delta==Vector4.zero,"neutral");
            foreach(float tint in new[]{0,.25f,.5f}){
                var b=Portrait.CoolSky(a,tint,out float applied);
                Require(applied>=0&&applied<=tint&&Math.Abs(Portrait.WorkingY(b)-y)<2e-6f,"sky energy");
                for(int c=0;c<3;c++)Require(b[c]>=0&&b[c]<=1&&float.IsFinite(b[c]),"sky bounds");
                if(y==0||tint==0)Require(a==b,"sky darkness");
                tested++;
            }
        }
        Require(Portrait.DyeDelta(new Vector4(float.NaN,0f,1f,1f))==Vector4.zero,"bad emitter");
        Debug.Log($"LIGHT VALUES PASS {tested} sky cases");
    }
}
