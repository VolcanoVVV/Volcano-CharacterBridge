using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CharacterBridge.Diagnostics;
using UnityEngine;

namespace CharacterBridge;

internal sealed partial class AmbientObserver
{
    sealed class Group
    {
        internal int Id, Actor, Anchor, Renderer;
        internal int Query, QueryFrame, Coverage, Count, Consumers;
        internal float QueryTime;
        internal int OpaqueSample, OpaqueOrder;
    }

    sealed class Subject
    {
        internal int Sample, Frame = -1, AreaFrame = -1;
        internal float Time, Next;
        internal string Area, SampleArea;
        internal AmbientVec Last, Current;
    }

    // The original light group belongs to the lifetime of one registration.
    // Several groups can reference the same skeleton anchor. Host surfaces
    // without a shared bone remain separate, even when role names match.
    readonly ConditionalWeakTable<object, Group> groups = new();
    readonly Dictionary<int, Subject> subjects = new();
    Group group;
    AmbientDraw draw;
    int nextQuery;

    void ClearSubjects()
    {
        groups.Clear();
        subjects.Clear();
        ResetPass();
    }

    void ResetPass()
    {
        group = null;
        draw = default;
    }

    internal void CancelDraw(Exception e)
    {
        Log.Reject("Submission." + e.GetType().Name);
        ResetPass();
    }

    bool Matches(object key) => group != null && groups.TryGetValue(key, out var found) && found == group;
    bool Capturing(object key) => sampled && Matches(key);

    AmbientDraw BaseDraw() => new()
    {
        Stamp = view with { Stage = ProbeStep.Submit },
        Primary = primary, Device = device, ViewKind = viewKind, ViewArea = area,
        Width = width, Height = height, Hdr = hdr, Camera = cameraPosition,
        WorldSample = world.Sample, WorldAge = world.Sample != 0 ? view.Time - world.Time : null,
        QueryFrame = -1, Mode = Portrait.CurrentDay.ToString()
    };

    void NoDraw(string why)
    {
        var missed = BaseDraw();
        missed.Reason = why;
        missed.Path = "Bypass";
        missed.Pass = "View";
        Log.Draws.Add(missed);
    }

    internal void StartDraw(object key, Renderer renderer, Transform anchor, Transform head, bool host,
        bool preview, bool inline, string role, float range, Camera camera, bool glass)
    {
        var cost = new Cost(true);
        try
        {
            ResetPass();
            if (!groups.TryGetValue(key, out var next))
            {
                int bone = Entity(anchor);
                int fallback = bone == 0 ? Entity(head) : 0;
                int skin = Entity(renderer);
                next = new Group
                {
                    Id = ++nextId, Anchor = bone, Renderer = skin, QueryFrame = -1,
                    Actor = bone != 0 ? bone : fallback != 0 ? fallback : skin != 0 ? skin : ++nextId
                };
                groups.Add(key, next);
            }
            if (sampled && Entity(camera) != view.View) { Log.Uncovered++; return; }
            group = next;
            if (!sampled) return;
            draw = BaseDraw();
            draw.Stamp = draw.Stamp with { Actor = next.Actor, Group = next.Id };
            draw.DrawOrder = ++drawOrder;
            draw.Anchor = next.Anchor;
            draw.Renderer = next.Renderer;
            draw.Pass = glass ? "Glass" : "Opaque";
            draw.Host = host;
            draw.Preview = preview;
            draw.Inline = inline;
            draw.Range = range;
            draw.Role = role;
        }
        finally { FinishCost(cost); }
    }

    void FinishCost(in Cost cost)
    {
        if (sampled)
        {
            draw.Micros += AmbientJournal.Micros(cost.Elapsed);
            draw.Bytes += cost.Bytes;
        }
        Account(cost, ProbeStep.Submit);
    }

