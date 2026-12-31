using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CharacterBridge.API {
 // Immutable, engine-independent inputs. The main thread copies them into
 // each matching role instance, never into its portable descriptor.
 public sealed class RoleSpringPreset {
  public string Slider {get;}
  public string Prefix {get;}
  public string Section {get;}
  public string Label {get;}
  public float Response {get;}
  public float Frequency {get;}
  public float Damping {get;}
  public float Threshold {get;}
  public float Acceleration {get;}
  public float TravelMM {get;}
  public RoleSpringPreset(string slider,string prefix,string section,string label,
   float response,float frequency,float damping,float threshold,float acceleration,float travelMM){
   if(!Regex.IsMatch(slider??"",@"\A[A-Za-z0-9_-]{1,64}\z")||
      !Regex.IsMatch(section??"",@"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z")||
      !Text(prefix)||!Text(label))throw new ArgumentException("Invalid spring identity");
   // Ordered comparisons also reject NaN. These are the workshop limits.
   void Check(string name,float value,float min,float max){
    if(!(value>=min&&value<=max))throw new ArgumentOutOfRangeException(name,value,"Outside the workshop range");
   }
   Check(nameof(response),response,0,12);
   Check(nameof(frequency),frequency,.5f,12);
   Check(nameof(damping),damping,.03f,1.6f);
   Check(nameof(threshold),threshold,0,10);
   Check(nameof(acceleration),acceleration,0,200);
   Check(nameof(travelMM),travelMM,0,192);
   Slider=slider;Prefix=prefix;Section=section;Label=label;
   Response=response;Frequency=frequency;Damping=damping;Threshold=threshold;Acceleration=acceleration;TravelMM=travelMM;
  }
  static bool Text(string value)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=64&&!Regex.IsMatch(value,@"[●<>\p{Cc}]");
 }

 // Main-thread, local, trusted extensions only. API v1 has no Unity or game
 // types. One disposable owner per role, shared with the legacy provider path.
 public static class RoleExtensions {
  public const int Version=1;
  internal static Func<string,RoleSpringPreset[],IDisposable> Host;
  public static bool Available=>Host!=null;
  public static IDisposable RegisterSprings(string role,params RoleSpringPreset[] presets){
   if(!Regex.IsMatch(role??"",@"\A[A-Za-z][A-Za-z0-9]{1,29}\z")||presets==null||presets.Length<1||presets.Length>32)
    throw new ArgumentException("Invalid local role or spring count");
   var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var sections=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var p in presets)
    if(p==null||!ids.Add(p.Slider)||!sections.Add(p.Section))
     throw new ArgumentException("Duplicate or missing spring configuration");
   var attach=Host??throw new InvalidOperationException("CharacterBridge role service is not running");
   return attach(role,(RoleSpringPreset[])presets.Clone());
  }
 }
}
