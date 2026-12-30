using System;
using CharacterBridge.Diagnostics;
using UnityEngine;

namespace CharacterBridge;

// IL2CPP half of the private partial observation points. Each tap copies
// existing results only. None can short-circuit the original draw.
public sealed partial class Portrait
{
    static partial void TraceBegin(Surface s, Camera camera, bool glass)
    {
        var observer = AmbientObserver.Current;
        if (observer == null) return;
        try
        {
            observer.StartDraw(s.scene, s.skin, s.anchor, s.head, s.host, s.preview, s.scene.Inline,
                s.scene.Role, s.distance, camera, glass);
        }
        catch (Exception e) { observer.CancelDraw(e); }
    }

    static partial void TraceQuery(Surface s, SkyReading v)
    {
        var observer = AmbientObserver.Current;
        if (observer == null) return;
        try { observer.Query(s.scene, v, skyEpoch, s.scene.GetHashCode()); }
        catch (Exception e) { observer.CancelDraw(e); }
    }

    static partial void TraceLamp(Surface s, Light light, string status, Color color, float power)
    {
        var observer = AmbientObserver.Current;
        if (observer == null) return;
        try { observer.Lamp(s.scene, light, status, color, power); }
        catch (Exception e) { observer.Log.Reject("Lamp." + e.GetType().Name); }
    }

    static partial void TraceBypass(Surface s, Camera camera, string reason)
    {
        var observer = AmbientObserver.Current;
        if (observer == null) return;
        try
        {
            if (reason == "Thermal") TraceBegin(s, camera, false);
            observer.Bypass(s.scene, reason);
        }
        catch (Exception e) { observer.CancelDraw(e); }
    }

    static partial void TraceGlass(Surface s, Camera camera, Vector4 top, Vector4 floor, Vector4 sun, Vector4 curve)
    {
        var observer = AmbientObserver.Current;
        if (observer == null) return;
        try { observer.Glass(s.scene, top, floor, sun, curve); }
        catch (Exception e) { observer.CancelDraw(e); }
    }

    static partial void TraceCommit(Surface s, LightReport report, Vector3 center, Light sun, int layer,
        Color top, Color bottom, Color emissive, float strength, Vector4 up, Vector4 down, Vector4 direct,
        Color diffuse, float limit, float roofStrength, float projection, bool sealedRoom, bool cutOff)
    {
        var observer = AmbientObserver.Current;
        if (observer == null) return;
        try
        {
            observer.Commit(s.scene, s.skin, s.anchor, report, center, sun, layer, top, bottom, emissive,
                strength, up, down, direct, diffuse, limit, roofStrength, projection, sealedRoom, cutOff);
        }
        catch (Exception e) { observer.CancelDraw(e); }
    }
}
