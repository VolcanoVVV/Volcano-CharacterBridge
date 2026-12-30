using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CharacterBridge;

// The editor uses the workshop's existing DPI, IME, pointer capture and font.
// Saved rules and preview drafts have separate lifetimes.
internal sealed partial class StudioPanel
{
    internal Dictionary<string,ExpressionLibrary> Libraries;
    ExpressionLibrary editor;
    ExpressionBook draft;
    ExpressionPreset selectedPreset;
    readonly ListWindow presetsList=new(), channelsList=new(), statesList=new();
    int condition;
    string expressionDrag, section, message, confirm;
    bool expressionTyping, modified, compare;
    Dictionary<string,float> undo;
    void Remember()=>undo=new(selectedPreset.Channels);
    void StopSimulation()
    {
        editor.Simulation=null;
        editor.SimulatedPreset=null;
    }
    readonly List<FacePose.Channel> visibleChannels = new();
    readonly List<string> sections = new();
    static string[] Actions=>ExpressionBook.Actions;
    const int StateWidth=136, PreviewWidth=378, EditorExtra=StateWidth+PreviewWidth;
    readonly List<Row> manualRows=new(), roleManual=new();
    bool manual, nodes;
    internal ExpressionLibrary EditingLibrary => editor;
    void CollectManual()
    {
        roleManual.Clear();
        foreach (var row in manualRows) if (row.scope==page) roleManual.Add(row);
        roleManual.Sort(Compare);
    }
    void SetManual(bool enabled)
    {
        CommitNumber();
        CancelInput();
        StopSimulation();
        expressionTyping=false;
        manual=enabled;
        if (manual) nodes=false;
        compare=false;
        editor.Preview=enabled?null:selectedPreset;
        goal=scroll=0;
    }
    const int ChannelRows=8, PresetRows=10, StateRows=9;

    void EnterEditor(ExpressionLibrary library)
    {
        CommitNumber();
        CancelInput();
        search="";
        editor=library;
        modified=compare=nodes=manual=false;
        CollectManual();
        library.View.Open();
        confirm=null;
        message=library.Error;
        sections.Clear();
        sections.Add("全部");
        foreach (var c in library.Source.channels) if (!sections.Contains(c.group)) sections.Add(c.group);
        section="全部";
        condition=0;
        statesList.Reset();
        LoadBook(library.Copy(library.Current));
    }

    void LoadBook(ExpressionBook next)
    {
        draft=next;
        if (draft.Presets.Count==0) draft.Presets.Add(NewPreset());
        SelectPreset(draft.Presets[0]);
    }

    static ExpressionPreset NewPreset()=>new() { Id=Guid.NewGuid().ToString("N"), Name="新表情" };
    void SelectPreset(ExpressionPreset next)
    {
        undo=null;
        StopSimulation();
        selectedPreset=next;
        presetsList.Reveal(draft.Presets.IndexOf(next),PresetRows);
        confirm=null;
        expressionTyping=false;
        compare=false;
        clearFocus=true;
        if (manual) SetManual(false);
        editor.Preview=next;
        FilterChannels();
    }

    void FilterChannels()
    {
        channelsList.Reset();
        visibleChannels.Clear();
        foreach (var c in editor.Source.channels)
            if (section=="全部" || c.group==section) visibleChannels.Add(c);
    }

    void Touch()
    {
        modified=true;
        if (compare) { compare=false; editor.Preview=selectedPreset; }
        StopSimulation();
        confirm=message=null;
    }
    bool Confirm(string action,string text)
    {
        if (confirm==action) { confirm=message=null; return true; }
        confirm=action;
        message=text+"，再次点击确认";
        return false;
    }
    void ExitEditor(bool force=false)
    {
        if (editor==null) return;
        if (!force && modified && !Confirm("leave","放弃未保存的修改")) return;
        StopSimulation();
        CommitNumber();
        editor.Preview=null;
        editor.View.Close();
        editor=null;
        draft=null;
        selectedPreset=null;
        visibleChannels.Clear();
        expressionTyping=false;
        CancelInput();
        Filter();
    }
    void AddPreset(bool copy)
    {
        if (draft.Presets.Count>=ExpressionBook.Limit) { message="最多保存 32 个预设"; return; }
        var next=NewPreset();
        if (copy)
        {
            next.Name=selectedPreset.Name.Length<=19?selectedPreset.Name+" 副本":"表情副本";
            next.Channels=new(selectedPreset.Channels);
        }
        draft.Presets.Add(next);
        SelectPreset(next);
        Touch();
    }

