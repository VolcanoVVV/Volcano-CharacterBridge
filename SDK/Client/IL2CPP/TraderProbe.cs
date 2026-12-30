using System;
using System.Reflection;
using EFT;
using EFT.UI;
using EFT.Dialogs;
using Comfort.Common;
using Narration=EFT.TarkovApplication.NarrateController;
using Trader=EFT.Profile.ETraderType;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using Control = EFT.UI.TraderDialogScreen.TraderDialogScreenController;

namespace CharacterBridge;

// Observe only the current visit. Never writes to the NPC, scene, player or camera.
internal sealed class TraderProbe(Action<string> report) : IDisposable
{
    static TraderProbe active;
    readonly ClientPatches hooks = new(report);
    TraderDialogScreen screen;
    Control controller;
    TraderDialogWindow window;
    ClientDialogController dialog;
    string windowId;
    readonly TraderVisit visit=new();
    string currentId;
    internal bool Finishing(string id)=>visit.Finishing(id,Environment.TickCount64);
    internal string Expected=>ActiveView?Id:visit.Pending(Environment.TickCount64);
    void Prepare(Narration owner,Trader type)
    {
        try
        {
            End("new visit");
            narrator=owner;
            speaking=null;
            narrated=type;
            visit.Enter();
            if(type!=Trader.None && EFT.Profile.TraderInfo.TraderTypeToId.TryGetValue(type,out var key))
            {
                currentId=key.ToString();
                visit.Open(currentId,Environment.TickCount64);
                report("CB trader opening "+type);
            }
        }
        catch(Exception e){report("CB trader preload unavailable: "+e.Message);}
    }
    Narration narrator;
    NPCObject speaking;
    Trader narrated;
    bool ActiveView=>screen ? screen.gameObject.activeInHierarchy && controller!=null :
        window && window.gameObject.activeInHierarchy && dialog!=null;
    string Id=>screen?controller.TraderId:windowId;
    NPCObject AssignedActor=>screen ? controller.AnimationController?.Animator ?? screen._animationController?.Animator :
        dialog?._animationController?.Animator;

    static bool Narrative=>Singleton<GameWorld>.Instance?.TryCast<NarrateGameWorld>()!=null;
    NPCObject Lookup(string id,out string source)
    {
        var actor=AssignedActor;
        source=actor?"assigned":"none";
        if(actor || id?.Length!=24 || !EFT.Profile.TraderInfo.TraderIdToType.TryGetValue(new MongoID(id),out var type)
            || type==Trader.None)return actor;
        if(narrator!=null && narrated==type && speaking && speaking.NPC==type && Narrative)
        { source="narration";return speaking; }
        if(NPCObject._npcs!=null && NPCObject._npcs.TryGetValue(type,out var registered) && registered && registered.NPC==type)
        { source="registry";return registered; }
        return null;
    }
    int remaining;
    long next;
    string last;
    bool failed;

    bool sampling;
    string visitStatus;
    internal string VisitStatus=>visitStatus;
    internal bool Assigned(out NPCObject actor,out string id)
    {
        actor=null; id=null;
        id=Expected;
        if(id==null || ((controller?.RaidInteractiveDialog==true || Singleton<GameWorld>.Instance) && !Narrative))return false;
        if(id?.Length!=24){visitStatus="商人访问缺少有效 ID，保留原生";return false;}
        actor=Lookup(id,out _);
        if(!actor || !actor.gameObject.activeInHierarchy || !actor._reader?._animator)
        {
            const string missing="当前访问尚未找到活动的 3D 商人或动画器";
            if(visitStatus!=missing)report("CB models waiting for active trader actor/animator");
            visitStatus=missing;
            return false;
        }
        visitStatus=null;
        return true;
    }

    internal void Tick(bool enabled,bool replacing=false)
    {
        sampling=enabled;
        if (!enabled && !replacing) { if (active==this) Dispose(); failed=false; return; }
        if (failed) { if (active==this) Dispose(); return; }
        try
        {
            if (active==null)
            {
                hooks.Enable(new Visit());
                hooks.Enable(new Exit());
                hooks.Enable(new Dialog());
                hooks.Enable(new Narrate());
                try { hooks.Enable(new Opening()); }
                catch(Exception e){ report("CB trader early hook unavailable: "+e.Message); }
                hooks.Enable(new HideNarration());
                active=this;
                report("CB trader probe ready");
            }
            if (active!=this || (screen is null && window is null)) return;
            if (!ActiveView) { End("inactive"); return; }
            if (sampling && remaining>0 && Environment.TickCount64>=next) Sample();
        }
        catch (Exception e) { Stop(e); }
    }

    void Stop(Exception e)
    {
        failed=true;
        report("CB trader probe stopped: "+e.Message);
        Dispose();
    }

    void Begin(TraderDialogScreen view, Control input)
    {
        try
        {
            End("replaced");
            screen=view;
            controller=input;
            currentId=input.TraderId;
            visit.Open(currentId,Environment.TickCount64);
            remaining=8;
            next=Environment.TickCount64;
            report("CB trader visit begin raidDialog="+input.RaidInteractiveDialog);
        }
        catch (Exception e) { failed=true; report("CB trader begin failed: "+e.Message); }
    }

