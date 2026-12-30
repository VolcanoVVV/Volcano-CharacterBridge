using System;
using System.Collections.Generic;
using System.Diagnostics;
using CharacterBridge.Diagnostics;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace CharacterBridge;

// Owned by a single Ctrl+F2 session on the main thread. Nothing here selects
// a renderer, changes a command buffer or writes to the host or the solver.
internal sealed partial class AmbientObserver
{
    [ThreadStatic] internal static AmbientObserver Current;
    internal readonly AmbientJournal Log = new();
    readonly AmbientCadence cadence = new();
    readonly AmbientHarmonics sh = new();
    readonly Action<string> log;
    readonly Dictionary<ulong, int> entities = new();
    readonly Dictionary<nint, int> instances = new();
    readonly Dictionary<int, string> names = new();
    readonly Dictionary<(string kind, string route, int view, int subject), (int id, int revision)> revisions = new();
    readonly Dictionary<int, AmbientStamp> pending = new();
    readonly Dictionary<int, float> nextLate = new();
    readonly Dictionary<int, string> viewAreas = new();
    int nextId, nextSample, nextSequence, epoch, worldKey = -1, frame = -1;
    float previousTime = -1;
    AmbientStamp world, view;
    AmbientVec origin, cameraPosition;
    bool hasOrigin, sampled, waitingAfter, worldView, primary, studio, hideout, sharing, stopped;
    string device, viewKind, area, space = "Unknown", providerStatus = "等待世界", stackStatus = "等待视图";
    int drawOrder, width, height;
    bool hdr;
    internal string Status => $"SH {sh.Check} · {providerStatus} · {stackStatus}\n" +
        $"{Log.Batches} 批 / {Log.Views} 视图 / {Log.Draws.Count} 受光记录 · 跳过 {Log.Uncovered} · 异常 {Log.Faults}";

    internal AmbientObserver(Action<string> logger) => log = logger;

    int Entity(UnityEngine.Object value)
    {
        if (!value) return 0;
        ulong key = value.GetEntityId().m_rawData;
        if (!entities.TryGetValue(key, out int id)) entities.Add(key, id = ++nextId);
        return id;
    }

    // IL2CPP interface proxies for the same instance may be distinct managed
    // wrappers. Use the handle only locally for identity, never write it out.
    int Instance(IIl2CppObjectBase value)
    {
        if (value is null || value.WasCollected) return 0;
        var key = value.Pointer;
        if (key == 0) return 0;
        if (!instances.TryGetValue(key, out int id)) instances.Add(key, id = ++nextId);
        return id;
    }

    string TypeName(IIl2CppObjectBase value, int id)
    {
        if (value is null || id == 0) return null;
        if (names.TryGetValue(id, out var name)) return name;
        try { name = value.TryCast<Il2CppSystem.Object>()?.GetIl2CppType()?.FullName ?? value.GetType().Name; }
        catch { name = value.GetType().Name; }
        names[id] = name;
        return name;
    }

    internal static AmbientVec V(Vector3 v) => new(v.x, v.y, v.z);
    internal static AmbientVec RGB(Color c) => new(c.r, c.g, c.b);
    internal static AmbientVec Packed(Vector4 v) => new(v.x, v.y, v.z);
    AmbientVec Relative(AmbientVec v)
    {
        if (!hasOrigin && v.Finite) { origin = v; hasOrigin = true; }
        return v.Minus(origin);
    }

    internal readonly struct Cost
    {
        readonly long ticks, bytes;
        internal Cost(bool start)
        {
            ticks = Stopwatch.GetTimestamp();
            bytes = GC.GetAllocatedBytesForCurrentThread();
        }
        internal long Elapsed => Stopwatch.GetTimestamp() - ticks;
        internal long Bytes => GC.GetAllocatedBytesForCurrentThread() - bytes;
    }

    void Account(in Cost start, ProbeStep step)
    {
        long elapsed = start.Elapsed;
        Log.Ticks += elapsed;
        Log.Allocated += start.Bytes;
        if (step == ProbeStep.World) Log.WorldTicks += elapsed;
        else if (step == ProbeStep.Submit) Log.ActorTicks += elapsed;
        else Log.CameraTicks += elapsed;
    }