    void LibraryAction(string action)
    {
        try
        {
            if (action=="save")
            {
                editor.Save(draft);
                modified=false;
                message="已保存，规则将在下一帧更新";
            }
            if (action=="export")
            {
                editor.Save(draft,true);
                message="已导出到 "+editor.Role+".json.export.json";
            }
            if (action=="import" || action=="examples")
            {
                if (!Confirm(action,"替换整份草稿，保存后才会生效")) return;
                LoadBook(action=="examples"?editor.Examples():editor.Import());
                Touch();
                message="已载入草稿，请检查规则和自动触发开关";
            }
            confirm=null;
        }
        catch (Exception ex) { message="操作未完成 · "+ex.Message; }
    }

    void DrawEditor()
    {
        if (!Libraries.TryGetValue(page,out var current) || current!=editor) { ExitEditor(true); return; }
        Box(R(0,0,208,PanelHeight),Rail,12);
        Text(R(20,12,185,42),"表情工坊",Mint,21,TextAnchor.MiddleLeft,true);
        Text(R(20,51,175,26),page+"  ·  "+editor.Keys.Count+" 个通道",Soft,13);
        if (Button(R(18,87,82,32),"新建")) AddPreset(false);
        if (Button(R(107,87,82,32),"复制")) AddPreset(true);
        Hint(R(18,87,171,32),"新建空白预设，或复制当前预设的通道值。");
        int first=ListStart(presetsList,R(12,130,187,393),draft.Presets.Count,PresetRows);
        for (int i=0;i<PresetRows;i++)
        {
            int index=first+i;
            if (index>=draft.Presets.Count) break;
            var item=draft.Presets[index];
            var row=R(14,134+i*39,171,34);
            if (Button(row,item.Name,selectedPreset==item)) SelectPreset(item);
            if (Over(row)) help=item.Name+" · "+item.Channels.Count+" 项";
        }
        Hint(R(18,536,171,32),"恢复当前角色的示例表情库，保存后生效。");
        if (Button(R(18,536,171,32),"恢复示例库")) LibraryAction("examples");
        if (Button(R(18,576,82,32),"导入")) LibraryAction("import");
        if (Button(R(107,576,82,32),"导出")) LibraryAction("export");
        if (Over(R(18,576,171,32))) help="配置目录 CharacterBridge/Expressions/"+editor.Role+".json.import.json   ·   导出为 .json.export.json";
        if (Button(R(18,624,171,34),"删除当前预设"))
        {
            int refs=draft.Rules.Count(r=>r.Preset==selectedPreset.Id);
            if (Confirm("delete","删除预设和 "+refs+" 条规则"))
            {
                draft.Rules.RemoveAll(r=>r.Preset==selectedPreset.Id);
                draft.Presets.Remove(selectedPreset);
                LoadBook(draft);
                Touch();
            }
        }
        DrawStates();
        DrawFaceView();
        GUI.BeginGroup(R(StateWidth,0,983,PanelHeight));
        try { DrawCenter(); } finally { GUI.EndGroup(); }
    }

