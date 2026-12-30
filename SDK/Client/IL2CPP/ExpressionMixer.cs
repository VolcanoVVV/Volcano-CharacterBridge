using System;
using System.Linq;

namespace CharacterBridge;

[Flags]
internal enum FaceState { None=0, Bleeding=1, Stunned=2, LowHealth=4, Exhausted=8, Dead=16,
        HoldBreath=1<<5,
        Reload=1<<6,
        Malfunction=1<<7,
        Panting=1<<8,
        Pain=1<<9,
        Fracture=1<<10,
        LightBleeding=1<<11,
        HeavyBleeding=1<<12,
        Dehydration=1<<13,
        Starving=1<<14,
        Tremor=1<<15,
        Intoxication=1<<16,
        TunnelVision=1<<17,
        Prone=1<<18,
        Lean=1<<19,
        Mounted=1<<20 }

// The caller owns movement checks, cooldowns and preset choice. No scheduler runs here.
internal interface IIdleExpression
{
    bool TryPlayIdle(string presetId,int fadeInMs=180,int holdMs=600,int fadeOutMs=250);
    void CancelIdle();
}

// Compiled per rig. The only writes during playback are to this rig's private pose.
// A layer owns only its authored channels; a zero is an explicit return to neutral.
internal sealed class ExpressionMixer : IIdleExpression
{
    sealed class Layer
    {
        internal ExpressionRule Rule;
        internal FaceState Trigger;
        internal (int index,float value)[] Targets;
        internal float Weight, Hold;
        internal bool Advance(bool signal,float ms)
        {
            // A one-frame pulse must reach its peak even at 120 Hz and zero hold.
            if (signal) Hold=Rule.HoldMs + (Rule.When is "shot" or "hurt" ? Rule.InMs*(1-Weight) : 0);
            bool active=signal || Hold>0;
            if (!signal || Rule.When is "shot" or "hurt") Hold=Math.Max(0,Hold-ms);
            if (active) Weight=Rule.InMs==0?1:Math.Min(1,Weight+ms/Rule.InMs);
            else Weight=Rule.OutMs==0?0:Math.Max(0,Weight-ms/Rule.OutMs);
            return Weight>0;
        }
    }

    internal readonly ExpressionLibrary Library;
    readonly FacePose source, result;
    ExpressionBook compiled;
    Layer[] layers = [];
    readonly Layer simulation=new();
    float elapsed;
    Layer idle;
    float idleMs;
    FaceState requested;
    bool listen;
    internal bool Active => Library.Current.Enabled && (idle!=null || Library.Current.Rules.Count!=0);
    internal FaceState Requested => idle==null ? requested :
        requested|FaceState.Bleeding|FaceState.Stunned|FaceState.LowHealth|FaceState.Exhausted|FaceState.Dead;
    internal static FaceState Flag(string key) => key switch {
        "bleeding"=>FaceState.Bleeding, "stunned"=>FaceState.Stunned, "lowHealth"=>FaceState.LowHealth,
        "exhausted"=>FaceState.Exhausted, "dead"=>FaceState.Dead,
        "holdBreath"=>FaceState.HoldBreath,
        "reload"=>FaceState.Reload,
        "malfunction"=>FaceState.Malfunction,
        "panting"=>FaceState.Panting,
        "pain"=>FaceState.Pain,
        "fracture"=>FaceState.Fracture,
        "lightBleeding"=>FaceState.LightBleeding,
        "heavyBleeding"=>FaceState.HeavyBleeding,
        "dehydration"=>FaceState.Dehydration,
        "starving"=>FaceState.Starving,
        "tremor"=>FaceState.Tremor,
        "intoxication"=>FaceState.Intoxication,
        "tunnelVision"=>FaceState.TunnelVision,
        "prone"=>FaceState.Prone,
        "lean"=>FaceState.Lean,
        "mounted"=>FaceState.Mounted, _=>FaceState.None
    };
    internal bool Listen => listen || idle!=null;

    internal ExpressionMixer(ExpressionLibrary library, FacePose basis)
    {
        Library=library;
        source=basis;
        result=basis.Instance();
        Compile();
    }

