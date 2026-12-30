using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CharacterBridge;

internal sealed partial class StudioPanel
{
    internal ModelWorkshop Models;
    internal Dictionary<string,string> ModelNames;
    bool assigning,merchant=true;
    readonly ListWindow modelList=new(), hostList=new(), poolList=new();
    string poolHost;
    int modelStamp=-1,targetStamp=-1,tabFilter;
    string selectedModel,selectedHost,modelNotice;
    readonly List<string> modelKeys=new();
    readonly List<ModelTargets.Target> modelHosts=new();
    const int ModelRows=11;
    static readonly string[] Filters=["全部","Boss","随从","扩展","已分配"];
    void ModelHome(bool open)
    {
        CommitNumber();CancelInput();
        searchFocused=false;
        assigning=open;
        modelStamp=targetStamp=-1;
        modelNotice=null;
        if(!open)Filter();
    }
    string ModelName(string key)
    {
        if(key==null)return "原生外观";
        string id=key[16..^7];
        return ModelNames.GetValueOrDefault(id,id);
    }
    void ReadChoices()
    {
        var catalog=Models.Catalog;
        if(modelStamp!=catalog.Revision)
        {
            modelStamp=catalog.Revision;
            modelKeys.Clear();
            var rows=catalog.Entries();
            while(rows.MoveNext())if(rows.Current.Value.Ready && RoleDiscovery.RoleKey(rows.Current.Key))modelKeys.Add(rows.Current.Key);
            modelKeys.Sort(StringComparer.Ordinal);
            if(!modelKeys.Contains(selectedModel))selectedModel=modelKeys.FirstOrDefault();
            modelList.Reveal(modelKeys.IndexOf(selectedModel),ModelRows);
        }
        if(targetStamp==Models.Revision)return;
        targetStamp=Models.Revision;
        modelHosts.Clear();
        foreach(var row in Models.Targets)
        {
            if(row.Merchant!=merchant)continue;
            bool show=tabFilter switch {
                1=>row.Key.StartsWith("ai/eft/boss",StringComparison.Ordinal),
                2=>row.Key.StartsWith("ai/eft/follower",StringComparison.Ordinal),
                3=>!row.Key.Contains("/eft/",StringComparison.Ordinal),
                4=>Models.Current.Rules.ContainsKey(row.Key),
                _=>true
            };
            if(show) modelHosts.Add(row);
        }
        if(!modelHosts.Exists(t=>t.Key==selectedHost))
        {
            hostList.Clamp(modelHosts.Count,ModelRows);
            selectedHost=modelHosts.Count==0?null:modelHosts[hostList.First].Key;
        }
        if(hostList.First==0)hostList.Reveal(modelHosts.FindIndex(t=>t.Key==selectedHost),ModelRows);
    }
    void SetModelWeight(string key,int weight)
    {
        try{Models.SetWeight(selectedHost,key,weight);modelNotice=weight==0?"已从随机池移除":"权重已保存";}
        catch(Exception e){modelNotice="保存失败 · "+e.Message;}
    }
    void SaveModel(string key=null,string model=null,bool? enabled=null,int? limit=null,bool? showAIEquipment=null)
    {
        try
        {
            if(showAIEquipment.HasValue)Models.ShowAIEquipment=showAIEquipment.Value;
            else Models.Save(key,model,enabled,limit);
            modelNotice=key==null?"设置已保存":model==null?"已恢复原生外观":"分配已保存";
        }
        catch(Exception ex){modelNotice="保存失败 · "+ex.Message;}
    }
    const int PoolRows=6;
    readonly List<string> poolKeys=new();
    void DrawPool(string assigned)
    {
        int total=Models.PoolRows(selectedHost,poolKeys);
        Text(R(628,156,165,28),"随机池  ·  "+poolKeys.Count,Mint,14);
        Hint(R(628,156,165,28),"比例按可用模型的权重计算。修改权重只影响后续分配。");
        if(selectedModel!=null && Models.Weight(selectedHost,selectedModel)==0)
        {
            if(Button(R(795,155,153,28),"加入 "+ModelName(selectedModel),true))
            {
                SetModelWeight(selectedModel,1);
                if(Models.Weight(selectedHost,selectedModel)>0)
                {
                    poolList.Reveal(poolKeys.Count,PoolRows);
                    return;
                }
            }
            Hint(R(795,155,153,28),"将 "+ModelName(selectedModel)+" 加入随机池，初始权重为 1。");
        }
        int first=ListStart(poolList,R(628,192,326,216),poolKeys.Count,PoolRows);
        if(poolKeys.Count==0)Text(R(630,206,310,34),"未分配  ·  使用原生外观",Soft);
        for(int i=first;i<Math.Min(first+PoolRows,poolKeys.Count);i++)
        {
            string key=poolKeys[i];
            int weight=Models.Weight(selectedHost,key);
            bool available=Models.Catalog.TryVerified(key,out _);
            int y=192+(i-first)*36;
            string name=ModelName(key);
            Box(R(628,y,312,32),selectedModel==key?Active:Card,5);
            Text(R(634,y,91,32),name,available?White:Amber,13);
            Text(R(725,y,54,32),available && total>0?$"{100f*weight/total:0.#}%":"缺失",
                available?Mint:Amber,12,TextAnchor.MiddleRight);
            Text(R(816,y,36,32),weight.ToString(),White,14,TextAnchor.MiddleCenter);
            Hint(R(628,y,153,32),available?name+"  ·  权重 "+weight+" / "+total+"，按比例随机抽取。":name+" 的角色包不可用，暂不参与抽取。");
            if(Button(R(785,y+2,30,28),"−") && weight>1)SetModelWeight(key,weight-1);
            if(Button(R(853,y+2,30,28),"+") && weight<100)SetModelWeight(key,weight+1);
            Hint(R(784,y,100,32),"调整 "+name+" 的权重，范围 1 至 100。");
            if(Button(R(887,y+2,52,28),"移除"))SetModelWeight(key,0);
            Hint(R(887,y,52,32),"仅从当前随机池中移除 "+name+"。");
        }
        if(assigned!=null && Button(R(628,417,320,32),"清空随机池，恢复原生"))SaveModel(selectedHost);
    }
    void DrawModels()
    {
        var book=Models.Current;
        Text(R(22,12,324,44),"模型工坊",Mint,22,TextAnchor.MiddleLeft,true);
        if(Button(R(588,18,181,34),book.Enabled?"模型替换   开":"模型替换   关",book.Enabled))SaveModel(enabled:!book.Enabled);
        Hint(R(588,18,181,34),"关闭替换会保留已保存的分配。");
        if(Button(R(783,18,177,34),"返回角色工坊")){ModelHome(false);return;}
        Box(R(14,74,249,573),Rail,10);
        Box(R(271,74,332,573),Rail,10);
        Text(R(27,86,211,38),"可用模型",White,17,TextAnchor.MiddleLeft,true);
        for(int i=0;i<2;i++)
        {
            bool trader=i==0;
            var tab=R(284+i*155,87,150,35);
            if(Button(tab,trader?"访问商人":"战局 AI",merchant==trader) && merchant!=trader)
            {merchant=trader;tabFilter=0;selectedHost=null;targetStamp=-1;modelNotice=null;hostList.Reset();}
            Hint(tab,trader?"仅支持访问时的实时 3D 商人。骨架不兼容时保留原生外观。":"Boss 单选，其他 AI 支持按权重随机。");
        }
        for(int i=0;i<Filters.Length;i++)
        {
            if(merchant && i is 1 or 2)continue;
            int column=merchant && i>=3?i-2:i;
            if(Button(R(283+column*(merchant?103:62),132,merchant?99:58,29),Filters[i],tabFilter==i) && tabFilter!=i)
            {tabFilter=i;targetStamp=-1;modelNotice=null;hostList.Reset();}
        }
        ReadChoices();
        Text(R(27,130,215,30),modelKeys.Count+" 个角色包",Soft,13);
        Hint(R(25,87,226,74),"只显示通过校验的角色包。选择模型后，在右侧分配或加入随机池。");
        if(modelKeys.Count==0)Text(R(27,190,222,33),"等待角色包加载…",Soft);
        if(modelHosts.Count==0)Text(R(288,190,288,33),"没有符合条件的目标",Soft);
        int m0=ListStart(modelList,R(23,171,233,452),modelKeys.Count,ModelRows);
        int t0=ListStart(hostList,R(281,171,316,452),modelHosts.Count,ModelRows);
        for(int i=0;i<ModelRows;i++)
        {
            int y=173+41*i, m=m0+i,t=t0+i;
            if(m<modelKeys.Count)
            {
                string key=modelKeys[m];
                var model=R(25,y,217,36);
                string name=ModelName(key);
                bool inPool=ModelWorkshop.Multiple(selectedHost) && Models.Weight(selectedHost,key)>0;
                if(Button(model,name,key==selectedModel)){selectedModel=key;modelNotice=null;}
                if(inPool)Box(R(32,y+15,6,6),Mint,3,true);
                Hint(model,name+(inPool?"  ·  已在当前随机池中":""));
            }
            if(t<modelHosts.Count)
            {
                var row=modelHosts[t];
                var rect=R(282,y,301,36);
                bool chosen=selectedHost==row.Key;
                Box(rect,chosen?Active:Over(rect)?Hover:Card);
                Text(R(291,y,182,36),row.Title,chosen?Mint:White,14);
                string mapped=book.Rules.GetValueOrDefault(row.Key);
                string summary=book.Pools.TryGetValue(row.Key,out var pool) && pool.Count>1?pool.Count+" 个模型":ModelName(mapped);
                Text(R(476,y,99,36),mapped==null?"原生":summary,mapped==null?Soft:Mint,13,TextAnchor.MiddleRight);
                if(Hit(rect)){selectedHost=row.Key;modelNotice=null;}
                Hint(rect,row.Title+"  ·  "+row.Key);
            }
        }
        if(poolHost!=selectedHost){poolHost=selectedHost;poolList.Reset();}
        var target=modelHosts.Find(t=>t.Key==selectedHost);
        string assigned=target==null?null:book.Rules.GetValueOrDefault(target.Key);
        Text(R(628,83,320,34),"外观分配",Mint,18,TextAnchor.MiddleLeft,true);
        Text(R(628,117,320,33),target?.Title??"请先选择目标",White,16);
        if(target!=null)Hint(R(628,117,320,33),target.Title+"  ·  "+selectedHost);
        if(ModelWorkshop.Multiple(selectedHost))DrawPool(assigned);
        else if(target!=null)
        {
            Text(R(628,175,320,32),"当前   "+ModelName(assigned),Soft);
            if(assigned!=null && !modelKeys.Contains(assigned))Text(R(628,210,320,25),"角色包缺失，保留原生",Amber,13);
            if(selectedModel!=null && Button(R(628,252,320,42),"使用 "+ModelName(selectedModel),true))
                SaveModel(selectedHost,selectedModel);
            if(assigned!=null && Button(R(628,307,320,35),"恢复原生外观"))SaveModel(selectedHost);
            Hint(R(628,249,320,96),merchant?"分配会自动保存。若未刷新，请重新进入访问界面。":"此目标固定使用一个模型。");
        }
        Box(R(628,465,320,1),Track);
        if(!merchant)
        {
            Text(R(628,481,175,36),"AI 绑定上限",White);
            if(Button(R(808,481,38,34),"−") && book.Limit>1)SaveModel(limit:book.Limit-1);
            Text(R(849,481,57,34),book.Limit.ToString(),Mint,15,TextAnchor.MiddleCenter);
            if(Button(R(909,481,38,34),"+") && book.Limit<6)SaveModel(limit:book.Limit+1);
            Hint(R(628,481,320,36),"同时替换的 AI 数量上限。上限越高，渲染开销可能越大。");
            if(Button(R(628,530,320,36),Models.ShowAIEquipment?"显示 AI 原装备    开":"显示 AI 原装备    关",Models.ShowAIEquipment))
                SaveModel(showAIEquipment:!Models.ShowAIEquipment);
            Hint(R(628,530,320,36),"适用于所有替换的 AI。隐藏穿戴装备仍会保留武器、防护效果和掉落。");
        }
        Text(R(628,588,320,30),book.Rules.Count+" 条分配   ·   已绑定 "+Models.Bound+" 个模型",Soft);
        Box(R(22,658,937,1),Track);
        string status=Models.Error??modelNotice??(merchant?Models.Probe?.VisitStatus:null)??Models.Status??"设置自动保存";
        Text(R(23,665,921,35),status,Models.Error!=null?Amber:Soft,13);
        Hint(R(23,665,921,35),Models.Error??Models.Status??status);
    }
}
