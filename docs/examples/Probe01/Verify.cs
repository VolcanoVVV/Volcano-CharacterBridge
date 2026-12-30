using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using CharacterBridge;

// Only resolve dependencies from the local test installation, never from the role archive.
var game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (var dir in new[] { "core", "plugins/sptushonka", "interop" })
    {
        var path = Path.Combine(game, "BepInEx", dir, name.Name + ".dll");
        if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
    }
    return null;
};
Check();

[MethodImpl(MethodImplOptions.NoInlining)]
static void Check()
{
    var local = new Probe01Module();
    var other = new ControlModule();
    RoleModule.Register("Probe01", local);
    RoleModule.Register("Control01", other);
    try
    {
        var ear = new MotionNode { group = "Ear", bone = "probe_ear_tip" };
        var side = new MotionNode { group = "Ear", bone = "another_tip" };
        var cloth = new MotionNode { group = "Ribbon", bone = "probe_ear_tip" };
        if (RoleModule.Find("Probe01").MotionGain(ear) != 0.65f ||
            local.MotionGain(side) != 1f || local.MotionGain(cloth) != 1f ||
            RoleModule.Find("Control01").MotionGain(ear) != 1f)
            throw new InvalidDataException("Coefficient escaped its intended role, group or joint");
        RoleModule.Unregister("Probe01", other);
        if (RoleModule.Find("Probe01") != local) throw new InvalidDataException("Wrong owner removed the module");
    }
    finally
    {
        RoleModule.Unregister("Probe01", local);
        RoleModule.Unregister("Control01", other);
    }
    if (RoleModule.Find("Probe01") != null || RoleModule.Find("Control01") != null)
        throw new InvalidDataException("Retained provider");
    Console.WriteLine("EXTENSION CONTRACT PASS role / group / joint / owner / release");
}

sealed class ControlModule : RoleModule { }