    void Compile()
    {
        compiled=Library.Current;
        CancelIdle();
        requested=FaceState.None;
        if (compiled.Enabled) foreach (var r in compiled.Rules) requested |= Flag(r.When);
        listen=compiled.Enabled && compiled.Rules.Exists(r=>r.When=="shot");
        layers=compiled.Enabled ? compiled.Rules.OrderBy(r=>r.Priority).Select(BuildLayer).ToArray() : [];
    }
    Layer BuildLayer(ExpressionRule r) => new Layer {
            Rule=r, Trigger=Flag(r.When), Targets=compiled.Presets.Find(p=>p.Id==r.Preset).Channels
                .Select(pair=>(index:source.channels.FindIndex(c=>c.key==pair.Key),value:pair.Value))
                .Where(t=>t.index>=0).ToArray()
        };

    public bool TryPlayIdle(string presetId,int fadeInMs=180,int holdMs=600,int fadeOutMs=250)
    {
        Refresh();
        if (!compiled.Enabled || idle!=null || string.IsNullOrEmpty(presetId) ||
            fadeInMs is <0 or >3000 || holdMs is <0 or >3000 || fadeOutMs is <0 or >3000 ||
            !compiled.Presets.Exists(p=>p.Id==presetId)) return false;
        foreach (var active in layers) if (active.Weight>0 || active.Hold>0) return false;
        var layer=BuildLayer(new ExpressionRule { When="idle", Preset=presetId,
            InMs=fadeInMs, HoldMs=holdMs, OutMs=fadeOutMs });
        if (layer.Targets.Length==0) return false;
        idle=layer;
        idleMs=0;
        return true;
    }
    public void CancelIdle() => idle=null;

    internal void Refresh()
    {
        if (!ReferenceEquals(compiled,Library.Current)) Compile();
    }
    internal void Reset()
    {
        CancelIdle();
        foreach (var layer in layers) layer.Weight=layer.Hold=0;
    }
    void Begin(bool preview)
    {
        result.enabled=true;
        result.selected=true;
        result.mode=source.mode;
        result.animation=source.animation;
        result.micro=source.micro;
        result.shortest=source.shortest;
        result.longest=source.longest;
        for (int i=0;i<source.channels.Count;i++)
            result.channels[i].value=source.enabled || preview ? source.channels[i].value : 0;
    }
    internal FacePose Step(float dt,bool preview,bool aiming,bool shot,bool sprinting,bool hurt,FaceState state=FaceState.None)
    {
        Refresh();
        if (preview)
        {
            CancelIdle();
            float strength=1;
            var draft=Library.Preview;
            if (Library.Simulation is { } rule)
            {
                if (simulation.Rule!=rule)
                {
                    simulation.Rule=rule;
                    simulation.Weight=simulation.Hold=elapsed=0;
                }
                bool signal=elapsed==0 || (rule.When is not ("shot" or "hurt") && elapsed<rule.InMs+650);
                elapsed+=dt*1000;
                if (!simulation.Advance(signal,dt*1000)) return source;
                strength=simulation.Weight;
                draft=Library.SimulatedPreset;
            }
            else simulation.Rule=null;
            if (draft==null) return source;
            Begin(true);
            foreach (var channel in result.channels)
                if (draft.Channels.TryGetValue(channel.key,out var value)) channel.value+=(value-channel.value)*strength;
            return result;
        }
        bool mixed=false;
        foreach (var layer in layers)
        {
            bool signal=layer.Trigger!=FaceState.None ? (state & layer.Trigger)!=0 : layer.Rule.When switch {
                "aiming"=>aiming, "shot"=>shot, "sprinting"=>sprinting, "hurt"=>hurt, _=>false
            };
            if ((state & FaceState.Dead)!=0 && layer.Rule.When!="dead") { layer.Weight=layer.Hold=0; continue; }
            if (!layer.Advance(signal,dt*1000)) continue;
            if (!mixed) { Begin(false); mixed=true; }
            Mix(layer);
        }
        if (idle!=null)
        {
            if (mixed || aiming || shot || sprinting || hurt || state!=FaceState.None) CancelIdle();
            else
            {
                bool signal=idleMs==0 || idleMs<idle.Rule.InMs;
                idleMs+=dt*1000;
                if (idle.Advance(signal,dt*1000))
                {
                    Begin(false);
                    Mix(idle);
                    return result;
                }
                if (!signal) CancelIdle();
            }
        }
        return mixed?result:source;
    }
    void Mix(Layer layer)
    {
        foreach (var (index,value) in layer.Targets)
        {
            var c=result.channels[index];
            c.value+=(value-c.value)*layer.Weight;
        }
    }
}