    AmbientSource Row(AmbientStamp stamp, string kind, string route, AmbientScope scope = AmbientScope.Context, int id = 0)
        => new()
        {
            Stamp = stamp, Kind = kind, Route = route, Id = id, Scope = scope, Space = space,
            State = AmbientState.Valid, Reason = "Unverified", Micros = Stopwatch.GetTimestamp(),
            Bytes = GC.GetAllocatedBytesForCurrentThread()
        };

    internal static void Fail(ref AmbientSource row, string reason, AmbientState state = AmbientState.Failed)
    {
        row.State = state;
        row.Reason = reason;
        row.Ready = false;
    }

    static void Missing(ref AmbientSource row, string reason) => Fail(ref row, reason, AmbientState.Missing);

    static bool Finite(in AmbientSource r)
    {
        static bool F(float? n) => !n.HasValue || float.IsFinite(n.Value);
        return F(r.Hour) && F(r.Zenith) && F(r.Visibility) && F(r.Clear) && F(r.Clouds) && F(r.Fog) &&
            F(r.ForceIndoor) && F(r.Blend) && F(r.BaseBlend) && F(r.Intensity) && F(r.Gain) &&
            F(r.ExposureGrey) && F(r.ExposureSpeed) && F(r.Range) && F(r.LampPower) &&
            r.SunDirection?.Finite != false && r.SkyDirection?.Finite != false && r.SunColor?.Finite != false &&
            r.Color?.Finite != false && r.Ground?.Finite != false && r.Indoor?.Finite != false &&
            r.Baseline?.Finite != false && r.LampColor?.Finite != false && r.Directions?.Finite != false;
    }

    int Publish(ref AmbientSource row)
    {
        if (row.State != AmbientState.Failed && !Finite(row)) Fail(ref row, "NonFinite");
        if (row.State == AmbientState.Failed) Log.Reject(row.Kind + "." + row.Reason);
        if (row.State is AmbientState.Valid or AmbientState.ValidZero) row.Ready ??= true;
        // An absent provider is a revision too. Returning to the same object
        // after a gap may not silently resume any history.
        int subject = row.Scope == AmbientScope.LocalLight ? row.Id : row.Stamp.Actor;
        var key = (row.Kind, row.Route, row.Stamp.View, subject);
        revisions.TryGetValue(key, out var old);
        row.Revision = old.revision == 0 || old.id != row.Id ? old.revision + 1 : old.revision;
        revisions[key] = (row.Id, row.Revision);
        row.Ordinal = Log.Sources.Count + 1;
        row.Micros = AmbientJournal.Micros(Stopwatch.GetTimestamp() - row.Micros);
        row.Bytes = GC.GetAllocatedBytesForCurrentThread() - row.Bytes;
        return Log.Sources.Add(row) ? row.Ordinal : 0;
    }

    void Failure(AmbientStamp stamp, string kind, string route, Exception exception)
    {
        var row = Row(stamp, kind, route);
        Fail(ref row, exception.GetType().Name);
        Publish(ref row);
    }

    internal void TestResult(AmbientStamp stamp, string name, AmbientSix? values, string check)
    {
        var row = Row(stamp, "SHCheck", name);
        row.Space = "Reference";
        row.Check = check;
        row.Directions = values;
        if (check != "Pass") Fail(ref row, check);
        else row.Reason = "ReferenceOnly";
        Publish(ref row);
    }

    void ReleaseScope()
    {
        if (Current == this) Current = null;
        Log.MissedLate += pending.Count;
        pending.Clear(); nextLate.Clear(); viewAreas.Clear();
        entities.Clear(); instances.Clear(); names.Clear(); revisions.Clear();
        ClearSubjects();
        ClearCandidates();
        world = view = default;
        frame = -1; previousTime = -1; hasOrigin = sampled = waitingAfter = false;
        providerStatus = "等待世界"; stackStatus = "等待视图";
    }

    internal void Leave()
    {
        if (stopped || worldKey < 0) return;
        worldKey = -1;
        ++epoch;
        ReleaseScope();
    }