    // A query may land between two 20 Hz capture batches. Preserve its true
    // frame and timestamp. The next receiver row links back to that group.
    internal void Query(object key, Portrait.SkyReading reading, int legacyEpoch, int legacyActor)
    {
        if (!Matches(key)) return;
        var cost = new Cost(true);
        try
        {
            var owner = group;
            int count = reading.hits;
            owner.Query = 0;
            if (!Log.Rays.Reserve(Math.Max(1, count))) return;
            owner.Query = ++nextQuery;
            owner.QueryFrame = view.Frame;
            owner.QueryTime = reading.lastQuery;
            owner.Count = reading.rays;
            owner.Coverage = owner.Consumers = 0;
            var stamp = view with
            {
                Stage = ProbeStep.Submit, Actor = owner.Actor, Group = owner.Id,
                Sample = sampled ? view.Sample : ++nextSample
            };
            var ray = new AmbientRay
            {
                Stamp = stamp, LegacyActor = legacyActor, LegacyEpoch = legacyEpoch, Id = owner.Query,
                Count = count, QueryTime = reading.lastQuery
            };
            if (count != reading.rays) Log.Reject("Query.TraceCount");
            if (count == 0)
            {
                ray.Placeholder = true;
                ray.Kind = "Untested";
                Log.Rays.Add(ray);
            }
            for (int i = 0; i < count; ++i)
            {
                var hit = reading.path[i];
                owner.Coverage |= 1 << (int)hit.kind;
                ray.Index = i;
                ray.Kind = hit.kind.ToString();
                ray.Offset = Relative(V(hit.origin));
                ray.Direction = V(hit.direction);
                ray.Max = hit.limit;
                ray.Hit = hit.distance;
                ray.Layer = hit.layer;
                Log.Rays.Add(ray);
            }
            Log.Queries++;
        }
        finally { FinishCost(cost); }
    }

    void LinkQuery(Portrait.SkyReading reading)
    {
        if (group.Query == 0 || reading != null && group.QueryTime != reading.lastQuery)
        {
            if (reading != null && group.Query == 0)
            {
                draw.BeforeStart = true;
                draw.QueryTime = reading.lastQuery > 0 ? reading.lastQuery : null;
                draw.Reused = true;
                Log.PreRoll++;
            }
            return;
        }
        draw.Query = group.Query;
        draw.QueryTime = group.QueryTime;
        draw.QueryFrame = group.QueryFrame;
        draw.Rays = group.Count;
        draw.Coverage = group.Coverage;
        draw.Reused = group.Consumers++ != 0 || group.QueryFrame != view.Frame;
        if (draw.Reused) Log.Reuses++;
    }

    internal void Lamp(object key, Light light, string status, Color color, float power)
    {
        if (!Capturing(key)) return;
        var cost = new Cost(true);
        try
        {
            var row = Row(draw.Stamp, "Lamp", "Shortlist", AmbientScope.LocalLight);
            row.DrawOrder = draw.DrawOrder;
            row.Reason = "LocalOnly";
            row.Status = status;
            draw.LampTests++;
            if (status.StartsWith("Accepted", StringComparison.Ordinal))
            {
                row.LampPower = power;
                row.LampColor = RGB(color);
            }
            else draw.BlockedLamps++;
            try
            {
                row.Id = Entity(light);
                LightInfo(ref row, light);
                if (light) { row.Range = light.range; row.Type = light.type.ToString(); }
                else Missing(ref row, "Destroyed");
            }
            catch (Exception e) { Fail(ref row, e.GetType().Name); }
            Publish(ref row);
        }
        finally { FinishCost(cost); }
    }

