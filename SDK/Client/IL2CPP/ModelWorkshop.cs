using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using EFT;
using BepInEx.Configuration;
using Trader=EFT.Profile.ETraderType;

namespace CharacterBridge;

/// <summary>Main-thread extension point for trusted client plugins. Dispose registrations on unload.</summary>
public static class ModelTargets
{
    internal sealed record Target(string Key,string Title,Func<Player,bool> Match=null,string TraderId=null)
    {
        internal bool Merchant=>Key.StartsWith("trader/",StringComparison.Ordinal);
    }
    static readonly Dictionary<string,Target> registered=new(StringComparer.Ordinal);
    internal static int Revision {get;private set;}
    internal static Target[] Snapshot()=>registered.Values.ToArray();
    sealed class Registration(Target target):IDisposable
    {
        public void Dispose()
        {
            if(registered.TryGetValue(target.Key,out var current) && ReferenceEquals(current,target))
            { registered.Remove(target.Key); Revision++; }
        }
    }
    static bool Token(string s)=>s is {Length:>0 and <=80} && s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_');
    internal static bool Valid(string key)
    {
        var parts=key.Split('/');
        return parts.Length==3 && parts[0] is "ai" or "trader" && Token(parts[1]) && Token(parts[2]);
    }
    static IDisposable Add(string kind,string provider,string id,string title,Func<Player,bool> matches,string traderId)
    {
        string key=kind+"/"+provider+"/"+id;
        if (!Valid(key) || provider=="eft" || string.IsNullOrWhiteSpace(title) || title.Length>60 || title.Any(char.IsControl))
            throw new ArgumentException("Invalid model target");
        var target=new Target(key,title,matches,traderId);
        if (!registered.TryAdd(key,target)) throw new InvalidOperationException("Duplicate model target "+key);
        Revision++;
        return new Registration(target);
    }
    public static IDisposable RegisterAI(string provider,string id,string title,Func<Player,bool> matches)=>
        Add("ai",provider,id,title,matches??throw new ArgumentNullException(nameof(matches)),null);
    public static IDisposable RegisterTrader(string provider,string id,string title,string traderId)
    {
        if(traderId is not {Length:24} || !traderId.All(char.IsAsciiHexDigit))throw new ArgumentException("Trader ID");
        return Add("trader",provider,id,title,null,traderId);
    }
}

