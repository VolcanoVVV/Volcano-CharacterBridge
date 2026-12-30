using System;
using EFT.Weather;
using UnityEngine;

namespace CharacterBridge;

// One sample for the entire world, including the first-person host parts.
// Never query TOD or the weather providers on the camera hot path.
internal sealed class WorldEnvironment(Action<string> log)
{
    internal readonly SceneWeather Weather = new();
    internal WaterContact.Sample Water { get; private set; }
    WorldWater sources;
    EFT.GameWorld world;
    float next;
    int epoch;
    bool skyWarning, scatterWarning, weatherWarning, windWarning, observed;
    TOD_Camera worldDome;
    Camera lastCamera;
    float nextDomeCheck;
    string reportedProvider;
    bool providerWarning;

    // Reuse the world's own camera component, never the scope, minimap or
    // the first sky in the scene. No search is made on the draw path.
    TOD_Sky ActiveSky(float now, out string provider)
    {
        provider = "TOD";
        var sky = TOD_Sky.Instantiated ? TOD_Sky.Instance : null;
        if (sky && sky.isActiveAndEnabled && sky.Initialized) return sky;
        provider = !sky ? "无单例" : !sky.isActiveAndEnabled ? "天空未启用" : "天空初始化中";
        var main = EFT.CameraControl.CameraManager.Instance?.Camera;
        if (!main) return null;
        if (main != lastCamera || (!worldDome && now >= nextDomeCheck))
        {
            nextDomeCheck = now + 1;
            lastCamera = main;
            worldDome = main.GetComponent<TOD_Camera>();
        }
        var alternate = worldDome && worldDome.isActiveAndEnabled ? worldDome.sky : null;
        if (!alternate || !alternate.isActiveAndEnabled || !alternate.Initialized) return null;
        provider = "主摄像机 TOD";
        return alternate;
    }

    float ReadDay(float now, out string provider, out TOD_Sky sky, out float rawDegrees,
        out Color? rawAmbient, out Color? scatter)
    {
        rawDegrees = -1;
        rawAmbient = scatter = null;
        sky = ActiveSky(now, out provider);
        if (!sky)
        {
            Portrait.SetSunZenith(-1);
            return -1;
        }
        float degrees = rawDegrees = sky.SunZenith;
        if (!(degrees >= 0 && degrees <= 180))
        {
            provider = "时段无效";
            Portrait.SetSunZenith(-1);
            return -1;
        }
        float day = LightingRig.SolarWindow(degrees);
        // The optional scatter query must not discard a valid ambient
        // reading (including black), or vice versa.
        Color ambient = new(-1, -1, -1);
        try { ambient = sky.AmbientColor; rawAmbient = ambient; }
        catch (Exception error)
        {
            if (!skyWarning) log("Sky ambient unavailable: " + error.Message);
            skyWarning = true;
        }
        try
        {
            if (day > 0 && sky.Components != null && sky.Components.DomeTransform)
                scatter = sky.SampleSkyColor();
        }
        catch (Exception error)
        {
            if (!scatterWarning) log("Sky scatter unavailable: " + error.Message);
            scatterWarning = true;
        }
        Portrait.SampleDaySky(degrees, ambient, scatter);
        return day;
    }

    internal void Reset()
    {
        if (world == null && !observed && sources == null) return;
        world = null;
        sources?.Dispose();
        sources = null;
        Water = null;
        skyWarning = weatherWarning = windWarning = observed = false;
        Weather.Clear();
        worldDome = null;
        lastCamera = null;
        reportedProvider = null;
        scatterWarning = providerWarning = false;
        Portrait.ResetDayWorld();
    }

    internal void Refresh(EFT.GameWorld current, PortraitConfiguration options)
    {
        var observer = options.Workshop?.Ambient;
        if (!current) { observer?.Leave(); Reset(); return; }
        float now = Time.unscaledTime;
        if (world != current)
        {
            Reset();
            world = current;
            ++epoch;
            next = now;
            sources = new WorldWater(log);
            Water = sources.Sample;
        }
        Weather.Wind = options.RainWind;
        Weather.Movement = options.RainMovement;
        observer?.WorldEpoch(epoch, now);
        if (now < next) return;
        next = now + .25f;
        float day = -1;
        string source;
        TOD_Sky sky = null;
        float angle = -1;
        Color? ambient = null, scatter = null;
        try { day = ReadDay(now, out source, out sky, out angle, out ambient, out scatter); }
        catch (Exception error)
        {
            Portrait.SetSunZenith(-1);
            source = "时段读取异常";
            if (!providerWarning) log("Daylight unavailable: " + error.Message);
            providerWarning = true;
        }
        Portrait.DayProvider = source;
        if (reportedProvider != source)
        {
            reportedProvider = source;
            log($"Lighting 3.5 sky provider={source} epoch={epoch} timeKnown={day >= 0}");
        }

        var sample = Climate.Sample(false, false, false, 0, 0, 0, 10, 0, 0, day, epoch);
        float drift = 0;
        try
        {
            var weather = WeatherController.Instance;
            var curve = weather?.WeatherCurve;
            var season = Seasons.Controller;
            var wind = curve?.Wind ?? Vector2.zero;
            // ISeasonsController no longer exposes snow depth. SnowHistory
            // integrates actual precipitation independently for each surface.
            sample = Climate.Sample(curve != null, season != null, season?.Season == ESeason.Winter,
                curve?.Rain ?? 0, curve?.Fog ?? 0, 0, curve?.Temperature ?? 10, wind.x, wind.y, day, epoch);
            if (curve != null)
            {
                try
                {
                    var controller = weather.WindController?.TryCast<WindController>();
                    if (controller) drift = controller.RainWindMultiplier;
                }
                catch (Exception error)
                {
                    if (!windWarning) log("Rain wind unavailable: " + error.Message);
                    windWarning = true;
                }
            }
        }
        catch (Exception error)
        {
            if (!weatherWarning) log("Weather unavailable: " + error.Message);
            weatherWarning = true;
        }
        var previous = Weather.Current;
        if (!observed || sample.Weather != previous.Weather || sample.Cold != previous.Cold ||
            sample.DaylightKnown != previous.DaylightKnown)
            log($"Scene climate known={sample.Weather} winter={sample.Cold} rain={sample.Rain:F3} snow={sample.Snow:F3} fog={sample.Fog:F4} daylight={sample.DaylightKnown} wind={drift:F2}");
        observed = true;
        Weather.Publish(sample, drift, now);
        observer?.ReadWorld(now, sky, source, angle, ambient, scatter);
    }
}