    void DrawStates()
    {
        Box(R(214,0,StateWidth-6,PanelHeight),Rail,9);
        Text(R(229,16,107,35),"角色状态",Mint,17,TextAnchor.MiddleLeft,true);
        Hint(R(218,10,122,53),"圆点表示已绑定预设，绿色圆点表示绑定了当前预设。");
        int first=ListStart(statesList,R(220,74,125,468),Actions.Length,StateRows);
        for(int i=first;i<Math.Min(first+StateRows,Actions.Length);i++)
        {
            var rect=R(222,76+52*(i-first),Actions.Length>StateRows?110:114,43);
            var key=ExpressionBook.Events[i];
            var rule=draft.Rules.Find(r=>r.When==key);
            if(Button(rect,Actions[i],condition==i))
            {
                StopSimulation();
                condition=i;
                confirm=message=null;
                if (manual) SetManual(false);
                if (rule!=null) SelectPreset(draft.Presets.Find(p=>p.Id==rule.Preset));
            }
            if(rule!=null) Box(R(rect.x+9,rect.y+19,6,6),rule.Preset==selectedPreset.Id?Mint:Soft,3,true);
            if(Over(rect)) help=key switch {
                "lowHealth"=>"总生命值 ≤ 30%", "bleeding"=>"轻度或重度流血", "stunned"=>"震撼或脑震荡效果生效期间",
                "dead"=>"只在死亡后仍保留玩家模型与健康控制器时有效，尸体换模后停止",
                "exhausted"=>"体力耗尽",
                "holdBreath"=>"实际屏息期间触发，可与瞄准叠加。",
                "reload"=>"枪械正在装填，切枪或中断时释放。",
                "malfunction"=>"当前枪械处于故障状态，排除故障或切枪后释放。",
                "panting"=>"急促呼吸期间生效，停下冲刺后可能仍会持续。",
                "pain"=>"疼痛效果存在且未检测到止痛或疼痛抑制时生效。",
                "fracture"=>"存在骨折时生效。止痛不等于骨折治愈。",
                "lightBleeding"=>"轻度出血，和通用流血状态可以同时生效。",
                "heavyBleeding"=>"重度出血，和通用流血状态可以同时生效。",
                "dehydration"=>"脱水效果生效期间。",
                "starving"=>"能量耗尽触发饥饿效果，和冲刺力竭分开。",
                "tremor"=>"存在震颤效果时触发。",
                "intoxication"=>"中毒效果生效期间。",
                "tunnelVision"=>"隧道视野效果生效期间。",
                "prone"=>"处于卧姿时持续触发。",
                "lean"=>"左右倾斜时触发，回正后释放。",
                "mounted"=>"武器实际架稳时触发，仅展开脚架不会触发。", _=>"选择状态后可绑定预设或试播"
            };
        }
        Text(R(224,582,112,29),"已绑定  "+draft.Rules.Count+" / "+Actions.Length,Soft,13,TextAnchor.MiddleCenter);
        Text(R(224,615,112,28),draft.Enabled?"自动触发开启":"自动触发关闭",draft.Enabled?Mint:Soft,13,TextAnchor.MiddleCenter);
    }

