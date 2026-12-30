using System;
using System.Collections.Generic;
using System.IO;
using EFT;
using UnityEngine;
using Il2CppInterop.Runtime;
using Trader=EFT.Profile.ETraderType;

namespace CharacterBridge;

internal sealed partial class OverviewRuntime
{
    // One lease per concrete actor. No asynchronous continuation keeps a Player
    // alive: only current leases may consume a verified, completed role load.
    internal sealed class Host
    {
        internal Player Player;
        internal PlayerBody Body;
        internal NPCObject TraderActor;
        internal Transform Root,Torso;
        internal bool Boss;
        internal SkinnedMeshRenderer[] Skins;
        internal string Identity,Key,TraderId;
        internal int Generation;
        internal string Phase="确认宿主";
        internal bool Reported;
        internal long CheckRenderAt;
        internal Role Asset;
        internal Display Display;
        internal Camera Camera;
        internal bool Merchant=>TraderActor is not null;
        internal bool Alive(PlayerRoster players,TraderProbe probe)
        {
            if (!Root || !Root.gameObject.activeInHierarchy) return false;
            if (Merchant)
            {
                if(!TraderActor || !TraderActor.gameObject.activeInHierarchy)return false;
                // Dialogue teardown may clear the reader before the last visible frame.
                if(probe.Finishing(TraderId))return true;
                return probe.Assigned(out var actor,out var id) && actor==TraderActor && id==TraderId &&
                    actor._reader._animator.transform==Root;
            }
            return Player && Body && Player.PlayerBody==Body && players.Current(Body,Player,Generation) &&
                Player.IsAI && !Player.IsYourPlayer && Player.HealthController?.IsAlive==true &&
                Player.AIData?.BotOwner!=null && BotRoot(Player)==Root;
        }
    }

    readonly List<Host> assigned=new();
    readonly Dictionary<int,long> cooldown=new();
    readonly List<(PlayerRoster.Member member,float distance,bool boss)> nearby=new();
    Dictionary<string,Matrix4x4> reference;
    int ruleRevision=-1;
    long nextSelection;
    string plannedVisit,warmRole;
    readonly HashSet<string> warmAI=new(StringComparer.Ordinal);
    readonly Queue<string> preload=new();
    GameWorld warmedWorld;
    int warmRevision=-1,warmCatalog=-1;
    bool spawnPending;
    long retryRosterUntil,nextRoster;
    void QueueSpawn()
    {
        if(Rules?.HasAI!=true)return;
        spawnPending=true;
        retryRosterUntil=Environment.TickCount64+1500;
    }
    void CheckRoster()
    {
        long now=Environment.TickCount64;
        if(spawnPending || (now<retryRosterUntil && now>=nextRoster))
        {
            spawnPending=false;
            nextRoster=now+150;
            players.Changed(null);
            nextSelection=0;
        }
        players.Tick();
    }
    void WarmAI()
    {
        var world=players.World;
        if(warmedWorld!=world || warmRevision!=Rules.Revision || warmCatalog!=discovery.Revision || !world && warmAI.Count>0)
        {
            warmAI.Clear();preload.Clear();
            warmedWorld=world;
            warmRevision=Rules.Revision;
            warmCatalog=discovery.Revision;
            if(!world || !Rules.HasAI)return;
            void Plan(string key)
            {
                // Bound speculative memory use. Real spawns always get priority.
                if(warmAI.Count<6 && discovery.TryVerified(key,out _) && warmAI.Add(key))
                    preload.Enqueue(key);
            }
            foreach(var row in Rules.Current.Rules)
                if(row.Key.StartsWith("ai/eft/boss",StringComparison.OrdinalIgnoreCase))Plan(row.Value);
            foreach(var row in Rules.Current.Rules)
            {
                if(!row.Key.StartsWith("ai/",StringComparison.Ordinal))continue;
                Plan(row.Value);
                if(Rules.Current.Pools.TryGetValue(row.Key,out var pool))
                    foreach(var key in pool.Keys)Plan(key);
            }
        }
        if(!world || preload.Count==0)return;
        var model=preload.Dequeue();
        if(roles.ContainsKey(model) || !discovery.TryVerified(model,out var stamp) ||
            !RoleDiscovery.StillCurrent(model,stamp))return;
        roles.Add(model,new Role(this,model,null,stamp));
        log("CB models raid preload "+model);
    }