    internal void WorldEpoch(int key, float now)
    {
        if (stopped) return;
        if (key != worldKey || now < previousTime)
        {
            ReleaseScope();
            worldKey = key;
            ++epoch;
        }
        previousTime = now;
    }

    internal AmbientJournal Detach()
    {
        if (stopped) return Log;
        stopped = true;
        ReleaseScope();
        return Log;
    }

    internal void Before(Camera camera, bool isWorld, bool isPrimary, Portrait.Vision sensor,
        bool isStudio, bool inHideout, bool shared)
    {
        if (stopped) return;
        if (Log.Dropped != 0) { Log.LostViews++; return; }
        var cost = new Cost(true);
        try
        {
            int index = Time.frameCount;
            float now = Time.unscaledTime;
            if (index < frame || now < previousTime)
            {
                ReleaseScope();
                ++epoch;
            }
            previousTime = now;
            if (index != frame)
            {
                Log.MissedLate += pending.Count;
                pending.Clear();
                frame = index;
                sampled = cadence.Visit(epoch, index, now);
                Log.Batches = cadence.Batches;

            }
            waitingAfter = false;
            view = default;
            worldView = isWorld;
            primary = isPrimary;
            studio = isStudio;
            hideout = inHideout;
            sharing = shared;
            drawOrder = 0;
            ResetPass();
            if (sampled || worldView)
            {
                int id = Entity(camera);
                view = new AmbientStamp(epoch, sampled ? ++nextSample : 0, sampled ? Log.Batches : 0,
                    index, now, ProbeStep.Before, id, ++nextSequence);
                if (sampled)
                {
                    device = sensor.ToString();
                    viewKind = isWorld ? isPrimary ? "Primary" : "Optic" : "Other";
                    var position = camera.transform.position;
                    cameraPosition = Relative(V(position));
                    width = camera.pixelWidth; height = camera.pixelHeight; hdr = camera.allowHDR;
                    area = null;
                    if (isWorld)
                    {
                        area = EnvironmentAt(view, "Camera", position);
                        if (!viewAreas.TryGetValue(id, out var lastArea) || lastArea != area)
                            nextLate.Remove(id);
                        viewAreas[id] = area;
                        if (!inHideout && !isStudio)
                        {
                            ViewCandidates(camera, view);
                            waitingAfter = !nextLate.TryGetValue(id, out float due) || now >= due;
                        }
                    }
                }
                Current = this;
            }
        }
        catch (Exception e)
        {
            Current = null;
            Log.Uncovered++;
            Failure(view, "View", "Before", e);
        }
        finally { Account(cost, ProbeStep.Before); }
    }

    internal void EndSubmission(bool completed)
    {
        if (Current != this) return;
        Current = null;
        if (!sampled) return;
        var cost = new Cost(true);
        try
        {
            if (!worldView && drawOrder == 0) { Log.Skipped++; return; }
            ++Log.Views;
            if (!completed || drawOrder == 0)
            {
                ++Log.Uncovered;
                string why = !completed ? "SubmissionFailed" : !sharing ? "UnsharedOrFallback" :
                    studio ? "StudioNoReceiver" : hideout ? "Hideout" : "NoParticipant";
                NoDraw(why);
            }
            if (waitingAfter)
            {
                if (pending.ContainsKey(view.View)) Log.MissedLate++;
                pending[view.View] = view;
                nextLate[view.View] = view.Time + .25f;
            }
        }
        catch (Exception e) { Log.Reject("End." + e.GetType().Name); }
        finally { Account(cost, ProbeStep.Before); }
    }

    internal void After(Camera camera)
    {
        if (pending.Count == 0 || stopped) return;
        var cost = new Cost(true);
        try
        {
            if (!pending.Remove(Entity(camera), out var before)) return;
            if (before.Frame != Time.frameCount || before.Epoch != epoch || before.Time > Time.unscaledTime)
            {
                ++Log.MissedLate;
                return;
            }
            ViewCandidates(camera, before with { Stage = ProbeStep.After, Time = Time.unscaledTime });
        }
        catch (Exception e) { Log.Reject("After." + e.GetType().Name); }
        finally { Account(cost, ProbeStep.After); }
    }
}