    void DrawCenter()
    {
        if (Button(R(226,16,98,34),modified?"预设  •":"编辑预设",!manual) && manual) SetManual(false);
        if (Button(R(331,16,100,34),"手动参数",manual) && !manual) SetManual(true);
        if (!manual && Button(R(441,16,118,34),compare?"查看草稿":"对比原表情",compare))
        {
            StopSimulation();
            compare=!compare;
            editor.Preview=compare?null:selectedPreset;
        }
        if (Button(R(568,16,144,34),draft.Enabled?"自动触发   开":"自动触发   关",draft.Enabled))
        { draft.Enabled=!draft.Enabled; Touch(); }
        if (Button(R(721,16,115,34),"保存全部",true)) LibraryAction("save");
        if (Button(R(846,16,116,34),"返回角色工坊")) { ExitEditor(); return; }

        if (manual)
        {
            Text(R(226,63,730,34),"默认表情  ·  自动保存",Mint,14);
            Hint(R(226,63,730,34),"手动调整写入角色配置，预设草稿单独保存。");
            Rows(R(226,108,736,548),roleManual);
            DrawFooter();
            return;
        }
        Box(R(226,64,242,34),Card);
        GUI.SetNextControlName("CB.Expression.Name");
        var name=GUI.TextField(R(230,64,233,34),selectedPreset.Name,24,field);
        expressionTyping=GUI.GetNameOfFocusedControl()=="CB.Expression.Name";
        if (name!=selectedPreset.Name) { selectedPreset.Name=name; Touch(); }
        if (Button(R(477,64,100,34),"捕获手动值") && Confirm("capture","用非零手动滑块替换当前通道"))
        {
            Remember();
            selectedPreset.Channels.Clear();
            foreach (var c in editor.Source.channels) if (c.value>0) selectedPreset.Channels[c.key]=c.value;
            Touch();
        }
        if (Button(R(585,64,88,34),"清空") && Confirm("clear","释放当前预设的全部通道"))
        { Remember(); selectedPreset.Channels.Clear(); Touch(); }
        if (Button(R(681,64,78,34),"撤销",undo!=null) && undo!=null)
        {
            selectedPreset.Channels=undo;
            undo=null;
            Touch();
        }
        string state=editor.Simulation!=null?"规则试播":compare?"原表情":"草稿预览";
        Text(R(765,64,196,34),"接管 "+selectedPreset.Channels.Count+" 项   ·   "+state,Mint,14,TextAnchor.MiddleRight);
        for (int i=0;i<sections.Count;i++)
            if (Button(R(226+79*i,110,73,29),sections[i],section==sections[i]))
            { section=sections[i]; FilterChannels(); }
        Hint(R(226,16,333,34),"手动参数控制默认表情。编辑预设时，可切换原表情进行对比。");
        Hint(R(568,16,144,34),"保存后，战局会根据角色状态切换已绑定的表情。");
        Hint(R(721,16,115,34),"保存全部预设和绑定规则。右侧预览会实时显示草稿。");
        Hint(R(477,64,100,34),"将手动参数中大于零的值复制到当前预设。");
        Hint(R(585,64,88,34),"让所有通道恢复继承。");
        Hint(R(681,64,78,34),"撤销上一次通道修改。");
        int first=ListStart(channelsList,R(226,147,738,328),visibleChannels.Count,ChannelRows);
        Text(R(844,110,114,29),visibleChannels.Count+" 项",Soft,13,TextAnchor.MiddleRight);
        for (int i=0;i<ChannelRows;i++)
        {
            int index=first+i;
            if (index>=visibleChannels.Count) break;
            var c=visibleChannels[index];
            int y=149+41*i;
            bool owned=selectedPreset.Channels.TryGetValue(c.key,out var value);
            Box(R(226,y,722,37),owned?Active:Card);
            if (Button(R(233,y+4,57,29),owned?"接管":"继承",owned))
            {
                Remember();
                if (owned) selectedPreset.Channels.Remove(c.key);
                else selectedPreset.Channels[c.key]=c.value;
                Touch();
            }
            Text(R(305,y,172,37),c.title,White);
            if (Over(R(226,y,244,37))) help=c.title+"  ·  "+c.key+"\n继承会保留下层表情。接管后设为 0% 可将此项归零。";
            if(c.group=="特效"&&Over(R(226,y,244,37)))help=c.key switch {
                "upperShadow"=>"压暗上半脸，阴影跟随头部转动。建议从 40% 开始调整。",
                "emptyIris"=>"逐渐覆盖原虹膜及高光。100% 时显示纯渐变，要求角色包有可识别的虹膜。",
                _=>"0% 自动匹配左右眼原色。调高可手动指定色相，约 13% 为紫色。"
            };
            var bar=R(481,y+3,360,30);
            if (!owned) value=c.value;
            if (Hit(bar)||Moving&&expressionDrag==c.key)
            {
                if (expressionDrag!=c.key) Remember();
                expressionDrag=c.key;
                value=Mathf.Round(Mathf.InverseLerp(bar.x,bar.xMax,ev.mousePosition.x)*100)*.01f;
                selectedPreset.Channels[c.key]=value;
                Touch();
            }
            Bar(bar,value);
            Text(R(852,y,53,37),c.key=="irisHue"&&value<=0?"自动":Mathf.RoundToInt(value*100)+"%",owned?Mint:Soft,13,TextAnchor.MiddleRight);
            Hint(R(912,y+4,32,29),"恢复继承");
            if (Button(R(912,y+4,32,29),"↺")) { Remember(); selectedPreset.Channels.Remove(c.key); Touch(); }
        }
        DrawCondition();
        DrawFooter();
    }
    void DrawFooter()
    {
        Box(R(224,665,738,1),Track);
        string status=message??editor.Error??(editor.ShotUnavailable?"开火事件不可用":
            manual?"手动参数已自动保存":modified?"有未保存的修改":"已保存");
        Text(R(224,671,724,34),status,message!=null||editor.Error!=null?Amber:Soft,13);
        Hint(R(224,671,724,34),message??editor.Error??("草稿仅用于预览，保存后应用到战局。已收到 "+editor.Shots+" 次开火事件。"));
    }