    ModelWorkshop Rules=>rendering.Workshop?.Assignments;
    internal bool NeedsModel(string key)
    {
        if(key==warmRole || warmAI.Contains(key))return true;
        foreach(var entry in assigned) if(entry.Key==key)return true;
        return false;
    }
    Dictionary<string,Matrix4x4> Reference()
    {
        if(reference!=null)return reference;
        const string path="Assets/Content/Characters/Character/Skeleton.fbx";
        AssetBundle bundle=null;
        bool owned=false;
        // The 5.0 interop facade returns a native array as an Il2Cpp
        // IEnumerable. Index the concrete array instead of dispatching the
        // interface's GetEnumerator on an incompatible managed wrapper.
        var loaded=AssetBundle.GetAllLoadedAssetBundles_Native();
        for(int index=0;loaded!=null && index<loaded.Length;index++)
        {
            var item=loaded[index];
            if(item && item.name.EndsWith("skeleton.bundle",StringComparison.OrdinalIgnoreCase) &&
                !item.isStreamedSceneAssetBundle && new RigAddresses(item.GetAllAssetNames()).Has(path))
            { bundle=item;break; }
        }
        if(!bundle)
        {
            bundle=AssetBundle.LoadFromFile(Path.Combine(Application.streamingAssetsPath,"Windows/assets/content/characters/character/skeleton.bundle"));
            owned=true;
        }
        if(!bundle)throw new IOException("EFT reference skeleton unavailable");
        try
        {
            var template=RigAssets.Load<GameObject>(bundle,path);
            return reference=HostSkeleton.Rest(template.transform);
        }
        finally { if(owned)bundle.Unload(true); }
    }
    void Drop(Host entry)
    {
        assigned.Remove(entry);
        log("CB models released "+entry.Identity);
        try { entry.Display?.Dispose(); }
        catch(Exception ex) { log("CB models release: "+ex.Message); }
        entry.Display=null;
        if(Rules!=null) Rules.Bound=CountBound();
    }
    int CountBound()
    {
        int count=0;
        foreach(var entry in assigned) if(entry.Display!=null)count++;
        return count;
    }
    void DropAsset(Role asset)
    {
        for(int i=assigned.Count-1;i>=0;i--)if(assigned[i].Asset==asset) Drop(assigned[i]);
    }
    void ClearModels()
    {
        while(assigned.Count>0)Drop(assigned[^1]);
        nextSelection=0;
        warmRole=plannedVisit=null;
        warmAI.Clear();preload.Clear();warmRevision=-1;warmedWorld=null;
        if(!players.InWorld || Rules?.HasAI!=true){spawnPending=false;retryRosterUntil=0;}
        cooldown.Clear();
        nearby.Clear();
        reference=null;
    }
    void Reject(Host host,Exception ex)
    {
        if(host.Root)cooldown[host.Root.GetInstanceID()]=Environment.TickCount64+15000;
        Rules.Status="保留原生  ·  "+host.Identity+"  ·  "+host.Phase+"  ·  "+ex.Message;
        log("CB models skip "+host.Identity+" -> "+host.Key+" phase="+host.Phase+" "+ex);
        Drop(host);
    }

    static bool AlreadyDressed(SkinnedMeshRenderer skin)
    {
        string name=skin.sharedMesh.name;
        int split=name.LastIndexOf('_');
        if(split<2 || split>30)return false;
        return name[split..] is "_head" or "_hands" or "_top" or "_bottom";
    }

    void Claim(Host candidate)
    {
        if(!candidate.Root || cooldown.GetValueOrDefault(candidate.Root.GetInstanceID())>Environment.TickCount64)return;
        if(!discovery.TryVerified(candidate.Key,out var stamp))
        { Rules.Status="未找到通过校验的角色包，保留原生"; return; }
        if(!roles.TryGetValue(candidate.Key,out var role))
        {
            if(!RoleDiscovery.StillCurrent(candidate.Key,stamp))return;
            roles.Add(candidate.Key,role=new Role(this,candidate.Key,null,stamp));
        }
        if(role.file!=stamp || role.Unavailable)return;
        candidate.Asset=role;
        assigned.Add(candidate);
        log("CB models selected "+candidate.Identity+" -> "+candidate.Key);
    }

