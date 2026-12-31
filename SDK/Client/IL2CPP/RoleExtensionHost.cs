using System;
using System.Collections.Generic;
using CharacterBridge.API;

namespace CharacterBridge;

// A single ownership registry is important: legacy and API-only DLLs for
// the same ID must not both acquire the same role or its workshop keys.
internal sealed class RoleExtensionHost : IDisposable
{
    private readonly HashSet<Adapter> active = new();
    private static readonly HashSet<string> BuiltInSections = new(StringComparer.OrdinalIgnoreCase)
    {
        "Body", "Equipment", "Face", "Gaze", "Hands", "Idle", "Outline", "Performance", "Physics", "Role"
    };
    private bool disposed;

    internal RoleExtensionHost()
    {
        if (RoleExtensions.Host != null) throw new InvalidOperationException("Role service already installed");
        RoleExtensions.Host = Install;
    }

    private IDisposable Install(string id, RoleSpringPreset[] presets)
    {
        if (disposed) throw new ObjectDisposedException(nameof(RoleExtensionHost));
        foreach (var preset in presets)
            if (BuiltInSections.Contains(preset.Section))
                throw new ArgumentException($"Reserved workshop section {preset.Section}", nameof(presets));
        var adapter = new Adapter(this, id, presets);
        RoleModule.Register(id, adapter);
        active.Add(adapter);
        return adapter;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        RoleExtensions.Host = null;
        foreach (var adapter in new List<Adapter>(active)) adapter.Dispose();
    }

    private sealed class Adapter(RoleExtensionHost owner, string id, RoleSpringPreset[] presets) : RoleModule, IDisposable
    {
        public override void Configure(Profile profile)
        {
            if (!owner.active.Contains(this) || !string.Equals(profile?.id, id, StringComparison.OrdinalIgnoreCase) ||
                profile.art?.role?.soft is not { } sliders) return;
            foreach (var slider in sliders)
            foreach (var preset in presets)
            {
                if (slider == null || slider.id != preset.Slider || slider.prefix != preset.Prefix) continue;
                slider.spring = new RoleSettings.SpringControls
                {
                    section = preset.Section, label = preset.Label, response = preset.Response,
                    frequency = preset.Frequency, damping = preset.Damping, threshold = preset.Threshold,
                    acceleration = preset.Acceleration, travelMM = preset.TravelMM
                };
                break;
            }
        }

        public void Dispose()
        {
            if (owner.active.Remove(this)) RoleModule.Unregister(id, this);
        }
    }
}
