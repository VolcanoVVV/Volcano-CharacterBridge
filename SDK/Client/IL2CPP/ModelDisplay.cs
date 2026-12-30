using System;
using UnityEngine;
using EFT;

namespace CharacterBridge;

internal sealed partial class OverviewRuntime
{
    internal sealed partial class Role
    {
        internal bool Loaded=>settings!=null && !Unavailable;
        internal bool Unavailable=>failed || failure!=null;
        internal void CompleteLoad()
        {
            if(Loaded || Unavailable || request==null)return;
            try{Bind();}
            catch(Exception e){failure=e;throw;}
        }
        internal Display CreateDisplay(Host host)
        {
            host.Phase="读取参考骨架";
            var basis=owner.Reference();
            host.Phase="匹配驱动骨骼";
            var body=host.Merchant?null:BodyDrivers(host,profile);
            var bindings=HostSkeleton.Map(profile,host.Root,basis,host.Skins,body);
            if(body!=null)owner.log($"CB models body {host.Identity} native={body.Count} mapped={bindings.Count} boss={host.Boss}");
            host.Phase="建立展示骨架";
            var rig=new Rig(profile,assets.Prefab,host.Skins,settings.Size,bindings);
            Display next=null;
            try
            {
                host.Phase="准备角色渲染";
                next=new Display(rig,host,owner.log);
                rig.SetPreview(host.Merchant);
                rig.Skin.enabled=false;
                rig.Skin.updateWhenOffscreen=true;
                rig.Model.SetActive(true);
                var fx=next.Effect=new Portrait(profile,shader);
                fx.SetCompositeContract(file.Crc);
                fx.Track(rig.Skin,null);
                fx.SetPreview(rig.Skin,host.Merchant);
                owner.rendering.Style.Apply(fx);
                settings.Apply(fx);
                host.Phase="初始化动作";
                var motion=next.Motion=new OverviewMotion(rig,bundle,assets,host.Root.GetInstanceID());
                motion.Attach(fx);
                if(!host.Merchant)next.Hands=owner.rendering.Workshop?.FitAI(rig,host.Player);
                motion.PlayerOwner=next.Actor;
                motion.TerrainMask=owner.rendering.TerrainFeet?owner.terrainMask:0;
                if(host.Merchant)
                {
                    var animator=host.TraderActor._reader._animator;
                    var previous=animator.cullingMode;
                    next.Animation=new PreviewAnimator();
                    next.Animation.Bind(animator);
                    owner.log($"CB trader animator {host.Identity} culling={previous}->{animator.cullingMode}");
                    try
                    {
                        var contacts=new Rig.TraderContacts(rig,bindings["Base HumanPelvis"].Item1);
                        if(contacts.Ready)next.Props=contacts;
                        owner.log($"CB trader props {host.Identity} surfaces={contacts.Count} palms={rig.SupportsHands}");
                    }
                    catch(Exception e){owner.log("CB trader props unavailable: "+e);}
                    try
                    {
                        var source=TraderFace.Locate(host.Skins);
                        var face=next.Face=new TraderFace(source,rig,bindings["Base HumanHead"].Item1);
                        try{BindSpeech(host.TraderActor,source,face,owner.log);}
                        catch(Exception e){owner.log("CB trader using named channels: "+e.Message);}
                        owner.log($"CB trader face {host.Identity} head={face.Head} blink={face.Blink} gaze={face.Look} speech={face.Speech} phonemes={face.Phonemes} audio={face.Dialogue!=null}");
                    }
                    catch(Exception e){next.Face=null;owner.log("CB trader face unavailable: "+e);}
                }
                return next;
            }
            catch { if(next==null)rig.Dispose();else next.Dispose(); throw; }
        }
        static void BindSpeech(NPCObject actor,SkinnedMeshRenderer source,TraderFace face,Action<string> log)
        {
            var player=actor._reader._lipSyncPlayer;
            if(!player)return;
            if(!face.Phonemes && player._player && player._player.audioSource)
                face.Dialogue=new TraderVoice(player._player,log).Read;
            if(!source)return;
            var binding=player._blendShape;
            if(!binding || binding.skinnedMeshRenderer!=source)return;
            var channels=binding.blendShapes;
            if(channels==null)return;
            int count=Math.Min(128,channels.Count);
            for(int i=0;i<count;i++)
            {
                var channel=channels[i];
                if(channel!=null)face.BindChannel(channel.phoneme,channel.index);
            }
            if(face.Phonemes)face.Dialogue=null;
        }
        internal void SyncDisplay(Display display)
        {
            settings.Sync(display.Effect);
            if(owner.styleDirty)owner.rendering.Style.Apply(display.Effect);
            settings.ApplyMotion(display.Motion);
            display.Step();
        }
    }

