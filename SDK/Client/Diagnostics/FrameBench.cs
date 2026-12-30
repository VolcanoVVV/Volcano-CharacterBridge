using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CharacterBridge.Diagnostics {
 // Inclusive time windows, not private allocation counters. The world or
 // collect window may contain a motion sample and other threads still run.
 [Flags] internal enum HeapWindow { World=1,Collect=2,Draw=4,Motion=8,Chains=16,Post=32,Upper=64 }
 internal struct HeapWindows {
  internal const long Threshold=16L*1024*1024;
  internal HeapWindow sampled,drops;
  internal long world,collect,draw,motion,chains,post,upper;
  internal void Record(HeapWindow window,long from,long to){
   if(from<=0||to<=0)return;
   var delta=to-from;
   sampled|=window;
   if(delta<=-Threshold)drops|=window;
   switch(window){
    case HeapWindow.World:world+=delta;break;
    case HeapWindow.Collect:collect+=delta;break;
    case HeapWindow.Draw:draw+=delta;break;
    case HeapWindow.Motion:motion+=delta;break;
    case HeapWindow.Chains:chains+=delta;break;
    case HeapWindow.Post:post+=delta;break;
    case HeapWindow.Upper:upper+=delta;break;
   }
  }
  internal const string Columns="il2cpp_window_mask,il2cpp_drop_mask,il2cpp_world_delta,il2cpp_collect_delta,il2cpp_draw_delta,il2cpp_motion_delta,il2cpp_chains_delta,il2cpp_post_delta,il2cpp_upper_delta";
  internal string Csv()=>FormattableString.Invariant($"{(int)sampled},{(int)drops},{world},{collect},{draw},{motion},{chains},{post},{upper}");
 }
 // A single LateUpdate interval. Times are inclusive. Camera collection
 // can contain a deferred pose, while a dance can run during world tick.
 internal struct StageSample {
  public double World,Collect,Draw,Finish,Pose,Fit,Refresh,Animation,Cloth,Secondary,Pmx,Optics,Gaze,HandsTime,Speech,Weather;
  public double MotionSetup,MotionChains,MotionFit,MotionPanels,MotionContacts,MotionArms,MotionWrite;
  public double MotionBefore,MotionAfter,MotionUpper,MotionHem;
  public long MotionFitCycles,ThreadCycles,HeapStart,HeapEnd;
  internal HeapWindows Heap;
  public int WristSamples;
  public double WristDelta;
  public int MotionSteps,MotionNodes,MotionCandidates,MotionPushes,MotionSweeps,MotionPairs,MotionPasses;
  public double GcPause;
  public long Allocated;
  public int Refreshes,Gen0,Gen1,Gen2;
  public bool Hands,Body,Action;
  public string Route=>Hands&&Body?"mixed":Action?"action":Hands?"hands":Body?"body":"other";
  public const string Columns="route,world_tick_ms,collect_ms,draw_ms,finish_ms,pose_ms,fit_ms,refresh_ms,refresh_count,animation_ms,cloth_ms,secondary_ms,pmx_ms,optics_ms,gaze_ms,thread_alloc_bytes,dotnet_pause_ms,gen0,gen1,gen2,hands_ms,speech_ms,weather_ms,motion_setup_ms,motion_chains_ms,motion_fit_ms,motion_panels_ms,motion_contacts_ms,motion_arms_ms,motion_write_ms,motion_steps,motion_nodes,motion_candidates,motion_pushes,motion_sweeps,motion_pairs,motion_passes,motion_before_ms,motion_after_ms,motion_upper_ms,motion_hem_ms,motion_fit_cycles,thread_cycles,il2cpp_start_bytes,il2cpp_end_bytes,wrist_samples,wrist_late_mm";
  public string Csv()=>FormattableString.Invariant($"{Route},{World:F4},{Collect:F4},{Draw:F4},{Finish:F4},{Pose:F4},{Fit:F4},{Refresh:F4},{Refreshes},{Animation:F4},{Cloth:F4},{Secondary:F4},{Pmx:F4},{Optics:F4},{Gaze:F4},{Allocated},{GcPause:F4},{Gen0},{Gen1},{Gen2},{HandsTime:F4},{Speech:F4},{Weather:F4},{MotionSetup:F4},{MotionChains:F4},{MotionFit:F4},{MotionPanels:F4},{MotionContacts:F4},{MotionArms:F4},{MotionWrite:F4},{MotionSteps},{MotionNodes},{MotionCandidates},{MotionPushes},{MotionSweeps},{MotionPairs},{MotionPasses},{MotionBefore:F4},{MotionAfter:F4},{MotionUpper:F4},{MotionHem:F4},{MotionFitCycles},{ThreadCycles},{HeapStart},{HeapEnd},{WristSamples},{WristDelta:F4}");
 }

 // Only active while recording. No actor or camera references survive a tick.
 internal sealed class FrameTrace {
  [ThreadStatic] internal static FrameTrace Current;
  internal StageSample Work;
  internal readonly MotionProfile Motion=new();
  internal void AddMotion(){
   Work.MotionSteps++;Work.MotionPasses+=Motion.Passes;Work.MotionNodes+=Motion.Nodes;
   Work.MotionSetup+=Motion.Setup;Work.MotionChains+=Motion.Chains;
   Work.MotionBefore+=Motion.Before;Work.MotionAfter+=Motion.After;
   Work.MotionUpper+=Motion.Upper;Work.MotionHem+=Motion.Hem;
   Work.MotionFitCycles+=Motion.FitCycles;
   Work.MotionFit+=Motion.Fit;Work.MotionPanels+=Motion.Panels;
   Work.MotionContacts+=Motion.Contacts;Work.MotionArms+=Motion.Arms;
   Work.MotionWrite+=Motion.Write;
   Work.MotionCandidates+=Motion.Candidates;Work.MotionPushes+=Motion.Pushes;
   Work.MotionSweeps+=Motion.Sweeps;Work.MotionPairs+=Motion.Pairs;
   Work.Heap.Record(HeapWindow.Chains,Motion.HeapChainStart,Motion.HeapChainEnd);
   Work.Heap.Record(HeapWindow.Post,Motion.HeapChainEnd,Motion.HeapPostEnd);
   Work.Heap.Record(HeapWindow.Upper,Motion.HeapPostEnd,Motion.HeapUpperEnd);
  }
  // Only enabled in a real player during a benchmark. Zero means unavailable.
  // The thread pseudo-handle is used on the calling thread and is never owned.
  [System.Runtime.InteropServices.DllImport("kernel32.dll")]
  static extern IntPtr GetCurrentThread();
  [System.Runtime.InteropServices.DllImport("kernel32.dll")]
  static extern bool QueryThreadCycleTime(IntPtr thread,out ulong cycles);
  static bool noCycles,noHeap;
  static long ReadCycles(){
   if(noCycles)return 0;
   try{
    if(QueryThreadCycleTime(GetCurrentThread(),out var result))return (long)result;
   }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
   noCycles=true;return 0;
  }
  static long ReadHeap(){
   if(noHeap)return 0;
   try{return Math.Max(0,Il2CppInterop.Runtime.IL2CPP.il2cpp_gc_get_used_size());}
   catch(DllNotFoundException){}catch(EntryPointNotFoundException){}catch(BadImageFormatException){}
   noHeap=true;return 0;
  }
  long allocation,cycles;
  TimeSpan pause;
  int gen0,gen1,gen2;
  internal static long Start()=>Current==null?0:System.Diagnostics.Stopwatch.GetTimestamp();
  internal static long MarkHeap()=>Current!=null&&Current.Work.HeapStart>0?ReadHeap():0;
  internal void EndHeap(HeapWindow window,long from){
   if(from>0)Work.Heap.Record(window,from,ReadHeap());
  }
  internal static double Since(long start)=>(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000d/System.Diagnostics.Stopwatch.Frequency;
  internal void Begin(bool player=false){
   Work=default;
   Motion.ReadCycles=player?ReadCycles:null;
   if(player)Work.HeapStart=ReadHeap();
   Motion.ReadHeap=Work.HeapStart>0?ReadHeap:null;
   cycles=player?ReadCycles():0;
   allocation=GC.GetAllocatedBytesForCurrentThread();
   pause=GC.GetTotalPauseDuration();
   gen0=GC.CollectionCount(0);gen1=GC.CollectionCount(1);gen2=GC.CollectionCount(2);
   Current=this;
  }
  internal void Cancel(){if(ReferenceEquals(this,Current))Current=null;}
  internal StageSample End(){
   if(!ReferenceEquals(this,Current))return default;
   Cancel();
   Work.Allocated=GC.GetAllocatedBytesForCurrentThread()-allocation;
   Work.GcPause=(GC.GetTotalPauseDuration()-pause).TotalMilliseconds;
   Work.Gen0=GC.CollectionCount(0)-gen0;Work.Gen1=GC.CollectionCount(1)-gen1;Work.Gen2=GC.CollectionCount(2)-gen2;
   if(cycles>0)Work.ThreadCycles=Math.Max(0,ReadCycles()-cycles);
   if(Work.HeapStart>0)Work.HeapEnd=ReadHeap();
   return Work;
  }
 }
 // One sample per game loop, never per camera. GPU samples, if present,
 // are delayed engine telemetry and are only compared in aggregate.
 internal struct FrameSample {
  public StageSample Stages;
  public double Ms,PrepareMs,MainMs,RenderMs,GpuMs;
  public long Pixels,Bytes;
  public int Draws,Targets,Cameras,Signature,External,Resolved,Frame;
  public int NativeClips,ShaderClips;
  public int Pooled,ExtraRegions,Casters,FusedOrbits;
  public int UnifiedSurfaces,IncidentPixels,IncidentCheck,Requested34,Lamps34,Requested35,SkyQueries;
  public long BodyPixels,HeadPixels;
  public bool Lens,Moved;
  public void Add(int value){unchecked{Signature=Signature*397+value;}}
 }
 internal sealed class FrameBench {
  public const double WarmMs=2000;
  public readonly double Duration;
  public int Phase {get;private set;}
  internal const string All="整体优化",Local="仅局部合成",Pool="仅临时缓冲",Partition="仅分区捕获",Shadows="仅远景阴影",Paired="仅近景自阴影合并",Orbit="仅舞蹈深度合并";
  internal string Project {get;init;}=All;
  internal const string Scene31="仅统一受光",Deferred="仅原生延迟光照",Scene34="光照 3.3 与 3.4",Scene35="檐下光照 3.4 与 3.5";
  internal bool? ShelterTrial=>Project==Scene35&&!Done?Optimized:null;
  internal bool? LightingTrial=>Project==Scene34&&!Done?Optimized:null;
  // Isolate one variable. Keep native sampling off for all other tests.
  internal bool? UnifiedOverride=>Project==Scene31?Optimized:Project==Deferred||Project==Scene34||Project==Scene35?true:null;
  internal bool DeferredOverride=>Project==Deferred&&Optimized;
  internal bool VerifyIncident=>DeferredOverride&&Warming;
  internal int IncidentRound=>DeferredOverride?Phase:0;
  public bool Shared=>Project!=All||Optimized;
  internal bool UseLocal(bool configured)=>Project==Local?Optimized:Project==Partition||configured;
  internal bool UsePool(bool configured)=>Project==Pool?Optimized:Project==Partition||configured;
  internal bool UsePartition(bool configured)=>Project==Partition?Optimized:Project!=Local&&Project!=Pool&&configured;
  internal bool? ShadowOverride=>Project==Shadows?Optimized:null;
  internal bool SeparateFields=>Project==Paired&&!Optimized;
  internal bool ReplayOrbit=>Project==Orbit&&!Optimized;
  public bool Optimized=>Phase==1||Phase==2;
  public bool Done=>Phase==4;
  public double Elapsed {get;private set;}
  public bool Warming=>Elapsed<WarmMs;
  public double Remaining=>Math.Max(0,((Warming?WarmMs:WarmMs+Duration)-Elapsed)/1000);
  readonly List<FrameSample>[] data=new List<FrameSample>[4];
  public FrameBench(int seconds){
   Duration=seconds*1000;
   for(int i=0;i<4;i++)data[i]=new List<FrameSample>(seconds*480);
  }
  public void Step(FrameSample sample){
   if(Done||!(sample.Ms>0)||double.IsInfinity(sample.Ms))return;
   if(!Warming)data[Phase].Add(sample);
   Elapsed+=sample.Ms;
   if(Elapsed>=Duration+WarmMs&&data[Phase].Count>0){Phase++;Elapsed=0;}
  }
  static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
  public static string F(double v)=>v.ToString("F3",Invariant);
  internal sealed class Stats {
   public readonly int N;
   public readonly double Fps,Low,Mean,Median,P95,P99,Prepare,Targets,Pixels,MiB;
    public readonly double Pooled,ExtraRegions,Body,Head,Casters,Fused;
    public readonly double Unified,Incident;
   public readonly string Line;
   public Stats(IEnumerable<FrameSample> frames){
    var rows=frames.ToArray();
    N=rows.Length;
    var ms=rows.Select(x=>x.Ms).OrderBy(x=>x).ToArray();
    double Q(double q)=>ms[(int)Math.Ceiling(q*N)-1];
    Mean=ms.Average();Fps=1000/Mean;
    Median=Q(.50);P95=Q(.95);P99=Q(.99);
    Low=1000/ms.Skip(N-(int)Math.Ceiling(N*.01)).Average();
    Prepare=rows.Average(x=>x.PrepareMs);
    Targets=rows.Average(x=>x.Targets);
    Pixels=rows.Average(x=>x.Pixels)/1e6;
    MiB=rows.Average(x=>x.Bytes)/1048576;
    Pooled=rows.Average(x=>x.Pooled);
    ExtraRegions=rows.Average(x=>x.ExtraRegions);
    Body=rows.Average(x=>x.BodyPixels)/1e6;
    Head=rows.Average(x=>x.HeadPixels)/1e6;
    Casters=rows.Average(x=>x.Casters);
    Fused=rows.Average(x=>x.FusedOrbits);
    Unified=rows.Average(x=>x.UnifiedSurfaces);
    Incident=rows.Average(x=>x.IncidentPixels);
    string Optional(Func<FrameSample,double> select){
     var observed=rows.Select(select).Where(t=>t>0&&t<10000).ToArray();
     return observed.Length==0?"N/A":F(observed.Average())+" ms ("+observed.Length+"/"+N+")";
    }
    Line=$"{N} 帧   FPS {F(Fps)}   1% Low {F(Low)}   平均 {F(Mean)} ms   P50 {F(Median)}   P95 {F(P95)}   P99 {F(P99)}   最大 {F(ms[N-1])} ms\n"+
         $"  >16.67 ms {ms.Count(t=>t>1000d/60)} 帧   >33.33 ms {ms.Count(t=>t>1000d/30)} 帧   Portrait 提交准备 {F(Prepare)} ms\n"+
         $"  主线程 {Optional(x=>x.MainMs)}   渲染线程 {Optional(x=>x.RenderMs)}   GPU {Optional(x=>x.GpuMs)}\n"+
         $"  每帧平均目标数 {F(Targets)}   计划合成区域 {F(Pixels)} MP   逻辑颜色缓冲量 {F(MiB)} MiB\n"+
         $"  每帧池化目标 {F(Pooled)}   共享附加区域 {F(ExtraRegions)}   身体阴影 {F(Body)} MP   头部阴影 {F(Head)} MP   投影绘制 {F(Casters)}   舞蹈深度合并 {F(Fused)}\n"+
         $"  统一受光 {F(Unified)} 个表面   延迟采样 {F(Incident/1e6)} MP × 2   附加缓冲 {F(Incident*8/1048576)} MiB   预热直射命中 {rows.Max(x=>x.IncidentCheck)} / 1024\n"+
         $"  累计提交 {rows.Sum(x=>x.Targets)}   原生裁剪 {rows.Sum(x=>x.NativeClips)}   着色器裁剪 {rows.Sum(x=>x.ShaderClips)}";
   }
  }
  public string Report(string header,out string summary){
   if(!Done)throw new InvalidOperationException("Incomplete benchmark");
   var a=new Stats(data[0].Concat(data[3]));
   var b=new Stats(data[1].Concat(data[2]));
   var rounds=data.Select(s=>new Stats(s)).ToArray();
   double gain=a.Mean-b.Mean;
   double spread=Math.Max(Math.Abs(rounds[0].Mean-rounds[3].Mean),Math.Abs(rounds[1].Mean-rounds[2].Mean));
   var flat=data.SelectMany(s=>s);
   bool same=flat.All(x=>x.Signature==data[0][0].Signature);
   bool observed=flat.All(x=>x.Targets>0&&x.Draws>0);
   bool resolved=flat.All(x=>x.External==x.Resolved);
   var notes=new List<string>();
   if(flat.Any(x=>x.Stages.Route!=data[0][0].Stages.Route))notes.Add("战局显示状态发生变化，分组结果仅供排查");
   if(!observed)notes.Add("存在没有 Portrait 的帧，请选角色持续可见的场景");
   if(!same)notes.Add("相机、尺寸或可见角色发生变化，请固定场景复测");
   if(flat.Any(x=>x.Moved))notes.Add("相机位置、朝向或视野发生明显改变");
   if(!resolved)notes.Add("外部合成回调缺失或重复");
   if(rounds.Any(s=>s.N<120))notes.Add("单轮不足 120 帧");
   if(flat.Any(x=>x.Ms>500))notes.Add("存在超过 500 ms 的停顿");
   if(Project==Paired){
    // The comparison is meaningful only for one stable dual-map subject.
    var first=data[0][0];
    if(first.HeadPixels<=0||first.HeadPixels!=first.BodyPixels||first.Casters<=0||
       flat.Any(x=>x.Draws!=1||x.BodyPixels!=first.BodyPixels||x.HeadPixels!=first.HeadPixels)||
       data[0].Concat(data[3]).Any(x=>x.Casters!=first.Casters)||
       data[1].Concat(data[2]).Any(x=>x.Casters*2!=first.Casters))
     notes.Add("近景双阴影未持续命中，请使用支持合并的单个角色，开启自阴影并固定近景机位");
   }
   if(Project==Orbit&&(data[0].Concat(data[3]).Any(x=>x.FusedOrbits!=0)||
      data[1].Concat(data[2]).Any(x=>x.FusedOrbits!=1)))
    notes.Add("舞蹈深度对照未持续命中，请用支持合并的角色单人跳舞并保持镜头固定");
   if(Project==Scene31||Project==Deferred){
    var off=data[0].Concat(data[3]);
    var on=data[1].Concat(data[2]);
    if(off.Any(x=>x.IncidentPixels!=0)||Project==Scene31&&on.Any(x=>x.IncidentPixels!=0))
     notes.Add("非实验轮次出现原生采样");
    if(on.Any(x=>x.UnifiedSurfaces<=0)||off.Any(x=>Project==Deferred?x.UnifiedSurfaces<=0:x.UnifiedSurfaces!=0))
     notes.Add("统一受光未持续命中，请确认战局角色可见，关闭棚光、夜视和 V2 对照");
    if(Project==Deferred){
     if(on.Any(x=>x.IncidentPixels<=0))notes.Add("原生延迟采样未持续命中，请使用固定尺寸 HDR 延迟主视角和共享接收器");
     else if(on.Any(x=>x.IncidentCheck<=0))notes.Add("预热未确认有效直射光，请检查读回支持并选择有灯光覆盖的机位");
     if(flat.Any(x=>x.UnifiedSurfaces!=data[0][0].UnifiedSurfaces))notes.Add("统一受光的表面数不稳定");
    }
   }
   int paint=0;
   if(Project==Scene34){
    var first=data[0][0];
    var on=data[1].Concat(data[2]);
    paint=data[1][0].Requested34;
    if(first.UnifiedSurfaces<=0||flat.Any(x=>x.IncidentPixels!=0||x.UnifiedSurfaces!=first.UnifiedSurfaces))
     notes.Add("需要固定战局的统一受光表面，关闭摄影棚和传感器");
    if(data[0].Concat(data[3]).Any(x=>x.Requested34!=0)||on.Any(x=>x.Requested34!=paint))
     notes.Add("3.4 的光照请求发生变化，请固定角色、光源和机位");
    if(flat.Any(x=>x.Lamps34!=first.Lamps34||x.Casters!=first.Casters||
       x.BodyPixels!=first.BodyPixels||x.HeadPixels!=first.HeadPixels))
     notes.Add("局部灯数量或投影预算变化，请在稳定场景复测");
   }
   if(Project==Scene35){
    var first=data[0][0];
    var on=data[1].Concat(data[2]);
    paint=data[1][0].Requested35;
    if(first.UnifiedSurfaces<=0||flat.Any(x=>x.IncidentPixels!=0||x.UnifiedSurfaces!=first.UnifiedSurfaces))
     notes.Add("需要固定战局的统一受光表面，关闭摄影棚和传感器");
    if(data[0].Concat(data[3]).Any(x=>x.Requested35!=0)||on.Any(x=>x.Requested35!=paint))
     notes.Add("日间漫射或开口检测请求发生变化，请在檐下固定角色和机位");
    if(flat.Any(x=>x.Lamps34!=first.Lamps34||x.Casters!=first.Casters||
       x.BodyPixels!=first.BodyPixels||x.HeadPixels!=first.HeadPixels))
     notes.Add("局部灯数量或投影预算变化，请在稳定场景复测");
   }
   bool comparable=notes.Count==0;
   bool noChange=Math.Abs(a.Targets-b.Targets)<.001&&Math.Abs(a.Pixels-b.Pixels)<.001&&
    Math.Abs(a.Pooled-b.Pooled)<.001&&Math.Abs(a.ExtraRegions-b.ExtraRegions)<.001&&
    Math.Abs(a.Body-b.Body)<.001&&Math.Abs(a.Head-b.Head)<.001&&Math.Abs(a.Casters-b.Casters)<.001&&Math.Abs(a.Fused-b.Fused)<.001;
   noChange&=Math.Abs(a.Unified-b.Unified)<.001&&Math.Abs(a.Incident-b.Incident)<.001;
   if(Project==Scene34||Project==Scene35)noChange=paint==0;
   if(noChange)notes.Add(Project==Scene35?"未触发檐下光照，请选晴天有天光且太阳被挡的战局角色":Project==Scene34?"没有检测到新版光照请求，请开启平滑自阴影或选择有对应光源的场景":"合成、阴影、舞蹈和光照工作量相同，当前场景可能没有触发优化");
   bool noisy=Math.Abs(gain)<=Math.Max(.02,spread);
   string verdict=!comparable?"场景不稳定或样本无效":noChange?"未检测到渲染工作量变化":noisy?"差异未超过轮次波动":gain>0?"B 平均帧耗时更低":"A 平均帧耗时更低";
   string result=!comparable?"Unstable sample":noChange?"Same workload":noisy?"Within noise":"See report";
   summary=$"A {F(a.Mean)} ms   B {F(b.Mean)} ms   A-B {F(gain)} ms   |   {result}";
   var sb=new StringBuilder(header).AppendLine().AppendLine(summary).AppendLine(verdict);
   sb.AppendLine($"平均帧耗时变化 (B−A)/A = {F(-gain*100/a.Mean)}%   同模式轮次差最大值 {F(spread)} ms");
   if(Project==Scene34){
    sb.AppendLine("同一套资源。A 使用 3.3 响应，B 使用 3.4 当前配置。两组均开启统一受光，停用原生延迟采样。");
    sb.AppendLine($"B 首帧请求标志 {paint}，1 平滑自阴影，2 顶灯，4 彩灯，8 夜空。标志可叠加，只记录 CPU 提交，不能证明材质或像素命中。");
   }
   if(Project==Scene35){
    sb.AppendLine("同一套资源。A 使用 3.4，B 使用当前日间漫射和开口设置。统一受光已开启，原生延迟采样已停用。");
    sb.AppendLine($"B 请求标志 {paint}，1 表示提交漫射，2 表示使用开口估计。按可见表面累计太阳、屋顶、墙和天空查询，不含局部灯、脚底或游戏其他系统。");
    for(int i=0;i<data.Length;i++){
     var frames=data[i];
     double seconds=frames.Sum(x=>x.Ms)*.001;
     sb.AppendLine($"第 {i+1} 轮   {frames.Sum(x=>x.SkyQueries)} 次   {F(frames.Sum(x=>x.SkyQueries)/seconds)} 次/秒   可见表面 {frames[0].UnifiedSurfaces}");
    }
   }
   foreach(string note in notes)sb.AppendLine("注意　"+note);
   var heaps=flat.Where(x=>x.Stages.HeapStart>0&&x.Stages.HeapEnd>0).ToArray();
   if(heaps.Length>0){
    var dips=heaps.Where(x=>x.Stages.HeapStart-x.Stages.HeapEnd>=HeapWindows.Threshold).ToArray();
    int slow=heaps.Count(x=>x.Ms>1000d/30);
    sb.AppendLine($"IL2CPP 有效样本 {heaps.Length} 帧，已用堆回落至少 16 MiB 共 {dips.Length} 帧，其中超过 33.33 ms 的有 {dips.Count(x=>x.Ms>1000d/30)} / {slow} 帧。");
    void Window(string title,HeapWindow id,Func<HeapWindows,long> read){
     var measured=heaps.Where(x=>(x.Stages.Heap.sampled&id)!=0).ToArray();
     if(measured.Length==0)return;
     var sorted=measured.Select(x=>read(x.Stages.Heap)).OrderBy(x=>x).ToArray();
     sb.AppendLine($"  {title} {sorted.Length} 帧，堆净变化中位数 {F(sorted[sorted.Length/2]/1024d)} KiB，窗口内回落 {measured.Count(x=>(x.Stages.Heap.drops&id)!=0)} 帧");
    }
    Window("战局更新",HeapWindow.World,h=>h.world);
    Window("角色收集",HeapWindow.Collect,h=>h.collect);
    Window("绘制提交",HeapWindow.Draw,h=>h.draw);
    Window("次级运动",HeapWindow.Motion,h=>h.motion);
    Window("骨骼链",HeapWindow.Chains,h=>h.chains);
    Window("角色后处理",HeapWindow.Post,h=>h.post);
    Window("上身接触",HeapWindow.Upper,h=>h.upper);
    sb.AppendLine("以上为全进程堆在各时段的净变化。窗口有嵌套，不能相加。回落与慢帧同时出现只能说明相关性。");
   }
   sb.AppendLine().AppendLine((Project==All?"A　独立合成  ":$"A　{Project}（关闭）  ")+a.Line)
     .AppendLine((Project==All?"B　Portrait 2.0  ":$"B　{Project}（开启）  ")+b.Line);
   for(int i=0;i<4;i++)sb.AppendLine($"第 {i+1} 轮 {"ABBA"[i]}  "+rounds[i].Line);
   var routes=flat.Where(x=>x.Stages.Route!="other").GroupBy(x=>x.Stages.Route).ToArray();
   if(routes.Length!=0){
    sb.AppendLine().AppendLine("按战局显示状态汇总（跨轮次，仅用于定位）");
    foreach(var group in routes){
     var rows=group.ToArray();
     var stats=new Stats(rows);
     string Avg(Func<FrameSample,double> f)=>F(rows.Average(f));
     sb.AppendLine($"{group.Key}   {stats.N} 帧   FPS {F(stats.Fps)}   P95 {F(stats.P95)} ms   P99 {F(stats.P99)} ms   相机准备 {F(stats.Prepare)} ms");
     sb.AppendLine($"  每帧均值 ms   战局更新 {Avg(x=>x.Stages.World)}   收集 {Avg(x=>x.Stages.Collect)}   绘制准备 {Avg(x=>x.Stages.Draw)}   收尾 {Avg(x=>x.Stages.Finish)}");
     sb.AppendLine($"  姿态 {Avg(x=>x.Stages.Pose)}   骨骼与装备 {Avg(x=>x.Stages.Fit)}   动画与脚部 {Avg(x=>x.Stages.Animation)}   布料 {Avg(x=>x.Stages.Cloth)}   次级运动 {Avg(x=>x.Stages.Secondary)}   PMX {Avg(x=>x.Stages.Pmx)}   眼部 {Avg(x=>x.Stages.Optics)}   注视 {Avg(x=>x.Stages.Gaze)}");
     if(rows.Any(x=>x.Stages.MotionSteps>0)){
      sb.AppendLine($"  次级运动每帧均值 ms   准备及角色前处理 {Avg(x=>x.Stages.MotionSetup)}   骨骼链 {Avg(x=>x.Stages.MotionChains)}   角色后处理与贴合 {Avg(x=>x.Stages.MotionFit)}   布片碰撞 {Avg(x=>x.Stages.MotionPanels)}   挂件与骨链碰撞 {Avg(x=>x.Stages.MotionContacts)}   前臂 {Avg(x=>x.Stages.MotionArms)}");
      sb.AppendLine($"  准备中的角色预处理 {Avg(x=>x.Stages.MotionBefore)} ms   贴合细分 ms   角色后处理 {Avg(x=>x.Stages.MotionAfter)}   上身接触 {Avg(x=>x.Stages.MotionUpper)}   下摆 {Avg(x=>x.Stages.MotionHem)}");
      if(rows.Any(x=>x.Stages.WristSamples>0))
       sb.AppendLine($"  延后采样 {rows.Sum(x=>x.Stages.WristSamples)} 次   主手相对角色根节点的最大位移 {F(rows.Max(x=>x.Stages.WristDelta))} mm");
      sb.AppendLine($"  碰撞写回 {Avg(x=>x.Stages.MotionWrite)} ms（已计入碰撞）   步数 {rows.Sum(x=>x.Stages.MotionSteps)}   节点更新 {rows.Sum(x=>x.Stages.MotionNodes)}   接触轮数 {rows.Sum(x=>x.Stages.MotionPasses)}   候选 {rows.Sum(x=>x.Stages.MotionCandidates)}   推开 {rows.Sum(x=>x.Stages.MotionPushes)}   扫掠 {rows.Sum(x=>x.Stages.MotionSweeps)}   配对 {rows.Sum(x=>x.Stages.MotionPairs)}");
     }
     sb.AppendLine($"  第一人称手臂 {Avg(x=>x.Stages.HandsTime)}   语音 {Avg(x=>x.Stages.Speech)}   环境 {Avg(x=>x.Stages.Weather)} ms");
     sb.AppendLine($"  装备刷新 {rows.Sum(x=>x.Stages.Refreshes)} 次   主线程托管分配均值 {Avg(x=>x.Stages.Allocated/1024d)} KiB   .NET GC 暂停合计 {F(rows.Sum(x=>x.Stages.GcPause))} ms");
     foreach(var x in rows.OrderByDescending(x=>x.Ms).Take(3))
      sb.AppendLine($"  慢帧 {x.Frame}   总计 {F(x.Ms)}   准备 {F(x.PrepareMs)}   姿态 {F(x.Stages.Pose)}   刷新 {F(x.Stages.Refresh)}   次级运动 {F(x.Stages.Secondary)}   骨骼链 {F(x.Stages.MotionChains)}   碰撞 {F(x.Stages.MotionPanels+x.Stages.MotionContacts)}   贴合 {F(x.Stages.MotionFit)}   贴合线程周期 {x.Stages.MotionFitCycles}   .NET 暂停 {F(x.Stages.GcPause)} ms");
    }
    sb.AppendLine("hands 为第一人称，body 为外部全身，action 为战局动作，mixed 为混合帧。阶段包含子项，不能相加。姿态可能位于战局更新或收集内。GC 为整进程 .NET 暂停，不含 Unity 原生回收。");
    sb.AppendLine("线程周期及 IL2CPP 堆读数为 0 时表示不可用或没有样本。周期受频率和调度影响。堆读数是整个游戏的已用字节，下降不能单独证明回收暂停。");
   }
   sb.AppendLine("帧耗时按连续 LateUpdate 的实际时间差统计，包含等待和限帧。1% Low 为最慢 1% 帧平均耗时的倒数。");
   sb.AppendLine("相机提交准备含角色收集、延迟姿态、绘制指令构建和收尾。线程和 GPU 为 Unity 可用的延迟整帧样本，括号内为覆盖帧数。N/A 表示无有效计时。");
   sb.AppendLine("目标数、区域与颜色缓冲量按相机提交累计，按每像素 4 字节乘采样数估算，不含驱动缓存、阴影和额外解析表面。并非显存峰值。");
   sb.AppendLine(Project==Scene35?"确认 B 的请求标志与测试目标一致，并把 P95 与重复轮次的波动一起判断。":Project==Scene34?"这项对照无法测出重打角色包本身带来的成本。请结合 P95、锁帧限制和重复测试判断。":"A/B 只切换 Portrait 优化。波动提示用于筛查，请结合 P95、锁帧限制和重复测试判断。");
   return sb.ToString();
  }
  public void Csv(TextWriter writer){
    writer.WriteLine("round,mode,frame,frame_ms,prepare_ms,main_ms,render_ms,gpu_ms,cameras,draws,targets,composite_pixels,color_bytes,lens,external,applied,movement,signature,native_clips,shader_clips,pooled_targets,extra_regions,body_shadow_pixels,head_shadow_pixels,shadow_draws,"+StageSample.Columns+",fused_orbits,"+HeapWindows.Columns+",light31_surfaces,deferred_pixels,deferred_warm_hits"+(Project==Scene34?",paint34_requests,lights34":Project==Scene35?",day35_requests,lights35,sky_queries":""));
   string Optional(double x)=>x>0?F(x):"";
   for(int i=0;i<4;i++)foreach(var x in data[i])
    writer.WriteLine($"{i+1},{"ABBA"[i]},{x.Frame},{F(x.Ms)},{F(x.PrepareMs)},{Optional(x.MainMs)},{Optional(x.RenderMs)},{Optional(x.GpuMs)},{x.Cameras},{x.Draws},{x.Targets},{x.Pixels},{x.Bytes},{(x.Lens?1:0)},{x.External},{x.Resolved},{(x.Moved?1:0)},{x.Signature},{x.NativeClips},{x.ShaderClips},{x.Pooled},{x.ExtraRegions},{x.BodyPixels},{x.HeadPixels},{x.Casters},{x.Stages.Csv()},{x.FusedOrbits},{x.Stages.Heap.Csv()},{x.UnifiedSurfaces},{x.IncidentPixels},{x.IncidentCheck}"+(Project==Scene34?$",{x.Requested34},{x.Lamps34}":Project==Scene35?$",{x.Requested35},{x.Lamps34},{x.SkyQueries}":""));
  }
 }
}