    void PrepareVisit()
    {
        if(!Rules.HasTraders)return;
        string id=Rules.Probe.Expected;
        if(id!=plannedVisit)
        {
            plannedVisit=id;
            warmRole=null;
            if(id?.Length==24)
            {
                if(!EFT.Profile.TraderInfo.TraderIdToType.TryGetValue(new MongoID(id),out var type))type=Trader.None;
                string identity=Rules.ResolveTrader(id,type);
                if(identity!=null && Rules.Current.Rules.TryGetValue(identity,out var key))warmRole=key;
            }
        }
        if(warmRole==null)return;
        if(!roles.ContainsKey(warmRole) && discovery.TryVerified(warmRole,out var stamp) &&
            RoleDiscovery.StillCurrent(warmRole,stamp))
        {
            roles.Add(warmRole,new Role(this,warmRole,null,stamp));
            log("CB models preload "+warmRole);
        }
        SelectTrader();
    }

    void SelectTrader()
    {
        if(!Rules.HasTraders)return;
        foreach(var h in assigned)if(h.Merchant)return;
        if(!Rules.Probe.Assigned(out var actor,out var id))return;
        if(!EFT.Profile.TraderInfo.TraderIdToType.TryGetValue(new MongoID(id),out var trader))trader=Trader.None;
        if(trader!=Trader.None && actor.NPC!=trader)
        { Rules.Status="访问 ID 与现场商人不一致，保留原生";return; }
        string identity=Rules.ResolveTrader(id,trader);
        if(identity==null || !Rules.Current.Rules.TryGetValue(identity,out var key))return;
        var root=actor._reader._animator.transform;
        int rootId=root.GetInstanceID();
        if(cooldown.GetValueOrDefault(rootId)>Environment.TickCount64)return;
        var skins=new List<SkinnedMeshRenderer>();
        // The animator, mesh and NPC can be siblings. Only inspect this
        // actor's hierarchy and the animator's immediate container.
        var container=root.parent?root.parent:root;
        if(root.IsChildOf(actor.transform))container=actor.transform;
        foreach(var skin in container.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if(!skin || !skin.sharedMesh || !skin.rootBone || !skin.rootBone.IsChildOf(root))continue;
            // Animated papers, money etc. can share the animator, but use
            // their own prop roots. Keep their original renderers untouched.
            if(!skin.rootBone.name.StartsWith("Base Human",StringComparison.Ordinal))continue;
            var owner=skin.GetComponentInParent<NPCObject>(true);
            if((owner && owner!=actor) || skin.GetComponentInParent<Player>(true))
            { cooldown[rootId]=Environment.TickCount64+500;return; }
            skins.Add(skin);
        }
        if(skins.Count==0){cooldown[rootId]=Environment.TickCount64+100;Rules.Status="商人没有可确认的蒙皮，保留原生";return;}
        Claim(new Host{TraderActor=actor,TraderId=id,Root=root,Identity=identity,Key=key,Skins=skins.ToArray()});
    }

    static Transform BotRoot(Player player)
    {
        var bones=player.PlayerBones;
        if(bones==null)return null;
        var pelvis=bones.Pelvis.Original;
        if(!pelvis)return null;
        var joint=bones.RootJoint;
        return joint && pelvis.IsChildOf(joint)?joint:pelvis.parent;
    }

    static Dictionary<string,Transform> BodyDrivers(Host host,Profile profile)
    {
        var bones=host.Player.PlayerBones;
        var pelvis=bones.Pelvis.Original;
        var result=new Dictionary<string,Transform>(StringComparer.Ordinal);
        var table=host.Body.SkeletonRootJoint?.Bones;
        if(table!=null)
            foreach(var joint in profile.joints)
            {
                var key=joint.driver;
                if(table.TryGetValue(key,out var node) && node && node.name==key && node.IsChildOf(pelvis))
                    result[key]=node;
            }
        result["Base HumanPelvis"]=pelvis;
        var chain=new Dictionary<string,Transform>(StringComparer.Ordinal);
        var arms=bones.Upperarms;
        if(arms!=null)foreach(var arm in arms)HostSkeleton.AddChain(chain,arm,pelvis);
        var forearms=bones.Forearms;
        if(forearms!=null)foreach(var arm in forearms)HostSkeleton.AddChain(chain,arm,pelvis);
        foreach(var pair in chain)if(pair.Value)result.TryAdd(pair.Key,pair.Value);
        return result;
    }