internal sealed class ModelWorkshop
{
    internal sealed class Settings
    {
        public int Version {get;set;}=1;
        public bool Enabled {get;set;}
        public int Limit {get;set;}=1;
        public Dictionary<string,string> Rules {get;set;}=new();
        public Dictionary<string,Dictionary<string,int>> Pools {get;set;}=new();
    }
    static readonly JsonSerializerOptions Json=new(){WriteIndented=true,MaxDepth=5,AllowDuplicateProperties=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    readonly string path;
    readonly Action<string> log;
    internal readonly RoleDiscovery Catalog;
    internal readonly TraderProbe Probe;
    internal Settings Current {get;private set;}=new();
    internal int Revision {get;private set;}
    internal string Error,Status;
    internal int Bound;
    int plugins=-1;
    internal ModelTargets.Target[] Targets=[];
    ModelTargets.Target[] extensions=[];
    readonly Dictionary<WildSpawnType,string> ai=new();
    readonly Dictionary<Trader,string> traders=new();
    internal bool HasAI {get;private set;}
    internal bool HasTraders {get;private set;}
    readonly ConfigEntry<bool> showAIEquipment;
    internal bool ShowAIEquipment
    {
        get=>showAIEquipment.Value;
        set
        {
            showAIEquipment.Value=value;
            if(!showAIEquipment.ConfigFile.SaveOnConfigSet)showAIEquipment.ConfigFile.Save();
        }
    }
    internal ModelWorkshop(ConfigFile config,RoleDiscovery catalog,TraderProbe probe,Action<string> report)
    {
        Catalog=catalog;
        Probe=probe;
        log=report;
        showAIEquipment=config.Bind("模型工坊","显示 Boss 原装备",true,"适用于全部已替换 AI，包括 Scav。保留武器和战利品。");
        path=Path.Combine(Path.GetDirectoryName(config.ConfigFilePath),"CharacterBridge","Models.json");
        if(File.Exists(path))
        {
            try
            {
                using var stream=File.OpenRead(path);
                if(stream.Length>131072) throw new InvalidDataException();
                Current=Validate(JsonSerializer.Deserialize<Settings>(stream,Json));
            }
            catch(Exception ex) { Error="分配文件损坏，已保护原件"; report("CB models: "+ex.Message); }
        }
        Refresh();
    }
    static Settings Validate(Settings data)
    {
        if(data==null || data.Version!=1 || data.Limit is <1 or >6 || data.Rules==null || data.Rules.Count>256)
            throw new InvalidDataException("分配数量或版本无效");
        foreach(var (target,model) in data.Rules)
            if(!ModelTargets.Valid(target) || model==null || !RoleDiscovery.RoleKey(model))throw new InvalidDataException("无效目标或模型");
        if(data.Pools==null)throw new InvalidDataException("模型池为空");
        foreach(var (key,pool) in data.Pools)
        {
            if(!Multiple(key) || pool==null || pool.Count is <1 or >64 ||
                !data.Rules.TryGetValue(key,out var primary) || !pool.ContainsKey(primary))
                throw new InvalidDataException("无效的模型池");
            foreach(var pair in pool)
                if(!RoleDiscovery.RoleKey(pair.Key) || pair.Value is <1 or >100)
                    throw new InvalidDataException("模型或权重无效");
        }
        return data;
    }
    static readonly HashSet<WildSpawnType> bosses=Enum.GetValues<WildSpawnType>()
        .Where(type=>type.ToString().StartsWith("boss",StringComparison.OrdinalIgnoreCase)).ToHashSet();
    internal static bool IsBoss(WildSpawnType type)=>bosses.Contains(type);
    internal static bool Multiple(string key)=>key!=null && key.StartsWith("ai/",StringComparison.Ordinal)
        && !key.StartsWith("ai/eft/boss",StringComparison.OrdinalIgnoreCase);
    internal int Weight(string target,string key)
    {
        if(target==null || key==null)return 0;
        if(Current.Pools.TryGetValue(target,out var pool))return pool.GetValueOrDefault(key);
        return Current.Rules.GetValueOrDefault(target)==key?1:0;
    }
    internal void SetWeight(string target,string model,int weight)
    {
        if(!Multiple(target) || model==null || !RoleDiscovery.RoleKey(model) || weight is <0 or >100)
            throw new InvalidDataException("权重范围为 1 至 100，设为 0 移除");
        var next=Copy();
        var pool=new Dictionary<string,int>(StringComparer.Ordinal);
        if(Current.Pools.TryGetValue(target,out var prior))pool=new(prior);
        else if(Current.Rules.TryGetValue(target,out var single))pool[single]=1;
        if(weight==0)pool.Remove(model);else pool[model]=weight;
        if(pool.Count==0)next.Rules.Remove(target);
        else next.Rules[target]=pool.Keys.First();
        if(pool.Count==0 || pool.Count==1 && pool.Values.First()==1)next.Pools.Remove(target);
        else next.Pools[target]=pool;
        Write(next,weight>0 && Weight(target,model)>0);
    }

    bool Ready(string key)=>Catalog==null || Catalog.TryVerified(key,out _);
    internal int PoolRows(string target,List<string> keys)
    {
        keys.Clear();
        if(target==null || !Current.Rules.TryGetValue(target,out var single))return 0;
        if(!Current.Pools.TryGetValue(target,out var pool))
        {
            keys.Add(single);
            return Ready(single)?1:0;
        }
        int total=0;
        foreach(var pair in pool)
        {
            keys.Add(pair.Key);
            if(Ready(pair.Key))total+=pair.Value;
        }
        return total;
    }
    internal string Pick(string target,double roll)
    {
        if(target==null || !Current.Rules.TryGetValue(target,out var single))return null;
        if(!Current.Pools.TryGetValue(target,out var pool))return Ready(single)?single:null;
        int total=0;
        foreach(var pair in pool)if(Ready(pair.Key))total+=pair.Value;
        if(total==0)return null;
        int ticket=Math.Clamp((int)(roll*total),0,total-1);
        foreach(var pair in pool)
            if(Ready(pair.Key) && (ticket-=pair.Value)<0)return pair.Key;
        return null;
    }
    Settings Copy()=>new(){Enabled=Current.Enabled,Limit=Current.Limit,Rules=new(Current.Rules),Pools=new(Current.Pools)};
    internal void Save(string target=null,string model=null,bool? enabled=null,int? limit=null)
    {
        if(Error!=null) throw new InvalidDataException(Error);
        var next=Copy();
        next.Enabled=enabled??Current.Enabled;
        next.Limit=limit??Current.Limit;
        if(target!=null)
        {
            next.Pools.Remove(target);
            if(model==null) next.Rules.Remove(target);
            else next.Rules[target]=model;
        }
        Write(next);
    }
    void Write(Settings next,bool weightsOnly=false)
    {
        if(Error!=null)throw new InvalidDataException(Error);
        Validate(next);
        byte[] bytes=next.Pools.Count==0
            ?JsonSerializer.SerializeToUtf8Bytes(new {next.Version,next.Enabled,next.Limit,next.Rules},Json)
            :JsonSerializer.SerializeToUtf8Bytes(next,Json);
        if(bytes.Length>131072)throw new InvalidDataException("分配文件过大");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        { file.Write(bytes); file.Flush(true); }
        if(File.Exists(path))
        {
            if(Current.Pools.Count==0 && next.Pools.Count!=0 && !File.Exists(path+".pre-pools"))
                File.Copy(path,path+".pre-pools");
            File.Replace(temp,path,path+".bak");
        }
        else File.Move(temp,path);
        Current=next;
        // Keep already spawned actors and their render resources intact.
        if(weightsOnly)return;
        plugins=-1;
        Refresh();
    }
    internal void Refresh()
    {
        if(plugins==ModelTargets.Revision) return;
        plugins=ModelTargets.Revision;
        extensions=ModelTargets.Snapshot();
        var list=new List<ModelTargets.Target>();
        ai.Clear();traders.Clear();
        foreach(var value in Enum.GetValues<Trader>())
        {
            if(value==Trader.None)continue;
            string key="trader/eft/"+value;
            if(traders.TryAdd(value,key)) list.Add(new(key,value switch {
                Trader.Prapor=>"普拉波尔",Trader.Terapevt=>"治疗师",Trader.Skier=>"滑雪者",Trader.Ragman=>"服装商",
                Trader.Peacekeeper=>"和平使者",Trader.Mechanic=>"机械师",Trader.Jaeger=>"猎人",
                Trader.Fence=>"黑商",Trader.Lightkeeper=>"灯塔商人", _=>value.ToString()}));
        }
        foreach(var value in Enum.GetValues<WildSpawnType>())
        {
            string name=value.ToString();
            if(name.Contains("test",StringComparison.OrdinalIgnoreCase))continue;
            string key="ai/eft/"+name;
            if(ai.TryAdd(value,key))list.Add(new(key,value switch {
                WildSpawnType.assault=>"普通 Scav", WildSpawnType.marksman=>"狙击 Scav", WildSpawnType.pmcUSEC=>"USEC · AI PMC",
                WildSpawnType.pmcBEAR=>"BEAR · AI PMC", _=>name}));
        }
        list.InsertRange(0,extensions);
        foreach(var key in Current.Rules.Keys) if(!list.Exists(t=>t.Key==key))list.Add(new(key,"未加载 · "+key.Split('/')[2]));
        Targets=list.ToArray();
        HasAI=Current.Enabled && Current.Rules.Keys.Any(k=>k.StartsWith("ai/",StringComparison.Ordinal));
        HasTraders=Current.Enabled && Current.Rules.Keys.Any(k=>k.StartsWith("trader/",StringComparison.Ordinal));
        Status=null;
        Revision++;
    }

    // A registered identity overrides generic faction matches even when
    // unassigned. Ambiguous ownership must leave the original actor alone.
    internal string Resolve(WildSpawnType role,Player actor)
    {
        string key=null;
        foreach(var t in extensions)
        {
            if(t.Match==null) continue;
            try
            {
                if(!t.Match(actor))continue;
                if(key!=null) { Status="多个扩展匹配同一 AI，保留原生"; return null; }
                key=t.Key;
            }
            catch(Exception e)
            {
                if(Status!="扩展识别失败，保留原生") log("CB model target "+t.Key+": "+e.Message);
                Status="扩展识别失败，保留原生";
                return null;
            }
        }
        return key??ai.GetValueOrDefault(role);
    }
    internal string ResolveTrader(string id,Trader type)
    {
        string key=null;
        foreach(var t in extensions)
            if(t.TraderId!=null && string.Equals(t.TraderId,id,StringComparison.OrdinalIgnoreCase))
            {
                if(key!=null) { Status="多个扩展匹配同一商人，保留原生"; return null; }
                key=t.Key;
            }
        return key??traders.GetValueOrDefault(type);
    }
}