    void BeginWindow(TraderDialogWindow view,ClientDialogController input,MongoID id)
    {
        try
        {
            if(!view || view.TryCast<EventDialogWindow>()!=null || input==null)return;
            if(screen && screen._dialogWindow==view && controller?.TraderId==id.ToString())return;
            End("window replaced");
            window=view;
            dialog=input;
            currentId=windowId=id.ToString();
            visit.Open(currentId,Environment.TickCount64);
            remaining=8;
            next=Environment.TickCount64;
            report("CB trader visit begin window");
        }
        catch(Exception e){Stop(e);}
    }

    void Sample()
    {
        remaining--;
        next=Environment.TickCount64+400;
        var actor=Lookup(Id,out var source);
        var state="source="+source;
        if (actor)
        {
            var animator=actor._reader?._animator;
            var root=actor.transform;
            int count=0, visible=0, linked=0, sibling=0;
            foreach (var mesh in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!mesh || !mesh.sharedMesh) continue;
                count++;
                if (mesh.enabled && mesh.gameObject.activeInHierarchy && !mesh.forceRenderingOff) visible++;
                if (animator && mesh.rootBone && mesh.rootBone.IsChildOf(animator.transform)) linked++;
            }
            if (animator && animator.transform.parent)
                foreach (var mesh in animator.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (mesh && mesh.rootBone && !mesh.transform.IsChildOf(root) &&
                        mesh.rootBone.IsChildOf(animator.transform)) sibling++;
            state+=$" npc={actor.NPC} animator={animator!=null} skins={count} enabled={visible} bound={linked} outside={sibling}";
        }
        if (state!=last) report("CB trader visit "+state);
        last=state;
        if (remaining==0) report("CB trader visit sample complete");
    }

    void End(string why)
    {
        if (screen is not null || window is not null) report("CB trader visit end "+why);
        visit.Exit(currentId,Environment.TickCount64);
        currentId=null;
        window=null;
        dialog=null;
        windowId=null;
        visitStatus=null;
        screen=null;
        controller=null;
        remaining=0;
        last=null;
    }

    public void Dispose()
    {
        if (active==this) active=null;
        End("released");
        visit.Enter();
        speaking=null;
        narrator=null;
        hooks.Dispose();
    }

    [IgnoreAutoPatch]
    sealed class Visit : ModulePatch
    {
        protected override MethodBase GetTargetMethod()=>AccessTools.DeclaredMethod(typeof(TraderDialogScreen),"Show",[typeof(Control)]);
        [PatchPostfix]
        static void Postfix(TraderDialogScreen __instance,Control __0)=>active?.Begin(__instance,__0);
    }

    [IgnoreAutoPatch]
    sealed class Dialog : ModulePatch
    {
        protected override MethodBase GetTargetMethod()=>AccessTools.DeclaredMethod(typeof(TraderDialogWindow),"Show",
            [typeof(ClientDialogController),typeof(MongoID),typeof(Il2CppSystem.Collections.Generic.Dictionary<MongoID,EFT.Profile.TraderInfo>),typeof(bool)]);
        [PatchPostfix]
        static void Postfix(TraderDialogWindow __instance,ClientDialogController __0,MongoID __1)=>
            active?.BeginWindow(__instance,__0,__1);
    }

    [IgnoreAutoPatch]
    sealed class Opening : ModulePatch
    {
        protected override MethodBase GetTargetMethod()=>AccessTools.DeclaredMethod(typeof(Narration),"Show",
            [typeof(Trader),typeof(Il2CppSystem.Nullable<MongoID>)]);
        [PatchPrefix]
        static void Prefix(Narration __instance,Trader __0)=>active?.Prepare(__instance,__0);
    }

    [IgnoreAutoPatch]
    sealed class Narrate : ModulePatch
    {
        protected override MethodBase GetTargetMethod()=>AccessTools.DeclaredMethod(typeof(Narration),"ShowDialogScreen",
            [typeof(Trader),typeof(NPCObject),typeof(Il2CppSystem.Nullable<MongoID>)]);
        [PatchPrefix]
        static void Prefix(Narration __instance,Trader __0,NPCObject __1)
        {
            if(active==null)return;
            if(active.currentId==null || active.narrated!=__0)active.Prepare(__instance,__0);
            active.narrator=__instance;
            active.narrated=__0;
            active.speaking=__1;
        }
    }

    [IgnoreAutoPatch]
    sealed class HideNarration : ModulePatch
    {
        protected override MethodBase GetTargetMethod()=>AccessTools.DeclaredMethod(typeof(Narration),"Hide",[typeof(bool)]);
        [PatchPrefix]
        static void Prefix(Narration __instance)
        {
            if(active?.narrator?.Pointer!=__instance.Pointer)return;
            active.narrator=null;
            active.speaking=null;
            active.End("narration hidden");
        }
    }

    [IgnoreAutoPatch]
    sealed class Exit : ModulePatch
    {
        protected override MethodBase GetTargetMethod()=>AccessTools.DeclaredMethod(typeof(TraderDialogScreen),"Close",Type.EmptyTypes);
        [PatchPrefix]
        static void Prefix(TraderDialogScreen __instance)
        {
            if (active?.screen?.Pointer==__instance.Pointer ||
                (active?.window is not null && active.window==__instance._dialogWindow))active.End("close");
        }
    }
}