    void SelectAI()
    {
        if(!Rules.HasAI || !players.InWorld)return;
        int count=0;
        foreach(var h in assigned)if(!h.Merchant)count++;
        if(count>=Rules.Current.Limit)return;
        // Allocate free slots to bosses first, then nearest bots. Retain existing
        // bindings as players move so two bots cannot swap looks every poll.
        var local=players.World.MainPlayer;
        if(!local)return;
        var origin=local.Position;
        try
        {
            foreach(var candidate in players.Candidates)
            {
                var player=candidate.player;
                if(!player || player==local || player.IsYourPlayer || !player.IsAI || player.HealthController?.IsAlive!=true ||
                    player.AIData?.BotOwner==null || player.Profile?.Info?.Settings==null) continue;
                bool exists=false;
                foreach(var h in assigned)if(h.Player==player){exists=true;break;}
                if(!exists)nearby.Add((candidate,(player.Position-origin).sqrMagnitude,ModelWorkshop.IsBoss(player.Profile.Info.Settings.Role)));
            }
            nearby.Sort(static (a,b)=>a.boss==b.boss?a.distance.CompareTo(b.distance):b.boss.CompareTo(a.boss));
            ClaimNearest(Rules.Current.Limit-count);
        }
        finally{nearby.Clear();}
    }

    void ClaimNearest(int available)
    {
        foreach(var (candidate,_,boss) in nearby)
        {
            var player=candidate.player;
            var identity=Rules.Resolve(player.Profile.Info.Settings.Role,player);
            string key=Rules.Pick(identity,candidate.modelRoll);
            if(key==null)continue;
            if(!candidate.roots[0] || !candidate.roots[1] || !candidate.roots[2])continue;
            var root=BotRoot(player);
            if(!root || !player.PlayerBody || candidate.dirty || candidate.skins.Count==0)continue;
            if(cooldown.GetValueOrDefault(root.GetInstanceID())>Environment.TickCount64)continue;
            bool valid=true;
            var skins=new List<SkinnedMeshRenderer>();
            foreach(var skin in candidate.skins)
            {
                if(!skin || !skin.sharedMesh)continue;
                if(players.Actor(skin)!=player || (AlreadyDressed(skin) &&
                    discovery.TryVerified(CharacterAsset.Key(skin.sharedMesh.name[..skin.sharedMesh.name.LastIndexOf('_')]),out _)))
                { valid=false; break; }
                if(skin.rootBone && (skin.rootBone==root || skin.rootBone.IsChildOf(root)))skins.Add(skin);
                else if(skin.enabled && skin.gameObject.activeInHierarchy){valid=false;break;}
            }
            if(!valid || skins.Count==0)continue;
            int before=assigned.Count;
            Claim(new Host{Player=player,Body=player.PlayerBody,Root=root,Torso=candidate.roots[1].transform,
                Boss=boss,Generation=candidate.version,
                Identity=identity,Key=key,Skins=skins.ToArray()});
            if(assigned.Count>before && --available==0)break;
        }
    }

    void UpdateModels()
    {
        var rules=Rules;
        if(rules==null)return;
        if(ruleRevision!=rules.Revision) { ClearModels(); ruleRevision=rules.Revision; }
        if(!rules.HasAI && !rules.HasTraders)return;
        try{WarmAI();}catch(Exception e){log("CB models preload failed: "+e.Message);}
        long now=Environment.TickCount64;
        for(int i=assigned.Count-1;i>=0;i--)
        {
            var h=assigned[i];
            try
            {
                h.Phase="确认宿主";
                h.Display?.Restore();
                h.Camera=null;
                if(!h.Alive(players,rules.Probe) || h.Asset.Unavailable ||
                   !discovery.TryVerified(h.Key,out var stamp) || h.Asset.file!=stamp ||
                   (now>=nextSelection && !h.Merchant && (h.Player.Profile?.Info?.Settings==null ||
                    rules.Resolve(h.Player.Profile.Info.Settings.Role,h.Player)!=h.Identity))) Drop(h);
            }
            catch(Exception e){Reject(h,e);}
        }
        try{PrepareVisit();}catch(Exception e){rules.Status="商人识别失败 · "+e.Message;}
        if(now<nextSelection)return;
        nextSelection=now+500;
        foreach(var pair in cooldown) if(pair.Value<=now)cooldown.Remove(pair.Key);
        try{SelectAI();}catch(Exception e){rules.Status="AI 识别失败 · "+e.Message;}
    }

