using CharacterBridge;

#if CB_CLIENT
using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace LocalRoles
{
    [BepInPlugin("local.characterbridge.probe01", "Probe01 / CharacterBridge", "0.1.0")]
    [BepInDependency("com.volcano.characterbridge", "0.9.0")]
    [BepInProcess("EscapeFromTarkov.exe")]
    public sealed class Probe01Entry : BasePlugin
    {
        private readonly Probe01Module module = new Probe01Module();

        public override void Load() => RoleModule.Register("Probe01", module);

        public override bool Unload()
        {
            RoleModule.Unregister("Probe01", module);
            return true;
        }
    }
}
#endif

// A role-specific static coefficient, evaluated when the native Ear chain is prepared.
// The geometric PMX example has no ears. This module's two artificial nodes are tested separately.
public sealed class Probe01Module : RoleModule
{
    public override float MotionGain(MotionNode node)
    {
        return node != null && node.group == "Ear" && node.bone == "probe_ear_tip" ? 0.65f : 1f;
    }
}