    void ActorProbe(Vector3 point, Renderer renderer)
    {
        draw.Position = Relative(V(point));
        if (!subjects.TryGetValue(group.Actor, out var subject))
            subjects.Add(group.Actor, subject = new Subject());
        if (subject.AreaFrame != view.Frame)
        {
            subject.AreaFrame = view.Frame;
            subject.Area = EnvironmentAt(draw.Stamp, "Actor", point);
        }
        subject.Current = draw.Position.Value;
        draw.Area = subject.Area;
        float movement = V(point).Minus(subject.Last).Sqr;
        bool stale = subject.Sample == 0 || movement > 4 || subject.SampleArea != subject.Area ||
            view.Time >= subject.Next || view.Time < subject.Time;
        if (subject.Frame != view.Frame && stale)
        {
            var stamp = draw.Stamp with { Sample = ++nextSample };
            var probe = Row(stamp, "ActorProbe", "Interpolated", AmbientScope.TotalLocal);
            probe.Area = subject.Area;
            probe.Parent = group.Renderer;
            probe.DrawOrder = draw.DrawOrder;
            try
            {
                if (badProbe) Fail(ref probe, badProbeReason, AmbientState.Bypass);
                else if (!renderer) Missing(ref probe, "InvalidRenderer");
                else
                {
                    var dataset = LightmapSettings.lightProbes;
                    probe.Id = Entity(dataset);
                    probe.Probes = dataset ? dataset.count : 0;
                    if (!(probe.Probes > 0)) Missing(ref probe, "NoProbes");
                    else if (!sh.Ready) Fail(ref probe, "SH." + sh.Check, AmbientState.Bypass);
                    else
                    {
                        LightProbes.GetInterpolatedProbe(point, renderer, out var sample);
                        sh.Sample(ref probe, sample);
                        if (probe.Ready == true) probe.Reason = "LocalMixUnverified";
                    }
                }
            }
            catch (Exception e)
            {
                badProbe = true;
                badProbeReason = "Disabled." + e.GetType().Name;
                Fail(ref probe, badProbeReason);
            }
            subject.Sample = Publish(ref probe) == 0 ? 0 : stamp.Sample;
            subject.Last = V(point);
            subject.Time = view.Time;
            subject.Next = view.Time + (draw.Range >= 10 || movement < .0004f || badProbe ? .5f : .2f);
            subject.Frame = view.Frame;
            subject.SampleArea = subject.Area;
        }
        draw.ProbeSample = subject.Sample;
        if (subject.Sample != 0) draw.ProbeAge = view.Time - subject.Time;
    }

    internal void Bypass(object key, string reason)
    {
        if (!Capturing(key)) return;
        draw.Path = reason;
        draw.Reason = reason;
        Log.Draws.Add(draw);
        ResetPass();
    }

    static void Bind(ref AmbientDraw row, Vector4 top, Vector4 bottom, Vector4 sun)
    {
        row.Committed = true;
        row.Up = Packed(top);
        row.Down = Packed(bottom);
        row.Contact = bottom.w;
        row.Sun = Packed(sun);
        row.Power = sun.w;
        row.Direct = row.Sun.ReceiverY * Math.Clamp(sun.w, 0, 1);
        row.Field = row.Up.ReceiverY + row.Direct;
    }

    internal void Glass(object key, Vector4 top, Vector4 bottom, Vector4 sun, Vector4 curve)
    {
        if (!Capturing(key)) return;
        var cost = new Cost(true);
        draw.GlassReuse = true;
        draw.Unified = true;
        draw.Glass = curve.x;
        draw.DayMix = top.w;
        draw.Path = "Glass";
        if (group.OpaqueSample == view.Sample)
        {
            draw.RelayFrom = group.OpaqueOrder;
            draw.Reason = top.w > 0 ? "OpaqueRelay" : "RelayOff";
            LinkQuery(null);
            if (subjects.TryGetValue(group.Actor, out var state) && state.AreaFrame == view.Frame)
            {
                draw.Area = state.Area;
                draw.ProbeSample = state.Sample;
                draw.Position = state.Current;
                if (state.Sample != 0) draw.ProbeAge = view.Time - state.Time;
            }
        }
        else draw.Reason = "NoOpaqueForThisView";
        if (top.w > 0) Bind(ref draw, top, bottom, sun);
        FinishCost(cost);
        Log.Draws.Add(draw);
        ResetPass();
    }

