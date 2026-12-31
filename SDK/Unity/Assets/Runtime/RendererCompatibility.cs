using UnityEngine;

namespace CharacterBridge {
// Read once at renderer or material binding. Old tags and property layouts
// stay here, outside the camera, general brush and scene-lighting algorithms.
internal static class RendererCompatibility {
 internal static bool FaceReceiver(Material screen,string sceneVersion,bool modernFace)=>
  !modernFace&&sceneVersion=="2"&&screen.GetTag("CBVisibility",false,"")!="1"&&
  screen.GetTag("CBZenlessShader",false,"")=="3.0"&&screen.GetTag("CBGameShader",false,"")=="Zenless";

 internal static bool OwnsInk(string provider,string legacyGame)=>
  string.IsNullOrEmpty(provider)?legacyGame=="WutheringWaves":provider!="Auto";
 internal static bool OwnsInk(Material screen){
  string provider=screen.GetTag("CBInkProvider",false,"");
  return OwnsInk(provider,provider.Length==0?screen.GetTag("CBGameShader",false,""):null);
 }
 internal static bool OwnsInkSlot(Material slot)=>
  slot.HasProperty("_CBWaveShape")&&slot.GetVector("_CBWaveShape").x>.5f;

 internal static bool UsesActorProbes(Material screen,Material slot){
  string tag=screen.GetTag("CBActorProbes",false,"");
  return tag.Length==0?slot.HasProperty("_EF30Light"):tag=="AxisV1";
 }
 // Published fibre materials carry live tuning values. Preserve the slot
 // mapping here so a missing or partial layout never acquires a shell pass.
 internal static bool UsesFibreShell(Material m)=>
  m.HasProperty("_EF31Detail")&&m.HasProperty("_EF25Layout")&&m.HasProperty("_EF30Material")&&
  (m.GetVector("_EF25Layout").x==8||m.HasProperty("_EF31Fibre")&&m.GetFloat("_EF31Fibre")>.5f)&&
  m.GetVector("_EF31Detail").w>0&&m.GetVector("_EF30Material").z>0;
}
}
