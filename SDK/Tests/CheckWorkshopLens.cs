using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using Object=UnityEngine.Object;

// Standalone Unity 6 fixture. Compile in the isolated SDK Runtime assembly
// alongside Client/IL2CPP/ExpressionCamera.cs. Use an installed role bundle.
public static class CheckWorkshopLens
{
    public static void Run()
    {
        string output=Environment.GetEnvironmentVariable("CB_OUT");
        string name=Environment.GetEnvironmentVariable("CB_TEST_ROLE") ?? "Perlica";
        string key=CharacterAsset.Key(name);
        string game=Environment.GetEnvironmentVariable("CB_GAME");
        var bundle=AssetBundle.LoadFromFile(Path.Combine(game,"SPT_Runtime/user/mods/CharacterBridge.Server/Roles",name,"bundles",key));
        var shared=AssetBundle.LoadFromFile(Path.Combine(Environment.GetEnvironmentVariable("CB_RES"),"characterbridge-render.bundle"));
        var p=CharacterAsset.Read(bundle,key);
        var prefab=bundle.LoadAllAssets<GameObject>().Single();
        var skin=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var shader=CharacterAsset.ResolveRenderer(p,bundle,shared,skin);
        var face=new FacePose(skin.sharedMesh,p.art.role.performance);
        var sun=new GameObject("Test sun").AddComponent<Light>();
        sun.type=LightType.Directional;
        RenderSettings.sun=sun;
        sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.45f,-.7f,-.5f));
        var source=Object.Instantiate(prefab).GetComponentInChildren<SkinnedMeshRenderer>(true);
        var pose=source.bones.Select(b=>b.localRotation).ToArray();
        var tex=new Texture2D(480,640,TextureFormat.RGB24,false);
        var camera=new ExpressionCamera();
        camera.Create(p,prefab,shader,0);
        Color32[] Frame(string label, float yaw, bool follow=false)
        {
            var saved=RenderTexture.active;
            camera.Render(face,follow?source:null,.15f,yaw,0,1);
            if(RenderTexture.active!=saved || camera.Lens.enabled || camera.Following!=follow) throw new Exception("camera state");
            RenderTexture.active=camera.Target;
            tex.ReadPixels(new Rect(0,0,480,640),0,0,false);
            tex.Apply();
            RenderTexture.active=saved;
            File.WriteAllBytes(Path.Combine(output,label+".png"),tex.EncodeToPNG());
            var pixels=tex.GetPixels32();
            if(pixels.Count(v=>v.r+v.g+v.b>195)<5000) throw new Exception("blank "+label);
            return pixels;
        }
        int Diff(Color32[] a,Color32[] b)=>a.Where((v,i)=>Math.Abs(v.r-b[i].r)+Math.Abs(v.g-b[i].g)+Math.Abs(v.b-b[i].b)>12).Count();
        var neutral=Frame("front",0);
        var open=face.channels.First(c=>c.key=="open");
        open.value=1;
        int changed=Diff(neutral,Frame("jaw",0));
        if(changed<200) throw new Exception("jaw did not move");
        open.value=0;
        foreach(var yaw in new[]{90,180,270})
            if(Diff(neutral,Frame("angle"+yaw,yaw))<10000) throw new Exception("orbit "+yaw);
        int returned=Diff(neutral,Frame("return",360));
        if(returned>5000) throw new Exception("orbit drift "+returned);
        Frame("bound",0,true);
        if(source.bones.Where((b,i)=>Quaternion.Angle(b.localRotation,pose[i])>.1f).Any()) throw new Exception("source mutated");
        var raised=face.channels.Find(c=>c.key=="raiseL");
        if(raised!=null) { raised.value=1; Frame("leftBrow",0); }
        Debug.Log("LENS PASS "+name+" channels="+face.channels.Count+" jawDelta="+changed+" returnDelta="+returned+" eye="+camera.EyeCenter+" span="+camera.EyeSpan);
    }
}