    internal void Commit(object key, Renderer skin, Transform anchor, Portrait.LightReport r, Vector3 center,
        Light sun, int layer, Color top, Color bottom, Color emitter, float strength, Vector4 up, Vector4 down,
        Vector4 direct, Color diffuse, float limit, float roofStrength, float projection, bool sealedRoom, bool cutOff)
    {
        if (!Capturing(key)) return;
        var cost = new Cost(true);
        try
        {
            draw.Path = r.path;
            draw.Unified = r.unified;
            draw.Native = r.incident;
            draw.Layer = layer;
            draw.Reason = !worldView ? "NonWorld" : hideout ? "Hideout" : studio ? "Studio" : device == "Night" ? "NightVision" :
                draw.Host ? "Host" : draw.Inline ? "Inline" : r.incident ? "Deferred" : !r.unified ? "NotUnified" :
                r.path != "SceneReceiver" ? r.path : world.Sample == 0 ? "AwaitWorld" :
                draw.WorldAge > .55f ? "StaleWorld" : "Unverified";
            var v = r.dayReading;
            if (v != null)
            {
                draw.HasLegacy = true;
                draw.LegacyActor = v.actor; draw.LegacyEpoch = v.epoch; draw.Mode = v.mode.ToString();
                draw.DaySource = v.provider; draw.Active = v.available; draw.Held = v.held;
                draw.Frozen = v.frozen; draw.LegacyValid = r.skyValid;
                draw.SkyAge = v.skyAge; draw.Zenith = r.zenith; draw.Level = v.skyLevel;
                draw.Roof0 = v.rawCover; draw.Roof = r.cover;
                draw.Blocked0 = v.rawBlocked; draw.Blocked = r.blocked;
                draw.Wall0 = v.rawEnclosure; draw.Wall = r.enclosure;
                draw.Side0 = v.rawSide; draw.Side = r.side;
                draw.Directions = v.directions; draw.Measured = v.measured;
                draw.Open = v.open; draw.Solar = v.solar;
                draw.T = v.reach; draw.Goal = projection; draw.Bright = v.bright;
            }
            LinkQuery(v);
            draw.SourceTop = RGB(r.upper); draw.SourceBase = RGB(r.lower);
            draw.RawTop = RGB(top); draw.RawBase = RGB(bottom);
            draw.RawSun = RGB(emitter); draw.RawPower = strength;
            draw.Energy = RGB(diffuse); draw.E = draw.Energy.ReceiverY; draw.Limit = limit;
            draw.RoofStrength = roofStrength; draw.Sealed = sealedRoom; draw.Cut = cutOff;
            draw.Shade = r.shade; draw.Fill = r.skyFill; draw.Minimum = r.minimum;
            draw.DayMix = r.dayMix; draw.SharedMix = r.sharedMix; draw.Glass = r.glass;
            draw.Lamps = r.count; draw.LegacyDirect = r.sun;
            Bind(ref draw, up, down, direct);
            if (draw.Pass == "Opaque")
            {
                group.OpaqueOrder = draw.DrawOrder;
                group.OpaqueSample = view.Sample;
            }
            if (worldView && !draw.Preview && !hideout && !studio)
            {
                var source = Row(draw.Stamp, "ActorSun", "ActorShadows", AmbientScope.KeyLight);
                source.DrawOrder = draw.DrawOrder;
                try
                {
                    source.Id = Entity(sun);
                    LightInfo(ref source, sun);
                    draw.Light = source.Light;
                    source.Status = SunRelation(draw.Light);
                    if (!sun) Missing(ref source, "NoActorSun");
                    else source.Reason = "DirectOnly";
                }
                catch (Exception e) { Fail(ref source, e.GetType().Name); }
                Publish(ref source);
                if (!draw.Host) ActorProbe(anchor ? anchor.position : center, skin);
            }
        }
        finally
        {
            FinishCost(cost);
            Log.Draws.Add(draw);
            ResetPass();
        }
    }
}
