using System;
using System.Collections.Generic;
using CharacterBridge.Diagnostics;
using EFT.CameraControl;
using Il2CppInterop.Runtime.InteropTypes;
using RenderStackStructure.Core;
using RenderStackStructure.AmbientLightStructure;
using UnityEngine;
using StackAmbient = RenderStackStructure.AmbientLightStructure.AmbientLight;

namespace CharacterBridge;

internal sealed partial class AmbientObserver
{
    // These indices are valid only within a single observation stage. Even
    // Before and After of the same camera may have different renderers.
    readonly Dictionary<int, int> stackAliases = new();
    readonly Dictionary<int, int> lightAliases = new();

    void ViewCandidates(Camera camera, AmbientStamp stamp)
    {
        stackAliases.Clear();
        lightAliases.Clear();
        if (stamp.Stage == ProbeStep.Before)
        {
            stackStatus = "无匹配环境";
            try { ComponentInfo(stamp, camera.GetComponent<global::AmbientLight>(), "Camera", stamp.View); }
            catch (Exception e) { Failure(stamp, "AmbientComponent", "Camera", e); }
        }
        ReadStack(camera, stamp, "Manager");
        ReadStack(camera, stamp, "Camera");
        ReadStack(camera, stamp, "Global");
        // Observe global values during camera rendering too. These may be
        // changed by other renderers and are not eligible as a world source.
        Settings(stamp);
    }

    void ReadStack(Camera camera, AmbientStamp stamp, string route)
    {
        var row = Row(stamp, "Stack", route, AmbientScope.ViewLocal);
        RenderStack stack = null;
        CameraRenderer entry = null;
        try
        {
            switch (route)
            {
                case "Manager":
                    var manager = CameraManager.Instance?.TryCast<CameraManagerRs>();
                    stack = manager?._renderStack;
                    break;
                case "Camera":
                    var local = camera.GetComponent<RenderStackBehavior>();
                    if (local && local.isActiveAndEnabled) stack = local._renderStack;
                    break;
                case "Global":
                    if (RenderStackInstance.IsInitialized) stack = RenderStackInstance.Instance;
                    break;
            }
            int id = row.Stack = row.Id = Instance(stack);
            if (id == 0) Missing(ref row, "NoStack");
            else if (stackAliases.TryGetValue(id, out int original))
            {
                row.AliasOf = original;
                row.Reason = "SameStack";
                row.State = AmbientState.Alias;
                row.MatchedView = Log.Sources.At(original - 1).MatchedView;
                row.Ready = Log.Sources.At(original - 1).Ready;
                Publish(ref row);
                return;
            }
            else
            {
                entry = stack.FindRenderer(camera);
                var actual = entry?.Camera;
                row.MatchedView = Entity(actual);
                if (entry == null || !actual) Missing(ref row, "NoCameraEntry");
                else if (actual != camera || row.MatchedView != stamp.View)
                    Fail(ref row, "DifferentCamera", AmbientState.Conflict);
                else
                {
                    row.Parent = Instance(entry);
                    row.Reason = "CameraMatchOnly";
                }
            }
        }
        catch (Exception e) { Fail(ref row, e.GetType().Name); }
        int read = Publish(ref row);
        if (row.Stack == 0 || read == 0) return;
        stackAliases.Add(row.Stack, read);
        bool match = row.Ready == true;
        if (match)
        {
            bool found = false;
            try
            {
                var renderers = entry._renderers;
                int count = renderers?.Count ?? 0;
                for (int i = 0; i < count; ++i)
                {
                    var candidate = renderers[i]?.TryCast<AmbientLightRenderer>();
                    if (candidate == null) continue;
                    found = true;
                    ViewField(row, "CameraSH", candidate._ambientLight, candidate._recorded, Instance(candidate));
                }
                if (!found) MissingStackField(row, "CameraSH", "NoAmbientRenderer");
            }
            catch (Exception e) { MissingStackField(row, "CameraSH", e.GetType().Name, true); }
        }
        else MissingStackField(row, "CameraSH", row.Reason);

        // A feature exists independently of a camera entry. Retain it as
        // stack context only. It cannot fill in a failed camera association.
        try
        {
            bool found = false;
            var features = stack._features?._features;
            int count = features?.Count ?? 0;
            for (int i = 0; i < count; ++i)
            {
                var candidate = features[i]?.TryCast<StackAmbient>();
                if (candidate == null) continue;
                found = true;
                ViewField(row, "FeatureSH", candidate, null, row.Stack);
            }
            if (!found) MissingStackField(row, "FeatureSH", "NoAmbientFeature");
        }
        catch (Exception e) { MissingStackField(row, "FeatureSH", e.GetType().Name, true); }
    }

    void MissingStackField(in AmbientSource stack, string kind, string reason, bool failed = false)
    {
        var row = Row(stack.Stamp, kind, stack.Route, kind == "CameraSH" ? AmbientScope.ViewLocal : AmbientScope.Unknown);
        row.Stack = stack.Id;
        row.MatchedView = stack.MatchedView;
        Fail(ref row, reason, failed ? AmbientState.Failed : AmbientState.Missing);
        Publish(ref row);
    }

    void ViewField(in AmbientSource stack, string kind, StackAmbient light, bool? recorded, int parent)
    {
        var row = Row(stack.Stamp, kind, stack.Route, kind == "CameraSH" ? AmbientScope.ViewLocal : AmbientScope.Unknown);
        row.Stack = stack.Id;
        row.MatchedView = stack.MatchedView;
        row.Recorded = recorded;
        row.Parent = parent;
        try
        {
            row.Id = Instance(light);
            if (row.Id == 0) Missing(ref row, "NoAmbientLight");
            else if (lightAliases.TryGetValue(row.Id, out int original))
            {
                ref var first = ref Log.Sources.At(original - 1);
                row.AliasOf = original;
                row.SkyId = first.SkyId;
                row.State = AmbientState.Alias;
                row.Ready = first.Ready;
                row.Reason = "SameAmbientLight";
            }
            else
            {
                row.SkyId = Instance(light._sky);
                row.Status = row.SkyId == 0 ? "NoSkyLink" : row.SkyId == registeredSky ?
                    "RegisteredSky" : row.SkyId == weatherSky ? "WeatherSky" : "OtherSky";
                sh.Sample(ref row, light.Harmonics);
                if (row.Ready == true)
                    row.Reason = stack.Ready != true ? "NoMatchingView" :
                        recorded == false ? "NotRecorded" : "PhaseUnverified";
            }
        }
        catch (Exception e) { Fail(ref row, e.GetType().Name); }
        int saved = Publish(ref row);
        if (row.Id != 0 && saved > 0 && row.AliasOf == 0) lightAliases.TryAdd(row.Id, saved);
        if (stack.Stamp.Stage == ProbeStep.Before && kind == "CameraSH" && row.Ready == true)
            stackStatus = recorded == true ? "相机匹配 · 已记录" : "相机匹配 · 未记录";
    }
}
