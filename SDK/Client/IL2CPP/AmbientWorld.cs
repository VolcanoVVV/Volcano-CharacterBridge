using System;
using CharacterBridge.Diagnostics;
using EFT.Weather;
using Il2CppInterop.Runtime.InteropTypes;
using RenderStackStructure.PbrSkyStructure;
using UnityEngine;
using UnityEngine.Rendering;
using HostEnvironment = EFT.EnvironmentEffect.EnvironmentManager;

namespace CharacterBridge;

internal sealed partial class AmbientObserver
{
    int registeredSun, registeredSky, weatherSky;
    bool badProbe;
    string badProbeReason;

    void ClearCandidates()
    {
        registeredSun = registeredSky = weatherSky = 0;
        badProbe = false;
        badProbeReason = null;
        stackAliases.Clear();
        lightAliases.Clear();
    }

    internal void ReadWorld(float now, TOD_Sky old, string route, float zenith, Color? ambient, Color? scatter)
    {
        if (stopped || Log.Full) return;
        var cost = new Cost(true);
        try
        {
            world = new(epoch, ++nextSample, 0, Time.frameCount, now, ProbeStep.World);
            registeredSun = registeredSky = weatherSky = 0;
            try { space = QualitySettings.activeColorSpace.ToString(); }
            catch (Exception e) { space = "Unknown"; Failure(world, "ColorSpace", "Quality", e); }
            var legacy = Row(world, "LegacyTOD", route);
            try
            {
                legacy.Id = Entity(old);
                legacy.Zenith = zenith;
                legacy.Unit = "Degrees";
                if (ambient.HasValue) legacy.Color = RGB(ambient.Value);
                if (scatter.HasValue) legacy.Ground = RGB(scatter.Value);
                if (!old || zenith < 0) Missing(ref legacy, route);
                else if (!ambient.HasValue && !scatter.HasValue) Missing(ref legacy, "NoLegacyColor");
                else
                {
                    legacy.Reason = "LegacyOnly";
                    legacy.Status = "GroundIsScatter";
                    if ((legacy.Color?.Black ?? true) && (legacy.Ground?.Black ?? true)) legacy.State = AmbientState.ValidZero;
                }
            }
            catch (Exception e) { Fail(ref legacy, e.GetType().Name); }
            Publish(ref legacy);
            sh.Verify(this, world);
            try { Providers(); }
            catch (Exception e) { Failure(world, "Providers", "Resolve", e); }
            Settings(world);
            if (Log.FirstSource == null)
            {
                Log.FirstSource = $"{providerStatus} SH={sh.Check} legacy={route}";
                log?.Invoke("Ambient P0 Observe, output=Legacy, Selected=Unverified. " + Log.FirstSource);
            }
        }
        catch (Exception e) { Log.Reject("World." + e.GetType().Name); }
        finally { Account(cost, ProbeStep.World); }
    }

    void LightInfo(ref AmbientSource row, Light light)
    {
        row.Light = Entity(light);
        if (!light) return;
        row.Mask = light.cullingMask;
        row.SunEnabled = light.isActiveAndEnabled;
        row.Intensity = light.intensity;
        row.SunColor = RGB(light.color);
        row.SunDirection = V(-light.transform.forward);
    }

