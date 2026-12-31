// The editor authoring project does not load BepInEx or the player's API DLL.
// Both adapters consume the same local defaults.
static class YvonneDefaults {
 public const string Id="chest",Prefix="Chest_",Section="Chest",Label="胸部物理";
 public const float Response=2.5f,Frequency=3.4f,Damping=.45f,Threshold=0,Acceleration=18,Travel=48;
}
#if CB_CLIENT
namespace LocalRoles {
public static class YvonneModule {
 public static System.IDisposable Register()=>CharacterBridge.API.RoleExtensions.RegisterSprings("Yvonne",
  new CharacterBridge.API.RoleSpringPreset(YvonneDefaults.Id,YvonneDefaults.Prefix,YvonneDefaults.Section,YvonneDefaults.Label,
   YvonneDefaults.Response,YvonneDefaults.Frequency,YvonneDefaults.Damping,YvonneDefaults.Threshold,YvonneDefaults.Acceleration,YvonneDefaults.Travel));
}
}
#else
namespace CharacterBridge {
public sealed class YvonneModule : RoleModule {
 public override void Configure(Profile profile){
  var sliders=profile.art?.role?.soft;
  if(sliders==null)return;
  foreach(var slider in sliders)if(slider.id==YvonneDefaults.Id&&slider.prefix==YvonneDefaults.Prefix){
   slider.spring=new RoleSettings.SpringControls{response=YvonneDefaults.Response,frequency=YvonneDefaults.Frequency,damping=YvonneDefaults.Damping,
    threshold=YvonneDefaults.Threshold,acceleration=YvonneDefaults.Acceleration,travelMM=YvonneDefaults.Travel,section=YvonneDefaults.Section,label=YvonneDefaults.Label};
  }
 }
}
}
#endif
