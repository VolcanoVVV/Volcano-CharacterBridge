using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CharacterBridge
{
// An isolated portrait using the same deferred target and compositing contract
// as menu player models. Never reparent a player or mutate a gameplay camera.
internal sealed class ExpressionCamera : IDisposable
{
    GameObject model;
    SkinnedMeshRenderer skin, lastSource;
    Camera camera;
    RenderTexture target;
    Transform head,left,right;
    Vector3 bindForward,bindUp;
    readonly List<(Transform src,Transform dst,Quaternion rest)> pose=new();
    Portrait portrait;
    PmxPlayer performance;
    NativeFace native;
    internal RenderTexture Target=>target;
    internal Camera Lens=>camera;
    internal Vector2 EyeCenter { get; private set; }
    internal float EyeSpan { get; private set; }
    internal bool Following=>lastSource && pose.Count>0;
    internal Portrait Effect=>portrait;
    internal float ViewAngle { get; set; }=25;
    internal float HeadTilt { get; set; }

    internal void Create(Profile profile,GameObject prefab,Shader shader,uint crc)
    {
        model=Object.Instantiate(prefab);
        model.name="CB Expression Model";
        model.hideFlags=HideFlags.HideAndDontSave;
        model.transform.SetPositionAndRotation(new Vector3(0,-400,0),Quaternion.identity);
        skin=model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        skin.gameObject.layer=31;
        skin.enabled=false;
        model.SetActive(true);
        skin.updateWhenOffscreen=true;
        skin.forceRenderingOff=false;
        var gaze=profile.art.role?.gaze;
        var bones=skin.bones;
        for(int i=0;i<bones.Length;i++)
        {
            var bone=bones[i];
            if (!bone) continue;
            string name=bone.name;
            if (name==gaze?.head || name=="head" || name=="Base HumanHead")
            {
                head=bone;
                var bind=skin.sharedMesh.bindposes[i];
                bindForward=bind.MultiplyVector(Vector3.forward).normalized;
                bindUp=bind.MultiplyVector(Vector3.up).normalized;
            }
            if (name==gaze?.left || name is "L_eye" or "eye_l" or "LeftEye" or "Eye.L") left=bone;
            if (name==gaze?.right || name is "R_eye" or "eye_r" or "RightEye" or "Eye.R") right=bone;
        }
        portrait=new Portrait(profile,shader);
        portrait.SetCompositeContract(crc);
        portrait.Track(skin,null);
        portrait.SetPreview(skin,true);
        portrait.Configure(profile.art.gain,1);
        portrait.SetShadows(.31f,.56f);
        native=new NativeFace(skin);
        if (profile.art.role?.performance is { } pmx) performance=new PmxPlayer(pmx,skin,portrait);
        camera=new GameObject("CB Expression Lens").AddComponent<Camera>();
        camera.gameObject.hideFlags=HideFlags.HideAndDontSave;
        camera.enabled=false;
        camera.allowHDR=true;
        camera.allowMSAA=false;
        camera.cullingMask=1<<31;
        camera.useOcclusionCulling=false;
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.105f,.155f,.21f,1);
        camera.renderingPath=RenderingPath.DeferredShading;
        camera.fieldOfView=25;
        camera.nearClipPlane=.025f;
        camera.farClipPlane=5;
        target=new RenderTexture(480,640,24,RenderTextureFormat.ARGBHalf);
        if (!target.Create()) throw new InvalidOperationException("Portrait texture");
        camera.targetTexture=target;
    }

    // Copy rotations only from the same role. No writes to gameplay bones,
    // no dependency on a first-person mesh containing a face.
    void Follow(SkinnedMeshRenderer source)
    {
        if (source!=lastSource || (!source && pose.Count!=0))
        {
            foreach (var p in pose) if (p.dst) p.dst.localRotation=p.rest;
            pose.Clear();
            lastSource=source;
            if (source)
            {
                var from=source.bones;
                var to=skin.bones;
                if (from.Length!=to.Length) return;
                for(int i=0;i<to.Length;i++)
                    if (to[i] && from[i] && to[i].name==from[i].name &&
                        (!head || to[i]==head || head.IsChildOf(to[i]) || to[i].IsChildOf(head)))
                        pose.Add((from[i],to[i],to[i].localRotation));
            }
        }
        foreach(var p in pose) if (p.src) p.dst.localRotation=p.src.localRotation;
    }

    internal void Render(FacePose face,SkinnedMeshRenderer source,float dt,float yaw,float pitch,float zoom)
    {
        native.Clear();
        performance?.Restore();
        Follow(source);
        if (performance!=null) { performance.Face=face; performance.Step(dt); }
        native.Apply(face,1);
        face?.Paint(portrait,skin,1);
        var up=head?head.TransformDirection(bindUp):Vector3.up;
        var front=head?head.TransformDirection(bindForward):Vector3.forward;
        bool eyes=left && right;
        float span=eyes?Vector3.Distance(left.position,right.position):.075f;
        if (span<.025f || span>.16f) { span=.075f; eyes=false; }
        var center=eyes?(left.position+right.position)*.5f-up*span*.23f:
            head?head.position+up*.055f:skin.transform.TransformPoint(skin.sharedMesh.bounds.center+Vector3.up*skin.sharedMesh.bounds.extents.y*.84f);
        camera.fieldOfView=ViewAngle;
        float distance=13f*Mathf.Tan(12.5f*Mathf.Deg2Rad)/Mathf.Tan(.5f*ViewAngle*Mathf.Deg2Rad);
        var orbit=Quaternion.LookRotation(front,up)*Quaternion.Euler(pitch+HeadTilt,yaw,0);
        camera.transform.SetPositionAndRotation(center+orbit*Vector3.forward*(span*distance/zoom),orbit*Quaternion.Euler(0,180,0));
        var eye=camera.WorldToViewportPoint(center+up*span*.23f);
        EyeCenter=new Vector2(eye.x,1-eye.y);
        EyeSpan=Mathf.Abs(camera.WorldToViewportPoint(center+camera.transform.right*span).x-.5f);
        // Eye joints are behind the cornea. Leave room for the surface offset.
        EyeCenter+=new Vector2(0,EyeSpan*.05f);
        EyeSpan*=1.30f;
        var previous=RenderTexture.active;
        try
        {
            if (!target.IsCreated() && !target.Create()) throw new InvalidOperationException("Lost portrait texture");
            skin.enabled=true;
            portrait.Tick();
            if (!portrait.PrepareOverview(camera)) throw new InvalidOperationException(portrait.Status);
            camera.Render();
        }
        finally { skin.enabled=false; RenderTexture.active=previous; }
    }

    public void Dispose()
    {
        if (camera) camera.targetTexture=null;
        try { performance?.Dispose(); }
        finally
        {
            try { portrait?.Dispose(); }
            finally
            {
                if (camera) Object.Destroy(camera.gameObject);
                if (target) { target.Release(); Object.Destroy(target); }
                if (model) Object.Destroy(model);
                pose.Clear();
            }
        }
    }
}
}
