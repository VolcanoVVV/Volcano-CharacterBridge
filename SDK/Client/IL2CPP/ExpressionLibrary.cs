using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CharacterBridge;

// Local data only. The path always comes from a verified role ID, never from incoming JSON.
internal sealed class ExpressionPreset
{
    public string Id { get; set; }
    public string Name { get; set; }
    public Dictionary<string,float> Channels { get; set; } = new();
}

internal sealed class ExpressionRule
{
    public string When { get; set; }
    public string Preset { get; set; }
    public int Priority { get; set; }
    public int InMs { get; set; } = 120;
    public int OutMs { get; set; } = 180;
    public int HoldMs { get; set; }
}

internal sealed class ExpressionBook
{
    public int Version { get; set; } = 1;
    public string RoleId { get; set; }
    public bool Enabled { get; set; }
    public List<ExpressionPreset> Presets { get; set; } = new();
    public List<ExpressionRule> Rules { get; set; } = new();
    internal const int Limit = 32;
    internal static readonly string[] Actions = ["瞄准","开火","冲刺","受击","流血","震撼","低血量","力竭","死亡",
        "屏息","换弹","枪械故障","喘息","疼痛","骨折","轻出血","重出血","脱水","饥饿","震颤","中毒","视野收窄","趴下","侧身","架枪"];
    internal static readonly string[] Events = ["aiming","shot","sprinting","hurt","bleeding","stunned","lowHealth","exhausted","dead",
        "holdBreath","reload","malfunction","panting","pain","fracture","lightBleeding","heavyBleeding","dehydration","starving","tremor","intoxication","tunnelVision","prone","lean","mounted"];
    internal static ExpressionRule Rule(string key,string id) => key switch {
        "shot" => new() { When=key, Preset=id, Priority=30, InMs=45, HoldMs=120, OutMs=220 },
        "hurt" => new() { When=key, Preset=id, Priority=40, InMs=40, HoldMs=210, OutMs=330 },
        "sprinting" => new() { When=key, Preset=id, Priority=20 },
        "holdBreath" => new() { When=key, Preset=id, Priority=18, InMs=140, OutMs=220 },
        "malfunction" => new() { When=key, Preset=id, Priority=32, InMs=65, OutMs=240 },
        "heavyBleeding" or "pain" or "fracture" => new() { When=key, Preset=id, Priority=19, InMs=180, OutMs=320 },
        "dead" => new() { When=key, Preset=id, Priority=100, InMs=0, OutMs=0 },
        "stunned" => new() { When=key, Preset=id, Priority=50, InMs=60, OutMs=450 },
        "bleeding" or "lowHealth" or "exhausted" => new() { When=key, Preset=id, Priority=15, InMs=260, OutMs=400 },
        _ => new() { When=key, Preset=id, Priority=10 }
    };

    internal static bool Key(string s) => s is { Length: > 0 and <= 48 } &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    internal void Validate(string role, HashSet<string> available)
    {
        if (Version != 1 || RoleId != role || !Key(role) || Presets == null || Rules == null ||
            Presets.Count > Limit || Rules.Count > Events.Length) throw new InvalidDataException("版本、角色或数量不匹配");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in Presets)
        {
            if (p == null || !Key(p.Id) || !ids.Add(p.Id) || string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.Length > 24 || p.Name.Any(char.IsControl) || p.Channels == null)
                throw new InvalidDataException("预设名称、ID 或通道格式错误");
            foreach (var (key, value) in p.Channels)
                if (!available.Contains(key) || !float.IsFinite(value) || value < 0 || value > 1)
                    throw new InvalidDataException("模型不支持该通道或权重越界 · " + key);
        }
        var seen = new HashSet<string>();
        foreach (var r in Rules)
        {
            if (r == null || Array.IndexOf(Events,r.When) < 0 || !seen.Add(r.When) || !ids.Contains(r.Preset) ||
                r.Priority is < 0 or > 100 || r.InMs is < 0 or > 3000 || r.OutMs is < 0 or > 3000 ||
                r.HoldMs is < 0 or > 3000 || Presets.Find(p=>p.Id==r.Preset).Channels.Count == 0)
                throw new InvalidDataException("规则重复、引用空预设或时间超出范围");
        }
    }

    internal static ExpressionBook Examples(string role, HashSet<string> keys)
    {
        var book = new ExpressionBook { RoleId=role };
        FacePose.Examples(keys, (id,name,trigger,channels) =>
        {
            book.Presets.Add(new ExpressionPreset { Id=id,Name=name,Channels=channels });
            if (trigger != null) book.Rules.Add(Rule(trigger,id));
        });
        if (keys.Contains("upperShadow"))
            book.Presets.Add(new ExpressionPreset{ Id="shade",Name="阴沉",Channels=new(){["upperShadow"]=.72f} });
        if (keys.Contains("emptyIris") && keys.Contains("irisHue"))
            book.Presets.Add(new ExpressionPreset{ Id="vacant",Name="失神",Channels=new(){["emptyIris"]=1,["irisHue"]=0} });
        return book;
    }
}

