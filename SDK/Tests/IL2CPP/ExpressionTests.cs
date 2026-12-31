using CharacterBridge;
using System.Runtime.CompilerServices;

namespace CharacterBridge.Tests;

internal static class ExpressionTests
{
    static void Check(bool ok,string why)
    {
        if (!ok) throw new Exception("Expression: "+why);
    }
    static void Invalid(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException) { return; }
        throw new Exception("Invalid expression accepted");
    }

    // Keep tiering/OSR of the large test driver outside both allocation
    // windows. Step itself still uses the production JIT settings. Count all
    // 10,000 calls, including the first transition into each mixed state.
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static long MeasureSteps(ExpressionMixer mixer, float dt, bool expanded)
    {
        long start=GC.GetAllocatedBytesForCurrentThread();
        if (expanded)
        {
            for (int i=0;i<10000;i++)
                mixer.Step(dt,false,true,i%3==0,false,false,FaceState.Bleeding|FaceState.Stunned);
        }
        else
        {
            for (int i=0;i<10000;i++)
                mixer.Step(dt,false,true,i%5==0,false,i%23==0);
        }
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }

    internal static void Run(string directory)
    {
        var face=new FacePose();
        foreach (var key in new[]{"upperL","upperR","lowerL","lowerR","open","browInL","wideEyeL","liftR","raiseL"})
            face.channels.Add(new FacePose.Channel { key=key, value=key=="open"?.23f:0f });
        var library=new ExpressionLibrary(directory,"Fixture",face,null);
        var book=library.Copy(library.Current);
        Check(!book.Enabled && book.Presets.Count==5 && book.Rules.Count==2,"defaults");
        book.Enabled=true;
        book.Presets[1].Channels["upperL"]=0;
        book.Rules.Add(ExpressionBook.Rule("sprinting","anger"));
        book.Rules.Add(ExpressionBook.Rule("hurt","question"));
        library.Save(book);
        var fresh=new ExpressionLibrary(directory,"Fixture",face,null);
        Check(fresh.Current.Enabled && fresh.Current.Presets[1].Channels["upperL"]==0,"persist explicit zero");
        book.Presets[0].Channels.Clear();
        Invalid(()=>library.Save(book));
        Check(library.Current.Presets[0].Channels.Count==2,"save isolation");
        library.Save(fresh.Current,true);
        File.Copy(library.FilePath+".export.json",library.FilePath+".import.json");
        var data=library.Import();
        Check(data.Rules.Count==4,"import");
        foreach (var hz in new[]{30,60,120})
        {
            var a=new ExpressionMixer(library,face);
            var b=new ExpressionMixer(library,face);
            float dt=1f/hz;
            FacePose result=null;
            for (int i=0;i<hz;i++) result=a.Step(dt,false,true,false,false,false);
            Check(result.channels[0].value==.40f && result.channels[4].value==.23f,"aim and inherit");
            for (int i=0;i<hz;i++)
            {
                result=a.Step(dt,false,true,i%(hz/10)==0,false,false);
                if (i>hz/10) Check(result.channels[0].value==0 && result.channels[2].value>.61f,"continuous fire");
            }
            Check(ReferenceEquals(b.Step(dt,false,false,false,false,false),face) && face.channels[2].value==0,"instances");
            for (int i=0;i<hz;i++) result=a.Step(dt,false,true,false,false,false);
            Check(result.channels[0].value==.40f && result.channels[2].value==0,"return to aim");
            for (int i=0;i<hz;i++) result=a.Step(dt,false,false,false,true,false);
            Check(result.channels[6].value>.5f,"sprint");
            for (int i=0;i<hz/6;i++) result=a.Step(dt,false,false,false,false,i==0);
            Check(result.channels[8].value>.75f,"damage impulse");
            for (int i=0;i<hz;i++) result=a.Step(dt,false,false,false,false,false);
            Check(ReferenceEquals(result,face),"release");
            IIdleExpression idle=a;
            string preset=data.Presets[0].Id;
            Check(!idle.TryPlayIdle("missing") && !idle.TryPlayIdle(preset,-1) &&
                !idle.TryPlayIdle(preset,0,3001),"idle validation");
            Check(idle.TryPlayIdle(preset,0,120,120) && !idle.TryPlayIdle(preset),"idle single");
            Check(a.Step(dt,false,false,false,false,false).channels[0].value==.4f &&
                ReferenceEquals(b.Step(dt,false,false,false,false,false),face),"idle isolation");
            for (int i=0;i<hz;i++) result=a.Step(dt,false,false,false,false,false);
            Check(ReferenceEquals(result,face) && idle.TryPlayIdle(preset),"idle release");
            a.Step(dt,false,true,false,false,false);
            Check((a.Requested & FaceState.Dead)==0,"aim preempts idle");
            a.Reset();
            Check(idle.TryPlayIdle(preset),"idle restart");
            a.Step(dt,false,false,true,false,false);
            Check((a.Requested & FaceState.Dead)==0,"shot preempts idle");
            a.Reset();
            Check(idle.TryPlayIdle(preset) && ReferenceEquals(a.Step(dt,false,false,false,false,false,FaceState.Dead),face),"death preempts idle");
            Check(idle.TryPlayIdle(preset) && ReferenceEquals(a.Step(dt,true,false,false,false,false),face),"preview preempts idle");
            Check(idle.TryPlayIdle(preset),"preview released");
            idle.CancelIdle();
            Check(ReferenceEquals(a.Step(dt,false,false,false,false,false),face),"explicit idle cancel");
            library.Preview=data.Presets[0];
            Check(a.Step(dt,true,false,false,false,false).channels[0].value==.40f &&
                ReferenceEquals(b.Step(dt,false,false,false,false,false),face),"preview isolation");
            library.Preview=null;
            Check(ReferenceEquals(a.Step(dt,true,true,true,true,true),face),"cancel preview");
            library.Simulation=new ExpressionRule{ When="shot", InMs=100, OutMs=180, HoldMs=0 };
            library.SimulatedPreset=data.Presets[1];
            float peak=0;
            for (int i=0;i<hz;i++) {
                result=a.Step(dt,true,false,false,false,false);
                peak=Math.Max(peak,result.channels[2].value);
                Check(ReferenceEquals(b.Step(dt,false,false,false,false,false),face),"simulation leaked");
            }
            Check(peak>.74f && ReferenceEquals(result,face),"pulse simulation");
            library.Simulation=null;
            library.SimulatedPreset=null;
            long bytes=MeasureSteps(a,dt,false);
            Check(bytes==0,$"hot loop {hz} Hz allocated {bytes} B");
            Console.WriteLine($"PASS expression {hz} Hz, 10000 mixed steps {bytes} B");
            a.Reset();
            Check(ReferenceEquals(a.Step(dt,false,false,false,false,false),face),"suspend");
        }

        Check(ExpressionBook.Actions.Length==ExpressionBook.Events.Length &&
            ExpressionBook.Events.Distinct().Count()==25,"state labels");
        var expanded=library.Copy(data);
        expanded.Enabled=true;
        expanded.Presets.Add(new ExpressionPreset { Id="critical", Name="受伤", Channels=new() { ["open"]=.85f } });
        foreach(string key in ExpressionBook.Events.Skip(4))
            expanded.Rules.Add(ExpressionBook.Rule(key,"critical"));
        library.Save(expanded);
        var all=new ExpressionMixer(library,face);
        var flags=ExpressionBook.Events.Skip(4).Select(ExpressionMixer.Flag).ToArray();
        Check(flags.Distinct().Count()==21 && flags.All(f=>f!=0 && ((int)f&((int)f-1))==0),"unique flags");
        Check(all.Requested==flags.Aggregate((a,b)=>a|b),"requested signals");
        Check(PlayerEyes.Leaning(-1,false) && PlayerEyes.Leaning(.15f,true) &&
            !PlayerEyes.Leaning(.15f,false) && !PlayerEyes.Leaning(0,true),"lean hysteresis");
        foreach(var flag in flags)
        {
            all.Reset();
            bool dying=flag==FaceState.Dead;
            var pose=all.Step(.5f,false,dying,dying,false,dying,flag);
            Check(Math.Abs(pose.channels[4].value-.85f)<.001f,"health layer "+flag);
            if(flag==FaceState.Dead) Check(pose.channels[2].value==0 && pose.channels[8].value==0,"death suppresses fire and hurt");
            for(int i=0;i<5;i++) pose=all.Step(.25f,false,false,false,false,false);
            Check(ReferenceEquals(pose,face),"health release "+flag);
        }
        all.Reset();
        var hit=all.Step(.5f,false,false,false,false,true,FaceState.Bleeding);
        Check(Math.Abs(hit.channels[4].value-.21f)<.001f,"hurt overrides continuous bleeding");
        long expandedBytes=MeasureSteps(all,.016f,true);
        Check(expandedBytes==0,$"expanded mixer allocated {expandedBytes} B");
        var basis=new Dictionary<string,float> { ["raiseL"]=.4f };
        var target=new Dictionary<string,float>(basis);
        var keys=new HashSet<string>{"raiseL","lowerL","open"};
        FaceHandle.Axis("raiseL","lowerL",-.8f,keys,basis,target);
        Check(target["raiseL"]==0 && Math.Abs(target["lowerL"]-.4f)<.001f,"opposing node");
        FaceHandle.Axis("raiseL","lowerL",0,keys,basis,target);
        Check(target.Count==1 && target["raiseL"]==.4f,"node return restores inheritance");
        FaceHandle.Axis("jawUp","open",-2,keys,basis,target);
        Check(!target.ContainsKey("jawUp") && target["open"]==1,"one sided node");
        FaceHandle.Axis("jawUp","open",-.1f,keys,basis,target,new() { ["open"]=.5f });
        Check(Math.Abs(target["open"]-.60f)<.001f,"drag starts with inherited value");
        var view=new ExpressionView();
        view.Orbit(720,999);
        Check(view.Yaw==0 && view.Pitch==70,"orbit and pitch clamp");
        view.Reset();
        Check(view.Zoom==1 && view.Pitch==0 && view.Yaw==0,"camera reset");
        Console.WriteLine("PASS 25 states, release, death priority, nodes and orbit, 10000 expanded steps 0 B");
        library.Save(data);
        var active=new ExpressionMixer(library,face);
        active.Step(.2f,false,true,true,false,false);
        data.Enabled=false;
        library.Save(data);
        Check(ReferenceEquals(active.Step(.1f,false,true,true,true,true),face) && !active.Listen,"disable");
        Check(!active.TryPlayIdle(data.Presets[0].Id),"disabled idle");
        Check(File.Exists(library.FilePath+".bak"),"backup");
        foreach (Action<ExpressionBook> breakIt in new Action<ExpressionBook>[] {
            x=>x.RoleId="Wrong", x=>x.Version=2, x=>x.Presets[1].Id=x.Presets[0].Id,
            x=>x.Presets[0].Channels["invisible"]=1, x=>x.Presets[0].Channels["open"]=2,
            x=>x.Rules[0].Preset="unknown", x=>x.Rules[0].When="attack", x=>x.Rules[1].When=x.Rules[0].When,
            x=>x.Rules[0].InMs=-1, x=>x.Rules[0].Priority=101, x=>x.Presets[0].Name=" "
        })
        {
            var invalid=library.Copy(data);
            breakIt(invalid);
            Invalid(()=>library.Save(invalid));
        }
        File.WriteAllText(library.FilePath+".import.json","{\"version\":1,\"version\":2,\"presets\":[]}");
        Invalid(()=>library.Import());
        File.WriteAllText(library.FilePath,"{bad");
        var damaged=new ExpressionLibrary(directory,"Fixture",face,null);
        Invalid(()=>damaged.Save(data));
        Check(File.ReadAllText(library.FilePath)=="{bad" && !damaged.Current.Enabled,"damaged library");
        var painted=face.Instance();
        painted.AddPaint();
        painted.AddPaint();
        Check(painted.channels.Count==face.channels.Count+3 && !painted.HasPaint &&
            painted.channels.TakeLast(3).All(c=>c.shape==-1 && c.morph==-1),"paint channel isolation");
        var effects=new ExpressionLibrary(directory,"PaintTest",painted,null);
        var effectsBook=effects.Copy(effects.Current);
        effectsBook.Enabled=true;
        effectsBook.Rules.Add(ExpressionBook.Rule("pain","shade"));
        effectsBook.Rules.Add(ExpressionBook.Rule("dead","vacant"));
        effects.Save(effectsBook);
        var mixer=new ExpressionMixer(effects,painted);
        var pain=mixer.Step(.4f,false,false,false,false,false,FaceState.Pain);
        Check(pain.HasPaint && pain.channels[^3].value==.72f && !painted.HasPaint,"shade pose");
        var death=mixer.Step(.1f,false,false,false,false,false,FaceState.Dead);
        Check(death.channels[^3].value==0 && death.channels[^2].value==1 && death.channels[^1].value==0,"automatic iris default");
        Check(!mixer.Step(.5f,false,false,false,false,false).HasPaint,"restore paint");
        File.Delete(effects.FilePath);
        Console.WriteLine("PASS upper shadow, vacant iris, hue, death and release");
        Console.WriteLine("PASS expression roundtrip, atomic replacement, invalid data, lifecycle and instance isolation");
        foreach (var suffix in new[] { "", ".bak", ".export.json", ".import.json" })
            File.Delete(library.FilePath+suffix);
        Directory.Delete(Path.GetDirectoryName(library.FilePath));
        Directory.Delete(Path.Combine(directory,"CharacterBridge"));
        Directory.Delete(directory);
    }
}
