using System;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class Portrait {
 // This signal belongs exclusively to the shared visible receiver. Neither
 // author shaders nor the inline, sensor or native incident contracts read it.
 static readonly int DayShadeId=Shader.PropertyToID("_CBDayShade");
 internal static Vector4 DayShade(Color e,float daySky,float direct,float blend,float gain){
  if(!(gain>0&&daySky>0&&direct<.58f))return default;
  float y=WorkingY(e);
  if(!(y>.008f&&y<65504))return default;
  // Work in the same space and luminance basis as the receiver. A nearby
  // light never enters this estimate. Bound both tint and brightness.
  float sky=Math.Min(y,daySky);
  float weight=MotionMath.Smooth(.008f,.075f,sky)*(1-MotionMath.Smooth(.12f,.58f,direct));
  float value=.90f*Math.Min(1,gain)*Math.Min(1,blend*(1/.72f))*weight;
  if(!(value>.0001f))return default;
  float chroma=.30f/y;
  float Channel(float c)=>value*Math.Clamp(.70f+c*chroma,.76f,1.24f);
  return new Vector4(Channel(e.r),Channel(e.g),Channel(e.b),value);
 }
 internal enum DayMode { Configured, Legacy, Diffuse, Openings, Combined }
 internal static DayMode DayOverride {get;set;}
 internal static bool? Benchmark35 {get;set;}
 internal static bool TraceSky {get;set;}
 internal static string DayProvider {get;set;}
 static int skyEpoch,freezeSerial;
 internal static bool FreezeSky {
  get=>(freezeSerial&1)!=0;
  set{if(value!=FreezeSky)unchecked{freezeSerial++;}}
 }
 internal static void ResetDayWorld(){
  unchecked{skyEpoch++;}
  DayProvider=null;
  FreezeSky=false;
  SetSunZenith(-1);
 }
 internal static DayMode CurrentDay =>
  Benchmark34.HasValue||Compare33||CompareV2?DayMode.Legacy:
  Benchmark35.HasValue?(Benchmark35.Value?DayMode.Configured:DayMode.Legacy):DayOverride;
 internal enum SkyRay { Sun, Roof, Wall, Bend, Opening }
 internal struct SkyHit {
  internal SkyRay kind;
  internal Vector3 origin,direction;
  internal float distance,limit;
  internal int layer;
 }
 // Allocated only while the light observer is attached. A trace consumer
 // must copy the rays before the next visibility update on this surface.
 internal sealed class SkyReading {
  internal float now,lastQuery,rawBlocked,rawCover,rawSide,rawEnclosure,skyLevel;
  internal float open,solar,field,bright,energy,reach,skyAge;
  internal Vector3 center,camera;
  internal bool held,measured,directions,frozen,available;
  internal string provider;
  internal int rays,hits,epoch,actor;
  internal DayMode mode;
  // Multiple cameras may write the same surface before Update. Retain
  // the selected camera's inputs together in one reusable panel buffer.
  internal void Capture(SkyReading v,bool include){
   now=v.now;lastQuery=v.lastQuery;rawBlocked=v.rawBlocked;rawCover=v.rawCover;
   rawSide=v.rawSide;rawEnclosure=v.rawEnclosure;skyLevel=v.skyLevel;open=v.open;
   solar=v.solar;field=v.field;bright=v.bright;energy=v.energy;
   reach=v.reach;skyAge=v.skyAge;center=v.center;camera=v.camera;
   held=v.held;measured=v.measured;directions=v.directions;frozen=v.frozen;
   available=v.available;provider=v.provider;rays=v.rays;epoch=v.epoch;
   actor=v.actor;mode=v.mode;
   hits=include?v.hits:0;
   if(hits==0)return;
   path??=new SkyHit[12];
   Array.Copy(v.path,path,hits);
  }
  internal SkyReading Snapshot(bool include){
   var copy=(SkyReading)MemberwiseClone();
   copy.hits=include?hits:0;
   copy.path=copy.hits>0?new SkyHit[copy.hits]:null;
   if(copy.hits>0)Array.Copy(path,copy.path,copy.hits);
   return copy;
  }
  internal SkyHit[] path;
  internal void Record(SkyRay kind,Vector3 at,Vector3 dir,float max,bool hit,RaycastHit sample){
   if(!TraceSky)return;
   path??=new SkyHit[12];
   if(hits==path.Length)return;
   var collider=hit?sample.collider:null;
   path[hits++]=new SkyHit{kind=kind,origin=at,direction=dir.normalized,limit=max,
    distance=hit?sample.distance:-1,layer=collider?collider.gameObject.layer:-1};
  }
 }
 sealed partial class Surroundings {
  SkyReading skyRead;
  internal int Queries {get;private set;}
  internal int Requested35 {get;private set;}
  int lastSkyEpoch,freezeId;
  bool previousGeometry;
  Color heldSky,frozenEnergy,frozenTop,frozenBase;
  float heldAt=-1,heldLevel,frozenLevel,frozenMinimum;
  Vector3 lastSkyPosition;
  // At most two missed 250 ms world updates. A valid zero, night, a new
  // actor/world or a teleport all invalidate the local cache immediately.
  bool ResolveSky(bool enabled,Vector3 at,float now,bool reset,out Color sky,out float level,out bool held){
   sky=diffuseSky;level=skyLevel;held=false;
   if(reset)heldAt=-1;
   // A scope or an NV view is not a new world. Never invalidate the main
   // view's short-lived sample just because a reader opted out.
   if(!enabled){
    if((skyValid&&skyLevel<=0)||zenith>=97)heldAt=-1;
    return false;
   }
   if(skyValid){
    if(skyLevel>0&&now>=skyTime&&now-skyTime<=.55f){
     heldSky=sky;heldLevel=level;heldAt=skyTime;lastSkyPosition=at;
     return true;
    }
    heldAt=-1;
   }else if(heldAt>=0&&now>=heldAt&&now-heldAt<=.55f&&zenith<97&&(at-lastSkyPosition).sqrMagnitude<=4){
    sky=heldSky;level=heldLevel;held=true;
    return true;
   }
   heldAt=-1;level=0;
   return false;
  }
  bool Trace(Vector3 at,Vector3 dir,float distance,SkyRay kind,out RaycastHit sample){
   Queries++;
   bool hit=Physics.Raycast(at,dir,out sample,distance,environmentMask,QueryTriggerInteraction.Ignore);
   skyRead?.Record(kind,at,dir,distance,hit,sample);
   return hit;
  }
  bool Blocks(Vector3 at,Vector3 dir,float distance,SkyRay kind=SkyRay.Opening){
   if(environmentMask==0)return false;
   if(skyRead!=null&&TraceSky)return Trace(at,dir,distance,kind,out _);
   Queries++;
   return Physics.Raycast(at,dir,distance,environmentMask,QueryTriggerInteraction.Ignore);
  }
  void ReadSky(ref LightReport sample,Vector3 at,Camera camera,float now,bool held,bool enabled,
               bool geometry,bool frozen,float reach,float level,float energy,float open,float solar,float field){
   var v=skyRead;
   if(v==null)return;
   v.center=at;v.camera=camera.transform.position;
   v.now=now;v.epoch=skyEpoch;v.actor=GetHashCode();v.mode=CurrentDay;v.held=held;v.frozen=frozen;
   v.rawBlocked=targetBlocked;v.rawCover=targetCover;v.rawSide=targetSide;v.rawEnclosure=targetEnclosure;
   v.available=enabled;v.directions=geometry;v.measured=observedSide&&sample.unified&&!Inline&&!DaySky&&level>0&&geometry==previousGeometry;
   v.open=open;v.solar=solar;v.field=field;v.skyLevel=level;v.reach=reach;v.energy=energy;
   v.provider=DayProvider;
   v.skyAge=held?now-heldAt:sample.skyAge;
   v.bright=MathF.Max(MotionMath.Smooth(.14f,.56f,field),MathF.Max(open,solar)*MotionMath.Smooth(.025f,.112f,field));
   sample.dayReading=v;
  }
  // Same budget as the folded probes. Keep all horizontal hits for the
  // existing enclosure contract. Use the remaining probes to test actual
  // lines of sight, sampling both sides of a sector on successive ticks.
  struct Yard {
   Vector3 position,inward;
   float stamp,previous,clearance,nearest;
   // A Vector4 indexer goes through the game's interop wrapper. Four
   // scalar fields keep the sector ring local, including in IL2CPP.
   float east,west,north,south;
   float Range(int i)=>i==0?east:i==1?west:i==2?north:south;
   static bool CanTest(float d)=>.85f*d>1;
   int wallsMeasured,reserve,farthest;
   bool longArc,valid,broad,shallow;
   float closeView,midView,horizonView;
   public float target;
   public bool shut,grazing;
   internal void Start(Vector3 origin,float now,bool reset){
    if(reset||!valid||now-stamp>.48f||now<stamp||(position-origin).sqrMagnitude>1){
     longArc=false;valid=false;
    }
    nearest=26;position=origin;stamp=now;clearance=0;wallsMeasured=farthest=0;reserve=-1;
   }
   // A clear 38 m ray is evidence of sky only if it travels higher
   // than the sampled roof. Even a 28 m ceiling and the lateral bias
   // fit within the segment when the horizontal run is at most 24 m.
   static float Rise(float h,float span)=>MathF.Max(Math.Clamp(h,.42f,2.8f)/span,h*(1f/24f));
   Vector3 Ray(Vector3 flat,float height){
    // Do not project an eye ray over the wall. It must start at the same
    // chest pivot as the other daylight samples. A small lateral offset
    // distinguishes a narrow slit in a wall from an open doorway.
    // Turn the lowest sector a further 22.5 degrees. With the old
    // compass directions a square entrance could lie between probes.
    if(shallow)return new Vector3(.9238795f*flat.x+.3826834f*flat.z,
     Rise(height,23.5f),.9238795f*flat.z-.3826834f*flat.x);
    float tilt=longArc?-.17f:.17f;
    return new Vector3(flat.x+flat.z*tilt,Rise(height,broad?(longArc?12.25f:7.5f):(longArc?10f:5.8f)),flat.z-flat.x*tilt);
   }
   internal void Wall(float distance,in RaycastHit hit){
    if(distance<nearest){
     var n=hit.normal;
     if(Math.Abs(n.y)<.45f){inward=n;nearest=distance;}
    }
    switch(wallsMeasured){
     case 0:east=distance;break;
     case 1:west=distance;break;
     case 2:north=distance;break;
     default:south=distance;break;
    }
    if(distance>Range(farthest))farthest=wallsMeasured;
    if(CanTest(distance)&&(reserve<0||distance<Range(reserve)))reserve=wallsMeasured;
    wallsMeasured++;
    // A wall across a lane reduces the available solid angle without
    // sealing the lane. Saturate only beyond the far-container case.
    clearance+=.25f*MotionMath.Smooth(1.5f,19,distance);
   }
   internal float Measure(Surroundings owner){
    // A deep, open dock needs another elevation, not more rays.
    // Use three phases only away from nearby walls. Restart the
    // angular history on reset, layout changes or rapid motion.
    bool wide=nearest>=6&&clearance>=.4f;
    if(!valid||wide!=broad){
     broad=wide;longArc=shallow=valid=false;
     closeView=midView=horizonView=0;
    }
    int seen=0;
    // Reserve the closest *eligible* sector. A very close wall uses
    // no trial, so it cannot pay for a second ray. Prioritize the gap
    // if the other three sectors are all within arm's reach.
    int last=reserve;
    for(int i=0;i<4;i++){
     if(i==last||!CanTest(Range(i)))continue;
     if(!owner.Blocks(position,Ray(Horizon(i),owner.height),38))seen++;
    }
    bool bounce=false;
    // Spend at most one test for each sector the old probe could afford.
    if(last>=0){
     // A street can lie between all four compass samples. Test straight
     // out from the nearest facade, with a small lateral bias to reject
     // keyholes. A normal only suggests a ray, never a light source.
     if(seen==0&&nearest<26&&(clearance<.4f||nearest<3)){
      float tilt=longArc?-.085f:.085f;
      // Under a broad, deep canopy the long probe must also look
      // straight through the mouth instead of only along world axes.
      float span=clearance<.4f?4.6f:longArc?9.65f:5.8f;
      float slope=Rise(owner.height,span);
      var dir=new Vector3(inward.x+inward.z*tilt,slope,inward.z-inward.x*tilt);
      if(!owner.Blocks(position,dir,38))seen++;
     }else if(seen==0&&!shallow&&last!=farthest&&Range(farthest)>5){
      float d=Math.Min(6,.85f*Range(farthest));
      bounce=!owner.Blocks(position+Horizon(farthest)*d,Vector3.up,28,SkyRay.Bend);
     }else if(!owner.Blocks(position,Ray(Horizon(last),owner.height),38))seen++;
    }
    float open=seen*.25f;
    float sky;
    grazing=false;
    if(broad){
     if(shallow)horizonView=open;
     else if(longArc)midView=open;
     else closeView=open;
     // The horizon occupies a small solid angle. Do not turn several
     // grazing rays into a full patch of sky. Fixed ordering prevents
     // a static character from pulsing on alternate frames.
     sky=.67f*closeView+.21f*Math.Min(.34f,midView)+.12f*Math.Min(.28f,horizonView);
     grazing=closeView==0;
     bool low=longArc;
     longArc=!longArc&&!shallow;shallow=low;
    }else{
     sky=valid?(longArc?.72f*previous+.28f*open:.72f*open+.28f*previous):open;
     if(clearance<.10f&&(open==0||valid&&previous==0))sky=0;
     previous=open;longArc=!longArc;
    }
    valid=true;
    // Also close a large warehouse when all angular samples and the
    // bent path are dark. A missed distant wall is no proof of sky.
    shut=sky==0&&!bounce;
    // Projected width should not collapse in a diagonal lane. Only a
    // confirmed direct opening earns this part of the width estimate.
    float space=MathF.Max(MotionMath.Smooth(.02f,.73f,clearance),.15f*Math.Min(1,sky*4));
    // With only a grazing view, the horizontal runs approach the
    // physics limit. Rewarding a more distant wall here could make
    // the same doorway brighter as the actor walks away from it.
    target=MathF.Sqrt(Math.Min(1,sky*4))*(grazing?.96f:.47f+.52f*space);
    if(bounce)target=Math.Max(target,.32f);
    if(shut)target=0;
    return sky;
   }
  }
  static Vector3 Horizon(int i)=>i<2?new Vector3(i==0?1:-1,.045f,0):new Vector3(0,.045f,i==2?1:-1);
  Yard yard;
  float skyReach,reachGoal;
  // The same scalar spans BOTH sides of the cover threshold. Never feed
  // the old, still-filtered enclosure to a fresh outdoor reading.
  float ReachTarget(float strength){
   if(observedSide&&targetCover>=.99f&&(yard.shut||yard.grazing))return yard.target;
   float overhead=MathF.Sqrt(MathF.Max(0,LightingRig.SkyAccess(targetCover,targetEnclosure,strength)));
   if(!observedSide)return overhead;
   return Math.Max(overhead,yard.target);
  }
  float height;
  bool observedSide;
  static float LegacyReach(float access,float roof,float side)=>
   Math.Clamp(MathF.Sqrt(MathF.Max(0,access))+.67f*MathF.Sqrt(Math.Clamp(side,0,1))*roof,0,1);
  float Roof(Vector3 at,bool directions){
   // Sample a small cone so a narrow beam or a doorway only partly blocks the sky.
   height=1.35f;
   float value;
   if(directions){
    bool hit=Trace(at,Vector3.up,28,SkyRay.Roof,out var roof);
    value=hit?.4f:0;
    if(hit)height=roof.distance;
   }else value=Blocks(at,Vector3.up,28,SkyRay.Roof)?.4f:0;
   if(Blocks(at,new Vector3(.47f,1,.23f),24,SkyRay.Roof))value+=.3f;
   if(Blocks(at,new Vector3(-.47f,1,-.23f),24,SkyRay.Roof))value+=.3f;
   return value;
  }
  // Only sample the horizon when the overhead cone is covered. Physics queries
  // follow the subject, never the camera, and share the existing refresh timer.
  float Enclosure(Vector3 origin,float roof,bool measureSky,bool directions,out float side){
   observedSide=measureSky&&roof>=.65f;
   side=0;
   if(roof<.65f)return 0;
   int walls=0,open=0;
   void TraceWall(Vector3 ray){
    if(!measureSky){if(Blocks(origin,ray,26,SkyRay.Wall))walls++;return;}
    bool wall=Trace(origin,ray,26,SkyRay.Wall,out var hit);
    if(wall)walls++;
    if(directions){
     float range=wall?hit.distance:26;
     yard.Wall(range,hit);
     return;
    }
    // A facade across the street is not proof of a sealed room. Check
    // for a clear path to the sky on the near side of the first hit.
    float distance=wall?Mathf.Min(6,hit.distance*.85f):6;
    if(distance>1&&!Blocks(origin+ray*distance,Vector3.up,28,SkyRay.Bend))open++;
   }
   for(int i=0;i<4;i++)TraceWall(Horizon(i));
   side=directions?yard.Measure(this):open*.25f;
   return Mathf.InverseLerp(.65f,1,roof)*walls*.25f;
  }
 }
}
}