    void Providers()
    {
        ITODSky active = null;
        ISky a = null, b = null;
        var provider = Row(world, "Provider", "TODSkyProvider");
        try
        {
            bool available = TODSkyProvider.IsAvailable;
            provider.Ready = available;
            if (available) active = TODSkyProvider.Instance;
            if (active == null) Missing(ref provider, available ? "NullProvider" : "Unavailable");
            else
            {
                provider.Id = Instance(active);
                provider.Type = TypeName(active, provider.Id);
                provider.Day = active.IsDay;
                provider.DayEvidence = "RegisteredFlagOnly";
                provider.Visibility = active.SunVisibility;
                provider.SkyDirection = V(active.SunDirection);
                provider.Clear = active.ClearSky;
                LightInfo(ref provider, active.LightObject);
                registeredSun = provider.Light ?? 0;
                provider.Hour = TODSkyProvider.Hour;
                provider.Reason = "TimingOnly";
            }
        }
        catch (Exception e) { Fail(ref provider, e.GetType().Name); }
        Publish(ref provider);

        var fromProvider = Row(world, "SkyLink", "Sky_Rs");
        fromProvider.Parent = provider.Id;
        try
        {
            var rs = active?.TryCast<Sky_Rs>();
            if (rs && rs.isActiveAndEnabled) a = rs._sky;
            registeredSky = fromProvider.Id = Instance(a);
            if (a == null) Missing(ref fromProvider, !rs ? "NoRegisteredRs" : "InactiveOrNoSky");
            else fromProvider.Type = TypeName(a, fromProvider.Id);
        }
        catch (Exception e) { Fail(ref fromProvider, e.GetType().Name); }

        var fromWeather = Row(world, "SkyLink", "WeatherControllerRs");
        try
        {
            var weather = WeatherController.Instance?.TryCast<WeatherControllerRs>();
            fromWeather.Parent = Entity(weather);
            if (weather && weather.isActiveAndEnabled) b = weather._sky;
            weatherSky = fromWeather.Id = Instance(b);
            if (b == null) Missing(ref fromWeather, !weather ? "NoWeatherRs" : "InactiveOrNoSky");
            else fromWeather.Type = TypeName(b, fromWeather.Id);
        }
        catch (Exception e) { Fail(ref fromWeather, e.GetType().Name); }

        bool both = registeredSky != 0 && weatherSky != 0;
        bool same = both && registeredSky == weatherSky;
        bool conflict = both && !same;
        if (both) fromProvider.SameSky = fromWeather.SameSky = same;
        if (conflict) fromProvider.Reason = fromWeather.Reason = "SkyConflict";
        int link = Publish(ref fromProvider);
        if (same)
        {
            fromWeather.State = AmbientState.Alias;
            fromWeather.AliasOf = link;
            fromWeather.Reason = "SameSky";
        }
        Publish(ref fromWeather);
        providerStatus = conflict ? "天空冲突" : same ? "双路同源" : registeredSky != 0 ? "注册天空" :
            weatherSky != 0 ? "天气天空" : provider.Type ?? provider.Reason;
        if (registeredSky != 0) ReadSky(a, registeredSky, "Registered", both ? same : null);
        if (weatherSky != 0 && !same) ReadSky(b, weatherSky, "Weather", both ? same : null);
        ReadAlternates(active, provider.Id);
    }

    void ReadSky(ISky sky, int id, string route, bool? same)
    {
        var context = Row(world, "ISky", route, AmbientScope.Context, id);
        context.Type = TypeName(sky, id);
        context.SameSky = same;
        try
        {
            context.Day = sky.IsDay;
            context.DayEvidence = "SkyFlagOnly";
            context.SkyDirection = V(sky.SunDirection);
            context.Visibility = sky.SunVisibility;
            context.Clouds = sky.Cloudiness;
            context.Fog = sky.Fogginess;
            context.Clear = sky.ClearSky;
            LightInfo(ref context, sky.Sun);
            context.Status = SunRelation(context.Light);
            if (same == false) context.Reason = "SkyConflict";
        }
        catch (Exception e) { Fail(ref context, e.GetType().Name); }
        Publish(ref context);

        try
        {
            var pair = sky.HarmonicsContainer;
            SkyField(id, route, "FullSH", pair.FullSH, same);
            SkyField(id, route, "SHWithoutTop", pair.SHWithoutTop, same);
        }
        catch (Exception e)
        {
            Failure(world, "FullSH", route, e);
            Failure(world, "SHWithoutTop", route, e);
        }
        var tint = Row(world, "PbrSky", route, AmbientScope.Unknown, id);
        tint.SameSky = same;
        PbrSky pbr = null;
        try
        {
            pbr = sky.TryCast<PbrSky>();
            if (pbr == null) Missing(ref tint, "NotPbrSky");
            else
            {
                tint.Color = RGB(pbr.AmbientColor);
                tint.Zenith = pbr.SunValues.SunZenith;
                tint.Unit = "Unconfirmed";
                if (tint.Color.Value.Black) tint.State = AmbientState.ValidZero;
                tint.Reason = same == false ? "SkyConflict" : "ScopeAndUnitUnknown";
            }
        }
        catch (Exception e) { Fail(ref tint, e.GetType().Name); }
        Publish(ref tint);
        if (pbr == null) return;

        var settings = Row(world, "Volume", route);
        settings.Parent = id;
        try
        {
            var volume = pbr.Lighting;
            if (volume == null) Missing(ref settings, "NoLightingVolume");
            else
            {
                settings.Id = Instance(volume);
                // The accessor returns by reference. Copy both values before reading.
                PbrSkySettings current = volume.Current;
                PbrSkySettings baseline = volume.Baseline;
                settings.Blend = current.IndoorBlend;
                settings.Indoor = RGB(current.IndoorColor);
                settings.Overrides = current.Overrides.HasAmbient;
                settings.BaseBlend = baseline.IndoorBlend;
                settings.Baseline = RGB(baseline.IndoorColor);
                settings.BaseOverrides = baseline.Overrides.HasAmbient;
                settings.Reason = "VolumeContextOnly";
            }
        }
        catch (Exception e) { Fail(ref settings, e.GetType().Name); }
        Publish(ref settings);
    }

