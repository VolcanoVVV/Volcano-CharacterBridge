#if CB_CLIENT
using BepInEx;
namespace LocalRoles {
[BepInPlugin("local.characterbridge.yvonne","Yvonne / CharacterBridge","1.1.0")]
[BepInDependency("com.volcano.characterbridge","0.9.0")]
[BepInProcess("EscapeFromTarkov.exe")]
public sealed class YvonneEntry : BepInEx.Unity.IL2CPP.BasePlugin {
 System.IDisposable lease;
 public override void Load(){
  if(typeof(CharacterBridge.API.Workshop).Assembly.GetType("CharacterBridge.API.RoleExtensions")==null)
   throw new System.InvalidOperationException("Update the CharacterBridge client pair first (API 1.3.0 required).");
  lease??=YvonneModule.Register();
 }
 public override bool Unload(){lease?.Dispose();lease=null;return true;}
}
}
#elif UNITY_EDITOR
using CharacterBridge;
[UnityEditor.InitializeOnLoad]
static class YvonneEditorEntry {
 static YvonneEditorEntry()=>RoleModule.Register("Yvonne",new YvonneModule());
}
#endif
