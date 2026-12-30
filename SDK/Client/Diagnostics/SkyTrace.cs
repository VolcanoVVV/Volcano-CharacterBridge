using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using CharacterBridge.Diagnostics;

namespace CharacterBridge {
// A bounded, voluntary capture of CPU-side inputs, without a render readback.
// Detach main-thread references before handing the completed trace to the writer.
internal sealed class SkyTrace {
 const int Capacity=1800;
 readonly List<Portrait.LightReport> samples=new(Capacity);
 readonly List<string> names=new(Capacity);
 float last=-1,lastQuery=-1;
 int actor,epoch;
 internal int Count=>samples.Count;
 internal bool Wants(in Portrait.LightReport s){
  var v=s.dayReading;
  return v!=null&&!s.preview&&!s.host&&(v.epoch!=epoch||v.now<last||v.now-last>=.049f);
 }
 internal bool Add(Portrait.LightReport s,string camera){
  if(!Wants(s))return false;
  var v=s.dayReading;
  if(samples.Count>=Capacity)return true;
  bool changed=v.lastQuery!=lastQuery||v.epoch!=epoch||v.actor!=actor;
  s.dayReading=v.Snapshot(changed);
  s.camera=null;
  actor=v.actor;epoch=v.epoch;
  last=v.now;lastQuery=v.lastQuery;
  samples.Add(s);
  names.Add(camera);
  return samples.Count==Capacity;
 }
 static string Csv(string cell){
  cell=(cell??"").Replace('\r',' ').Replace('\n',' ').Trim();
  if(cell.Length>0&&"=+-@".Contains(cell[0]))cell="'"+cell;
  return "\""+cell.Replace("\"","\"\"")+"\"";
 }
 internal void Write(TextWriter data,TextWriter rays){
  data.WriteLine("t,frame,epoch,actor,role,camera,view,mode,unified,native,provider,cx,cy,cz,vx,vy,vz,query_t,rays,valid,held,age,skyLevel,zenith,sampled,angled,active,hold,blocked0,blocked,roof0,roof,wall0,wall,side0,side,open,solar,reach,energy,field,bright,shade,direct,topR,topG,topB,skyFill,minimum,lamps,dayMix,sharedMix");
  rays.WriteLine("query_t,frame,epoch,actor,kind,x,y,z,dx,dy,dz,limit,distance,layer");
  for(int i=0;i<samples.Count;i++){
   var r=samples[i];
   var v=r.dayReading;
   var p=v.center;var c=v.camera;
   data.WriteLine(FormattableString.Invariant($"{v.now:F5},{r.frame},{v.epoch},{v.actor},{Csv(r.id)},{Csv(names[i])},{Csv(r.path)},{v.mode},{r.unified},{r.incident},{Csv(v.provider)},{p.x:F4},{p.y:F4},{p.z:F4},{c.x:F4},{c.y:F4},{c.z:F4},{v.lastQuery:F5},{v.rays},{r.skyValid},{v.held},{v.skyAge:F4},{v.skyLevel:F6},{r.zenith:F3},{v.measured},{v.directions},{v.available},{v.frozen},{v.rawBlocked:F5},{r.blocked:F5},{v.rawCover:F5},{r.cover:F5},{v.rawEnclosure:F5},{r.enclosure:F5},{v.rawSide:F5},{r.side:F5},{v.open:F6},{v.solar:F6},{v.reach:F6},{v.energy:F6},{v.field:F6},{v.bright:F6},{r.shade:F6},{r.sun:F6},{r.skyOut.r:F6},{r.skyOut.g:F6},{r.skyOut.b:F6},{r.skyFill:F6},{r.minimum:F5},{r.count},{r.dayMix:F6},{r.sharedMix:F6}"));
   for(int j=0;j<v.hits;j++){
    var hit=v.path[j];var a=hit.origin;var d=hit.direction;
    rays.WriteLine(FormattableString.Invariant($"{v.lastQuery:F5},{r.frame},{v.epoch},{v.actor},{hit.kind},{a.x:F4},{a.y:F4},{a.z:F4},{d.x:F5},{d.y:F5},{d.z:F5},{hit.limit:F3},{hit.distance:F4},{hit.layer}"));
   }
  }
 }
}
internal sealed partial class WorkshopRuntime {
 SkyTrace skyTrace;
 // The worker receives the closed data and a mailbox. Never close over
 // WorkshopRuntime, which can still own live Unity objects on the main thread.
 sealed class Mailbox { internal volatile string Result; internal volatile bool Busy; }
 readonly Mailbox skyMailbox=new();
 string traceResult {get=>skyMailbox.Result;set=>skyMailbox.Result=value;}
 bool savingSky=>skyMailbox.Busy;
 void EndSkyTrace(){
  var trace=skyTrace;
  Portrait.TraceSky=false;
  skyTrace=null;
  var journal=Ambient?.Detach();
  Ambient=null;
  if(trace==null)return;
  if(trace.Count==0&&journal==null){Notice("无角色光照样本");return;}
  var path=Path.Combine(BepInEx.Paths.BepInExRootPath,"CharacterBridge","Lighting");
  var name=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-sky";
  var mailbox=skyMailbox;
  mailbox.Busy=true;
  ThreadPool.QueueUserWorkItem(_=>{
   try{
    Directory.CreateDirectory(path);
    StreamWriter Start(string file)=>new(new FileStream(Path.Combine(path,file),FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(true));
    using(var rows=Start(name+".csv"))
    using(var hits=Start(name+"-rays.csv"))trace.Write(rows,hits);
    string detail="";
    if(journal!=null){
     using var sources=Start(name+"-p0-v1-sources.csv");
     using var draws=Start(name+"-p0-v1-draws.csv");
     using var queries=Start(name+"-p0-v1-queries.csv");
     journal.Write(sources,draws,queries);
     detail=$" · P0 {journal.Batches} 批 {journal.Views} 视图 丢失 {journal.Dropped}";
    }
    mailbox.Result="已保存 "+trace.Count+" 组采样"+detail+" · CharacterBridge/Lighting/"+name;
   }catch(Exception ex){mailbox.Result="光照记录保存失败 · "+ex.Message;}
   finally{mailbox.Busy=false;}
  });
 }
 void ResetSkyStudy(){
  EndSkyTrace();
  Portrait.DayOverride=Portrait.DayMode.Configured;
  Portrait.FreezeSky=false;
 }
}
}
