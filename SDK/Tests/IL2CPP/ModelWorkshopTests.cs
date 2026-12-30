using CharacterBridge;
using EFT;
using Trader=EFT.Profile.ETraderType;

namespace CharacterBridge.Tests;

internal static class ModelWorkshopTests
{
    static void Require(bool test,string reason)
    {
        if(!test) throw new Exception("Model workshop: "+reason);
    }
    static void Refuses<T>(Action action) where T:Exception
    {
        try { action(); } catch(T) { return; }
        throw new Exception("Expected "+typeof(T).Name);
    }
    static void CheckTraderVisit()
    {
        var window=new StudioPanel.ListWindow();
        window.Reveal(52,8);
        Require(window.First==45,"reveal last channel");
        window.Wheel(-3,45);
        Require(window.First==42,"wheel direction");
        window.Seek(1,45);
        window.Wheel(3,45);
        Require(window.First==45,"end clamp");
        window.Clamp(3,8);
        Require(window.First==0,"short filter");
        window.Wheel(.5f,45);
        Require(window.First==0,"partial wheel");
        window.Wheel(.5f,45);
        Require(window.First==1 && new StudioPanel.ListWindow().First==0,"independent lists");
        window.Reset();
        window.Wheel(-3,45);
        Require(window.First==0,"start clamp");
        var visit=new TraderVisit();
        Require(visit.Pending(0)==null && !visit.Finishing("a",0),"no visit");
        visit.Open("a",100);
        Require(visit.Pending(101)=="a" && !visit.Finishing("a",101),"preload before screen");
        visit.Exit("a",200);
        Require(visit.Pending(201)==null && visit.Finishing("a",201) && !visit.Finishing("b",201),"outgoing actor only");
        Require(!visit.Finishing("a",3200),"bounded exit");
        visit.Open("a",4000);
        visit.Exit("a",4010);
        visit.Open("b",4020);
        Require(!visit.Finishing("a",4021) && visit.Pending(4021)=="b","fast switch");
        Require(visit.Pending(64020)==null,"aborted preload");
        visit.Exit("b",65000);
        visit.Enter();
        Require(visit.Pending(65001)==null && !visit.Finishing("b",65001),"disable resets transition");
        Console.WriteLine("VISIT PASS preload, exit, fast switch, timeout, disable");
    }