internal sealed class ExpressionLibrary
{
    const int MaxBytes = 128*1024;
    static readonly JsonSerializerOptions Format = new() {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase, WriteIndented=true, MaxDepth=8,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties=false
    };
    internal readonly string Role, FilePath, AssetKey;
    internal readonly HashSet<string> Keys;
    internal FacePose Source;
    internal ExpressionBook Current { get; private set; }
    internal string Error { get; private set; }
    internal readonly ExpressionView View=new();
    internal ExpressionPreset Preview;
    internal ExpressionRule Simulation;
    internal ExpressionPreset SimulatedPreset;
    internal bool ShotUnavailable;
    internal int Shots;
    internal ExpressionLibrary(string config, string id, FacePose face, Action<string> log)
    {
        if (!ExpressionBook.Key(id)) throw new InvalidDataException("Invalid role key");
        Role=id;
        AssetKey=CharacterAsset.Key(id);
        Source=face;
        Keys=face.channels.Select(c=>c.key).ToHashSet(StringComparer.Ordinal);
        FilePath=Path.Combine(config,"CharacterBridge","Expressions",id+".json");
        Current=Examples();
        if (File.Exists(FilePath))
        {
            try { Current=Read(FilePath); }
            catch (Exception ex) { Error="读取失败，已停用并保护原文件"; log?.Invoke($"Expression library {id}: {ex.Message}"); }
        }
        log?.Invoke($"Expression workshop {id}: channels={Keys.Count}, presets={Current.Presets.Count}, enabled={Current.Enabled}");
    }

    internal ExpressionBook Examples()=>ExpressionBook.Examples(Role,Keys);
    internal ExpressionBook Copy(ExpressionBook source)=>Parse(JsonSerializer.SerializeToUtf8Bytes(source,Format));
    ExpressionBook Parse(byte[] bytes)
    {
        if (bytes.Length>MaxBytes) throw new InvalidDataException("预设文件超过 128 KiB");
        if (bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble)) bytes=bytes[3..];
        using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=8,AllowDuplicateProperties=false});
        if (!doc.RootElement.TryGetProperty("version",out _) || !doc.RootElement.TryGetProperty("presets",out _))
            throw new InvalidDataException("缺少版本号或预设列表");
        var data=doc.Deserialize<ExpressionBook>(Format) ?? throw new InvalidDataException("预设为空");
        data.Validate(Role,Keys);
        return data;
    }
    ExpressionBook Read(string path)
    {
        using var file=File.OpenRead(path);
        if (file.Length>MaxBytes) throw new InvalidDataException("预设文件超过 128 KiB");
        var bytes=new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return Parse(bytes);
    }
    internal ExpressionBook Import()=>Read(FilePath+".import.json");
    internal void Save(ExpressionBook draft, bool export=false)
    {
        if (!export && Error!=null) throw new InvalidDataException(Error);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(draft,Format);
        var validated=Parse(bytes);
        var target=export?FilePath+".export.json":FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            output.Write(bytes);
            output.Flush(true);
        }
        if (File.Exists(target)) File.Replace(temp,target,target+".bak");
        else File.Move(temp,target);
        if (!export) Current=validated;
    }
}