    void SkyField(int id, string route, string name, SphericalHarmonicsL2 field, bool? same)
    {
        var row = Row(world, name, route, AmbientScope.SkyCandidate, id);
        row.SameSky = same;
        sh.Sample(ref row, field);
        if (row.Ready == true && same == false) Fail(ref row, "SkyConflict", AmbientState.Conflict);
        Publish(ref row);
    }

    void ReadAlternates(ITODSky active, int parent)
    {
        var simple = Row(world, "SimpleSH", "TODSkySimple", AmbientScope.Unknown);
        simple.Parent = parent;
        try
        {
            var value = active?.TryCast<TODSkySimple>();
            if (!value || !value.isActiveAndEnabled) Missing(ref simple, "NotActiveSimple");
            else
            {
                simple.Id = Entity(value);
                simple.ForceIndoor = value.ForceIndoor;
                sh.Sample(ref simple, value.SH);
                ComponentInfo(world, value.AmbientLight, "Simple", simple.Id);
            }
        }
        catch (Exception e) { Fail(ref simple, e.GetType().Name); }
        Publish(ref simple);

        var classic = Row(world, "RegisteredTOD", "TOD_Sky", AmbientScope.Unknown);
        classic.Parent = parent;
        try
        {
            var value = active?.TryCast<TOD_Sky>();
            if (!value || !value.isActiveAndEnabled || !value.Initialized) Missing(ref classic, "NotActiveClassic");
            else
            {
                classic.Id = Entity(value);
                classic.Zenith = value.SunZenith;
                classic.Unit = "Degrees";
                classic.Color = RGB(value.AmbientColor);
                if (classic.Color.Value.Black) classic.State = AmbientState.ValidZero;
            }
        }
        catch (Exception e) { Fail(ref classic, e.GetType().Name); }
        Publish(ref classic);
    }

    string SunRelation(int? id) => !(id > 0) ? "MissingSun" : registeredSun == 0 ? "RegistrationUnknown" :
        registeredSun == id ? "SameSun" : "DifferentSun";

    void ComponentInfo(AmbientStamp stamp, global::AmbientLight light, string route, int parent)
    {
        var c = Row(stamp, "AmbientComponent", route);
        c.Parent = parent;
        try
        {
            c.Id = Entity(light);
            if (!light) Missing(ref c, "NoComponent");
            else if (!light.isActiveAndEnabled || !light.IsInitialized) Missing(ref c, "InactiveOrNotInitialized");
            else c.Reason = "ComponentOnly";
        }
        catch (Exception e) { Fail(ref c, e.GetType().Name); }
        Publish(ref c);
    }

    void Settings(AmbientStamp stamp)
    {
        var settings = Row(stamp, "RenderSettings", "Unity");
        try
        {
            settings.Status = RenderSettings.ambientMode.ToString();
            settings.Color = RGB(RenderSettings.ambientSkyColor);
            settings.Ground = RGB(RenderSettings.ambientGroundColor);
            settings.Gain = RenderSettings.ambientIntensity;
            settings.Reason = "GlobalContextOnly";
        }
        catch (Exception e) { Fail(ref settings, e.GetType().Name); }
        Publish(ref settings);
        var global = Row(stamp, "AmbientProbe", "Unity", AmbientScope.Unknown);
        try { sh.Sample(ref global, RenderSettings.ambientProbe); }
        catch (Exception e) { Fail(ref global, e.GetType().Name); }
        Publish(ref global);
    }

    string EnvironmentAt(AmbientStamp stamp, string route, Vector3 point)
    {
        var env = Row(stamp, "Environment", route);
        try
        {
            var host = HostEnvironment.Instance;
            env.Id = Entity(host);
            if (!host) Missing(ref env, "NoManager");
            else
            {
                env.Area = host.GetEnvironmentByPos(point).ToString();
                env.Reason = "AreaOnly";
                env.Status = host.Environment.ToString();
                env.ExposureGrey = host.ExposureMiddleGrey;
                env.ExposureSpeed = host.ExposureSpeed;
            }
        }
        catch (Exception e) { Fail(ref env, e.GetType().Name); }
        Publish(ref env);
        return env.Area;
    }
}
