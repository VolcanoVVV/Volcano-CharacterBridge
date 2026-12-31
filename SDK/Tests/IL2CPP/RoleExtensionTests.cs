using BepInEx.Configuration;
using CharacterBridge.API;

namespace CharacterBridge.Tests;

internal static class RoleExtensionTests
{
    private sealed class Other : RoleModule { }
    private const string Id = "ContractFixture";

    private static void Check(bool value, string reason)
    {
        if (!value) throw new InvalidDataException("Role API " + reason);
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidDataException("Expected " + typeof(T).Name);
    }

    internal static RoleSettings.SoftSlider Slider(string id, string prefix) =>
        new() { id = id, name = id, prefix = prefix, max = 4, value = 1 };

    internal static void Exercise(ConfigFile file, string id, WorkshopRuntime.RoleBindings bindings,
        RoleSettings.SpringControls controls, RoleSettings.SpringControls other = null)
    {
        static float[] Values(RoleSettings.SpringControls s) =>
            [s.response, s.frequency, s.damping, s.threshold, s.acceleration, s.travelMM];
        string[] keys = ["response", "frequency", "damping", "threshold", "acceleration", "travelMM"];
        var initial = Values(controls);
        var expected = (float[])initial.Clone();
        var guard = other == null ? null : Values(other);
        for (int i = 0; i < keys.Length; i++)
        {
            Check(file.TryGetEntry<float>(controls.section + "." + id, keys[i], out var entry), keys[i]);
            var range = (AcceptableValueRange<float>)entry.Description.AcceptableValues;
            Check(initial[i] == (float)entry.DefaultValue, "default " + keys[i]);
            foreach (var v in new[] { range.MinValue, range.MaxValue, initial[i] })
            {
                entry.Value = expected[i] = v;
                bindings.Sync(null, null, true);
                Check(Values(controls).SequenceEqual(expected), "sync " + keys[i]);
                Check(guard == null || Values(other).SequenceEqual(guard), "crossed controls " + keys[i]);
            }
        }
    }

    internal static void Run()
    {
        var a = new RoleSpringPreset("upper", "Up_", "Upper", "Upper spring", 1, 3, .5f, 2, 40, 20);
        var b = new RoleSpringPreset("lower", "Lo_", "Lower", "Lower spring", 3, 4, .6f, 1, 50, 45);
        Check(RoleExtensions.Version == 1 && !RoleExtensions.Available, "unexpected host");
        Reject<InvalidOperationException>(() => RoleExtensions.RegisterSprings(Id, a));
        using var host = new RoleExtensionHost();
        Reject<InvalidOperationException>(() => new RoleExtensionHost());
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings("../x", a));
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id));
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id, new RoleSpringPreset[33]));
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id, a, null));
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id, a, a));
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id, a,
            new RoleSpringPreset("lower", "Lo_", "rOle", "x", 1, 1, 1, 1, 1, 1)));
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id, a,
            new RoleSpringPreset("lower", "Lo_", "upper", "x", 1, 1, 1, 1, 1, 1)));
        Reject<ArgumentException>(() => new RoleSpringPreset("x", "a", "a.b", "invalid", 0, 1, 1, 1, 1, 1));
        Reject<ArgumentOutOfRangeException>(() => new RoleSpringPreset("x", "a", "A", "x", 0, float.NaN, 1, 1, 1, 1));
        Reject<ArgumentOutOfRangeException>(() => new RoleSpringPreset("x", "a", "A", "x", 0, 1, 1, 1, 1, 193));
        var other = new Other();
        RoleModule.Register(Id, other);
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id, a));
        RoleModule.Unregister(Id, other);
        RoleSpringPreset[] input = [a, b];
        using var lease = RoleExtensions.RegisterSprings(Id, input);
        input[0] = b;
        var provider = RoleModule.Find(Id);
        Reject<ArgumentException>(() => RoleExtensions.RegisterSprings(Id.ToLowerInvariant(), a));
        Reject<ArgumentException>(() => RoleModule.Register(Id, other));
        RoleModule.Unregister(Id, other);
        Check(provider != null && provider == RoleModule.Find(Id), "foreign unload");
        var role = new RoleSettings { label = Id, soft = [Slider("upper", "Up_"), Slider("plain", "No_"), Slider("lower", "Lo_")] };
        var profile = new Profile { id = "Unrelated", art = new ArtistStyle { role = role } };
        provider.Configure(profile);
        Check(role.soft.All(s => s.spring == null), "unrelated profile");
        profile.id = Id;
        role.soft[0].prefix = "other";
        provider.Configure(profile);
        Check(role.soft[0].spring == null, "wrong prefix");
        role.soft[0].prefix = "Up_";
        var first = role.soft[2].spring;
        provider.Configure(profile);
        Check(role.soft[0].spring?.response == 1 && role.soft[1].spring == null &&
              role.soft[2].spring?.response == 3 && first != role.soft[2].spring, "snapshot");
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".cfg"), false)
            { SaveOnConfigSet = false };
        var bindings = new WorkshopRuntime.RoleBindings(file, Id, role);
        Exercise(file, Id, bindings, role.soft[0].spring, role.soft[2].spring);
        Exercise(file, Id, bindings, role.soft[2].spring, role.soft[0].spring);
        Check(!File.Exists(file.ConfigFilePath), "wrote config");
        lease.Dispose();
        Check(RoleModule.Find(Id) == null, "lease cleanup");
        role.soft[0].spring = null;
        provider.Configure(profile);
        Check(role.soft[0].spring == null, "stale provider");
        using var second = RoleExtensions.RegisterSprings(Id, a);
        lease.Dispose();
        Check(RoleModule.Find(Id) != null, "stale lease");
        host.Dispose();
        Check(!RoleExtensions.Available && RoleModule.Find(Id) == null, "host cleanup");
        Console.WriteLine("PASS role extension v1 ownership, isolation, validation, two independent springs and resets");
    }
}