    internal sealed class Display : IDisposable
    {
        readonly Rig rig;
        readonly Host host;
        readonly HostVisibility visibility;
        Camera attempted;
        internal string DrawStatus
        {
            get
            {
                string reason=visibility.Status??Effect.Status;
                if(!attempted || !rig.Anchor)return reason;
                float distance=Vector3.Distance(attempted.transform.position,rig.Anchor.position);
                return $"{reason} camera={attempted.name} distance={distance:F1}m bodyReady={visibility.Status==null} mask={attempted.cullingMask:X8}";
            }
        }
        AIEquipment gear;
        internal PreviewStage.IEquipment Hands;
        bool pendingPose;
        bool gearFailed;
        internal Portrait Effect;
        internal OverviewMotion Motion;
        internal PreviewAnimator Animation;
        internal TraderFace Face;
        internal Rig.TraderContacts Props;
        readonly Action<string> log;
        float faceDelta;
        bool sampleFace;
        internal Display(Rig rig,Host host,Action<string> log)
        {
            this.rig=rig;
            this.host=host;
            this.log=log;
            visibility=new HostVisibility(host.Skins,rig.Skin,host.Merchant,host.Torso);
        }
        internal Player Actor(SkinnedMeshRenderer _)=>host.Player;
        internal void Step()
        {
            if(!rig.Valid() || !visibility.Intact())throw new InvalidOperationException("Actor skeleton changed");
            float dt=CharacterDetail.PresentationDelta(host.Merchant,host.Merchant?Time.unscaledDeltaTime:Time.deltaTime);
            if(Face!=null)
            {
                try{Face.Restore();}
                catch(Exception e){Face=null;log("CB trader face restore: "+e);}
            }
            sampleFace=Face!=null;
            faceDelta=dt;
            Motion.NativeBlink=Face?.Blink==true;
            if(Face?.Look==true)Motion.EyeMotion=0;
            Effect.Tick();
            Motion.Restore();
            pendingPose=true;
        }
        void SamplePose()
        {
            if(!pendingPose)return;
            pendingPose=false;
            Motion.PrepareDetail(faceDelta);
            if(Hands!=null)Hands.Pose(faceDelta);
            else rig.UpdatePose();
            Motion.Tick(faceDelta);
            if(Props!=null)
            {
                try
                {
                    int before=Props.Seen;
                    int moved=Props.Motion;
                    Props.Apply();
                    if(moved!=Props.Motion)log($"CB trader gestures {host.Identity} native={Props.Motion&3} display={Props.Motion>>2}");
                    if(before!=Props.Seen)log($"CB trader contact {host.Identity} hands={Props.Active} leftMm={Props.LeftError*1000:F1} rightMm={Props.RightError*1000:F1}");
                }
                catch(Exception e){Props=null;log("CB trader props disabled: "+e);}
            }
        }
        internal void Skip(Camera camera)
        {
            if(Effect.HasCapture(camera))Effect.Detach(camera);
        }
        internal bool Before(Camera camera,Portrait.Vision vision,bool showAIEquipment,bool light)
        {
            if(!host.Reported && host.CheckRenderAt!=0)attempted=camera;
            if(!visibility.Ready(camera.cullingMask))
            {
                Skip(camera);
                return false;
            }
            bool accepted=false;
            try
            {
                // The body's procedural animation can still change after LateUpdate.
                // Sample once for the first eligible camera and reuse for optics.
                SamplePose();
                if(!host.Merchant)Effect.SetPerformanceLight(rig.Skin,light);
                bool ok=host.Merchant && camera.targetTexture
                    ?Effect.PrepareOverview(camera)
                    :Effect.PreparePlayer(camera,null,host.Merchant?Portrait.Vision.Visible:vision);
                if(!ok)return false;
                if(sampleFace)
                {
                    sampleFace=false;
                    try
                    {
                        var seen=Face.Observed;
                        Face.Apply(faceDelta);
                        if(Face.Observed!=seen)log($"CB trader signals {host.Identity} observed={Face.Observed}");
                    }
                    catch(Exception e)
                    {
                        try{Face.Restore();}catch(Exception cleanup){log("CB trader face cleanup: "+cleanup.Message);}
                        Face=null;
                        log("CB trader face disabled: "+e);
                    }
                }
                Hands?.Before(camera);
                visibility.Commit();
                if(!host.Merchant && !showAIEquipment && !gearFailed)
                {
                    try
                    {
                        gear??=new AIEquipment();
                        gear.Hide(camera,host.Body,rig.Anchor);
                    }
                    catch(Exception ex)
                    {
                        gearFailed=true;
                        gear?.Restore();
                        log("CB models keeping AI equipment: "+ex);
                    }
                }
                attempted=null;
                accepted=true;
                return true;
            }
            finally {if(!accepted)Restore();}
        }
        internal void Restore()
        {
            try{try{Hands?.Restore();}finally{gear?.Restore();}}
            finally{visibility.Restore();}
        }
        public void Dispose()
        {
            try{try{Restore();}finally{Animation?.Dispose();}}
            finally
            {
                try
                {
                    if(rig.Model && rig.Skin)Motion?.Dispose();
                    else Motion?.ReleaseDestroyedDisplay();
                }
                finally{try{Hands?.Dispose();}finally{try{Effect?.Dispose();}finally{rig.Dispose();}}}
            }
        }
    }
}