    void DrawCondition()
    {
        Text(R(226,483,430,32),"状态规则   /   "+Actions[condition],White,16,TextAnchor.MiddleLeft,true);
        var key=ExpressionBook.Events[condition];
        var rule=draft.Rules.Find(r=>r.When==key);
        var target=draft.Presets.Find(p=>p.Id==rule?.Preset);
        Text(R(226,521,436,33),target==null?"未绑定":Actions[condition]+"  →  "+target.Name,Mint);
        if (Button(R(672,483,178,32),"绑定当前表情",target==selectedPreset))
        {
            if (rule==null) draft.Rules.Add(ExpressionBook.Rule(key,selectedPreset.Id));
            else rule.Preset=selectedPreset.Id;
            Touch();
            return;
        }
        if (Button(R(857,483,105,32),"解绑") && rule!=null) { draft.Rules.Remove(rule); Touch(); return; }
        Hint(R(672,483,178,32),"将当前预设用于此状态。绑定后可调整淡入、保持、淡出时间和优先级。");
        if (rule==null) return;
        if (target!=selectedPreset && Button(R(672,522,178,29),"编辑绑定的表情")) SelectPreset(target);
        if (Button(R(857,522,105,29),editor.Simulation==null?"试播":"停止试播",editor.Simulation!=null))
        {
            if (editor.Simulation!=null) StopSimulation();
            else
            {
                editor.SimulatedPreset=target;
                editor.Simulation=new ExpressionRule { When=key, Preset=rule.Preset, InMs=rule.InMs,
                    HoldMs=rule.HoldMs, OutMs=rule.OutMs, Priority=rule.Priority };
            }
        }
        rule.InMs=Parameter(226,562,"淡入",rule.InMs,3000);
        rule.HoldMs=Parameter(603,562,"保持",rule.HoldMs,3000);
        rule.OutMs=Parameter(226,610,"淡出",rule.OutMs,3000);
        rule.Priority=Parameter(603,610,"优先级",rule.Priority,100);
        if (Over(R(226,556,736,101))) help="仅接管选中的通道。优先级越高越靠后叠加，同级按绑定顺序。时间单位为毫秒。";
    }
    int Parameter(int x,int y,string caption,int value,int max)
    {
        Text(R(x,y,72,32),caption,Soft);
        var bar=R(x+75,y,198,32);
        if (Hit(bar)||Moving&&expressionDrag==caption)
        {
            expressionDrag=caption;
            value=Mathf.RoundToInt(Mathf.InverseLerp(bar.x,bar.xMax,ev.mousePosition.x)*max);
            Touch();
        }
        Bar(bar,(float)value/max);
        Text(R(x+284,y,72,32),value+(max==100?"":" ms"),White,13,TextAnchor.MiddleRight);
        return value;
    }
}