    static void CheckBundleEnumeration()
    {
        var bundle=typeof(UnityEngine.AssetBundle);
        var facade=bundle.GetMethod("GetAllLoadedAssetBundles",Type.EmptyTypes);
        var native=bundle.GetMethod("GetAllLoadedAssetBundles_Native",Type.EmptyTypes);
        Require(native!=null && native.ReturnType==typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.AssetBundle>),
            "5.0 loaded bundle array unavailable");
        using var image=Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(ModelWorkshop).Assembly.Location);
        var reader=image.MainModule.GetType("CharacterBridge.OverviewRuntime").Methods.Single(m=>m.Name=="Reference");
        var calls=reader.Body.Instructions.Select(op=>op.Operand).OfType<Mono.Cecil.MethodReference>().ToArray();
        Require(calls.Any(m=>m.DeclaringType.FullName==bundle.FullName && m.Name==native.Name)
            && !calls.Any(m=>m.Name=="GetAllLoadedAssetBundles" || m.Name=="GetEnumerator"),
            "reference pose must not enumerate IL2CPP interfaces");
        Console.WriteLine("HOST INTEROP PASS concrete bundle array, assignable to facade="+
            facade?.ReturnType.IsAssignableFrom(native.ReturnType));
    }

    internal static void Run(string path)
    {
        CheckBundleEnumeration();
        CheckTraderVisit();
        const string bot="ai/eft/assault",vendor="trader/eft/Prapor",model="characterbridge/perlica.bundle";
        const string id="0123456789abcdef01234567";
        var config=Path.Combine(path,"models-test.cfg");
        ModelWorkshop Load()=>new(new BepInEx.Configuration.ConfigFile(config,false){SaveOnConfigSet=false},null,null,_=>{});
        var book=Load();
        Require(book.ShowAIEquipment && ModelWorkshop.IsBoss(WildSpawnType.bossTagilla) &&
            !ModelWorkshop.IsBoss(WildSpawnType.assault),"boss defaults");
        foreach(var slot in Enum.GetValues<EFT.InventoryLogic.EquipmentSlot>())
            Require(AIEquipment.Wearable(slot)==((WorkshopRuntime.SlotBit(slot)&511)!=0),"worn slots "+slot);
        Require(!book.Current.Enabled && book.Current.Limit==1 && !book.HasTraders && !book.HasAI,"defaults");
        Require(book.Resolve(WildSpawnType.assault,null)==bot && book.ResolveTrader(id,Trader.Prapor)==vendor,"native keys");
        Require(book.Targets.Select(t=>t.Key).Distinct().Count()==book.Targets.Length,"distinct catalog");
        book.Save(bot,model);
        Require(!book.HasAI,"inert assignment");
        book.Save(enabled:true,limit:3);
        Require(book.HasAI && !book.HasTraders,"AI only");
        book.Save(vendor,model);
        book=Load();
        Require(book.HasTraders && book.HasAI && book.Current.Limit==3 && book.Current.Rules[vendor]==model,"reload");
        var version=book.Revision;
        var rulesPath=Path.Combine(path,"CharacterBridge","Models.json");
        var text=File.ReadAllText(rulesPath);
        book.ShowAIEquipment=false;
        Require(File.ReadAllText(rulesPath)==text,"gear must not rewrite model assignments");
        Require(version==book.Revision && !Load().ShowAIEquipment,"toggle without rebind");
        book.Save(limit:3);
        Require(!Load().ShowAIEquipment && Load().Current.Rules[vendor]==model,"toggle survives edits");
        const string alternate="characterbridge/daniya.bundle";
        const string boss="ai/eft/bossTagilla";
        Require(ModelWorkshop.Multiple(bot) && !ModelWorkshop.Multiple(boss) && !ModelWorkshop.Multiple(vendor),"pool target scope");
        Refuses<InvalidDataException>(()=>book.SetWeight(vendor,model,1));
        Refuses<InvalidDataException>(()=>book.SetWeight(boss,model,1));
        Refuses<InvalidDataException>(()=>book.SetWeight(bot,model,101));
        Refuses<InvalidDataException>(()=>book.SetWeight(bot,model,-1));
        book.SetWeight(bot,alternate,3);
        var rows=new List<string>();
        Require(book.PoolRows(bot,rows)==4 && rows.SequenceEqual(new[]{model,alternate}),"pool display alternate,3");
        Require(book.Weight(bot,model)==1 && book.Weight(bot,alternate)==3 && Load().Weight(bot,alternate)==3,"single to weighted");
        string backup=Path.Combine(path,"CharacterBridge","Models.json.pre-pools");
        Require(File.Exists(backup) && !File.ReadAllText(backup).Contains("Pools"),"pre-pool backup");
        book=Load();
        Require(book.Pick(bot,0)==model && book.Pick(bot,.25)==alternate && book.Pick(bot,.999999)==alternate,"weight boundaries");
        var firstCount=0;
        for(int n=0;n<10000;n++)if(book.Pick(bot,(n+.5)/10000)==model)firstCount++;
        Require(firstCount==2500 && book.Pick(bot,.42)==Load().Pick(bot,.42),"1:3 distribution and stable roll");
        int beforeWeights=book.Revision;
        book.SetWeight(bot,alternate,8);
        Require(book.PoolRows(bot,rows)==9 && rows.SequenceEqual(new[]{model,alternate}),"pool display alternate,8");
        Require(book.Revision==beforeWeights && Load().Weight(bot,alternate)==8,"weights only keep active rigs");
        double pick=PlayerRoster.ModelRoll(42,100);
        Require(pick>=0 && pick<1 && pick==PlayerRoster.ModelRoll(42,100),"stable spawn roll");
        book.SetWeight(bot,alternate,0);
        Require(book.PoolRows(bot,rows)==1 && rows.Single()==model,"pool display alternate,0");
        Require(!book.Current.Pools.ContainsKey(bot) && book.Pick(bot,.99)==model,"back to single");
        book.SetWeight(bot,model,0);
        Require(book.PoolRows(bot,rows)==0 && rows.Count==0,"pool display model,0");
        Require(!book.Current.Rules.ContainsKey(bot) && book.Pick(bot,0)==null,"remove last");
        book.Save(bot,model);
        File.Delete(backup);
        Console.WriteLine("POOL PASS 2500/7500 strata, reload, single migration, backup, pool removal, invalid weight and scope");
        Refuses<InvalidDataException>(()=>book.Save(limit:7));
        Refuses<InvalidDataException>(()=>book.Save(bot,"../other.bundle"));
        Refuses<InvalidDataException>(()=>book.Save("ai/a/../b",model));
        Require(book.Current.Rules[bot]==model && Load().Current.Limit==3,"invalid write");
        Refuses<ArgumentException>(()=>ModelTargets.RegisterTrader("example","boss","actor","not-id"));
        Refuses<ArgumentException>(()=>ModelTargets.RegisterAI("eft","assault","override",_=>true));
        using(var first=ModelTargets.RegisterAI("sample","guard","Guard",_=>true))
        using(var other=ModelTargets.RegisterTrader("sample","guard","Trader",id.ToUpperInvariant()))
        {
            Refuses<InvalidOperationException>(()=>ModelTargets.RegisterAI("sample","guard","Guard",_=>false));
            book.Refresh();
            Require(book.Resolve(WildSpawnType.assault,null)=="ai/sample/guard","specific AI priority");
            Require(book.ResolveTrader(id,Trader.Prapor)=="trader/sample/guard","specific trader priority");
            book.Save("ai/sample/guard",model);
            using(var second=ModelTargets.RegisterAI("alternative","guard","Guard",_=>true))
            using(var rival=ModelTargets.RegisterTrader("alternative","guard","Trader",id))
            {
                book.Refresh();
                Require(book.Resolve(WildSpawnType.assault,null)==null && book.ResolveTrader(id,Trader.Prapor)==null,"ambiguous targets");
            }
        }
        book.Refresh();
        Require(book.Resolve(WildSpawnType.assault,null)==bot && book.ResolveTrader(id,Trader.Prapor)==vendor,"unregistered");
        Require(book.Targets.Any(t=>t.Key=="ai/sample/guard" && t.Match==null),"missing provider retained");
        using(var broken=ModelTargets.RegisterAI("broken","guard","Guard",_=>throw new Exception("test")))
        {
            book.Refresh();
            Require(book.Resolve(WildSpawnType.assault,null)==null,"broken provider");
        }
        book.Save(vendor);
        Require(!book.HasTraders && book.HasAI,"individual reset");
        var file=Path.Combine(path,"CharacterBridge","Models.json");
        Require(File.Exists(file+".bak"),"backup");
        File.Delete(config);
        File.WriteAllText(file,"{\"Enabled\":true,\"Rules\":{\"ai/eft/bossTagilla\":\"characterbridge/perlica.bundle\"}}");
        book=Load();
        Require(book.Error==null && book.ShowAIEquipment && book.Current.Rules[book.Resolve(WildSpawnType.bossTagilla,null)]==model,"legacy boss assignment");
        Console.WriteLine("BOSS SETTINGS PASS legacy Tagilla, assigned model, worn slots, live switch and reload");
        const string damaged="{\"Enabled\":true,\"Enabled\":false}";
        File.WriteAllText(file,damaged);
        book=Load();
        Require(book.Error!=null && !book.Current.Enabled,"bad config protected");
        Refuses<InvalidDataException>(()=>book.Save(enabled:true));
        Require(File.ReadAllText(file)==damaged,"damaged input preserved");
        File.Delete(file);
        File.Delete(file+".bak");
        Directory.Delete(Path.GetDirectoryName(file));
        Directory.Delete(path);
        Console.WriteLine("MODELS PASS catalog, assignment, persistence, extension conflicts, unload, recovery");
    }
}