    void PoseModels()
    {
        bool created=false;
        for(int i=assigned.Count-1;i>=0;i--)
        {
            var h=assigned[i];
            try
            {
                if(h.Display==null)
                {
                    if(created || !h.Asset.Loaded)continue;
                    created=true;
                    h.Display=h.Asset.CreateDisplay(h);
                    h.CheckRenderAt=Environment.TickCount64+4000;
                    Rules.Status=null;
                    Rules.Bound=CountBound();
                    log("CB models bound "+h.Identity+" -> "+h.Key);
                }
                h.Phase="更新姿势";
                h.Asset.SyncDisplay(h.Display);
                if(!h.Reported && h.CheckRenderAt!=0 && Environment.TickCount64>=h.CheckRenderAt)
                {
                    h.CheckRenderAt=0;
                    log("CB models awaiting camera "+h.Identity+" skins="+h.Skins.Length+" status="+h.Display.DrawStatus);
                }
            }
            catch(Exception e){Reject(h,e);}
        }
    }
    void BeforeModels(Camera camera,bool primary)
    {
        // The dialogue can open between LateUpdate and pre-cull. Only finish
        // an outstanding load synchronously for the actual primary view.
        if(primary && Rules?.HasAI==true && spawnPending)
        {
            try{CheckRoster();UpdateModels();}
            catch(Exception e){log("CB models first camera roster: "+e.Message);}
        }
        if(primary && Rules!=null && (Rules.HasTraders || Rules.HasAI))
        {
            try{PrepareVisit();}catch(Exception e){Rules.Status="商人识别失败 · "+e.Message;}
            for(int i=assigned.Count-1;i>=0;i--)
            {
                var pending=assigned[i];
                if(pending.Display!=null)continue;
                try
                {
                    if(!pending.Alive(players,Rules.Probe))continue;
                    if(!pending.Merchant)
                    {
                        // Avoid synchronizing cold loads for off-camera actors.
                        var view=camera.WorldToViewportPoint(pending.Player.Position+Vector3.up);
                        if(view.z<=0 || view.x<-.1f || view.x>1.1f || view.y<-.1f || view.y>1.1f)continue;
                    }
                    pending.Phase=pending.Merchant?"访问首帧":"AI 首帧";
                    pending.Asset.CompleteLoad();
                    if(!pending.Asset.Loaded)continue;
                    pending.Display=pending.Asset.CreateDisplay(pending);
                    pending.Asset.SyncDisplay(pending.Display);
                    Rules.Bound=CountBound();
                    log("CB models bound at first camera "+pending.Identity);
                }
                catch(Exception e){Reject(pending,e);}
            }
        }
        for(int i=assigned.Count-1;i>=0;i--)
        {
            var h=assigned[i];
            if(h.Display==null || h.Camera)continue;
            try
            {
                h.Phase="相机绘制";
                if((!h.Merchant && !worldCamera) ||
                   (h.Merchant && camera.cameraType!=CameraType.Game && camera.cameraType!=CameraType.Preview))
                {
                    h.Display.Skip(camera);
                    continue;
                }
                if(!h.Alive(players,Rules.Probe)){Drop(h);continue;}
                if(!h.Display.Before(camera,vision,h.Merchant || Rules.ShowAIEquipment,performanceLighting))continue;
                h.Camera=camera;
                if(!h.Reported)
                {
                    h.Reported=true;
                    log("CB models first render "+h.Identity+" -> "+h.Key+" camera="+camera.name+" studio="+(!h.Merchant && performanceLighting));
                }
            }
            catch(Exception e){Reject(h,e);}
        }
    }
    void AfterModels(Camera camera)
    {
        for(int i=assigned.Count-1;i>=0;i--)
        {
            var h=assigned[i];
            if(h.Camera!=camera)continue;
            try{h.Display.Restore();h.Camera=null;}catch(Exception e){Reject(h,e);}
        }
    }
}
