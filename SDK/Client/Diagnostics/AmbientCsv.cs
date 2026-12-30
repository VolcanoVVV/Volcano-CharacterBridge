using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace CharacterBridge.Diagnostics;

internal sealed partial class AmbientJournal
{
    // Executed on the writer thread after detachment. The three files share a
    // sample key. Ordinals point to one actual read, even for aliased stacks.
    internal void Write(TextWriter sources, TextWriter draws, TextWriter queries)
    {
        var src = new Table(sources, Session);
        var draw = new Table(draws, Session);
        var ray = new Table(queries, Session);
        src.Header("ordinal,kind,route,scope,sourceId,sourceRevision,parentId,stackId,aliasOf," +
            "matchedViewId,skyId,sameSky,type,state,reason,status,ready,recorded,selfTest,space,conversion," +
            "day,phase,dayEvidence,hour,zenith,zenithUnit,sunVisibility,clear,cloudiness,fogginess,lightId," +
            "enabled,mask,intensity,sunDX,sunDY,sunDZ,skyDX,skyDY,skyDZ,sunR,sunG,sunB," +
            "colorR,colorG,colorB,groundR,groundG,groundB,gain,forceIndoor,indoorBlend,hasAmbient," +
            "indoorR,indoorG,indoorB,baselineBlend,baselineAmbient,baselineR,baselineG,baselineB," +
            "area,exposureMiddleGrey,exposureSpeed,probeCount,range,lampPower,lampR,lampG,lampB," +
            "drawOrder,negativeCoefficients,negativeChannels,elapsedUs,managedBytes," +
            Axes("raw") + "," + Axes("positive") + "," +
            "batches,views,uncovered,lostViews,missedLate,skipped,queries,reuses,preRoll," +
            "droppedSources,droppedDraws,droppedRays,faults,firstFault,firstSource," +
            "observerUs,worldUs,viewUs,actorUs,totalManagedBytes");
        draw.Header("drawOrder,pass,path,device,viewKind,primary,host,preview,inline,hdr,width,height," +
            "anchorId,rendererId,role,area,viewArea,range,actorDX,actorDY,actorDZ,viewDX,viewDY,viewDZ," +
            "worldSampleId,worldAge,probeSampleId,probeAge,queryId,queryFrame,query_t,reused,beforeStart," +
            "legacyEpoch,legacyActor,legacyMode,provider,legacyValid,held,frozen,active,skyAge,zenith," +
            "skyLevel,hasLegacy,unified,native,decision,reason,committed,glassReuse,relayFrom,layer,lightId," +
            "rays,coverage,sideMeasured,directions,blocked0,blocked,roof0,roof,wall0,wall,side0,side," +
            "roofStrength,closed,cut,open,solar,T,TGoal,rawRoofReference," +
            "E_R,E_G,E_B,E,limit,skyFill,sourceTopR,sourceTopG,sourceTopB,sourceBaseR,sourceBaseG,sourceBaseB," +
            "preTopR,preTopG,preTopB,preBaseR,preBaseG,preBaseB,preSunR,preSunG,preSunB,prePower," +
            "topR,topG,topB,baseR,baseG,baseB,sunR,sunG,sunB,power,contact,legacyDirect,D," +
            "field,bright,shade,minimum,dayMix,sharedMix,glass,relayMix,glassCurveGain,lamps,lampEvents,blockedLamps,elapsedUs,managedBytes");
        ray.Header("queryId,queryFrame,query_t,legacyEpoch,legacyActor,index,count,kind,dx,dy,dz," +
            "axisX,axisY,axisZ,limit,distance,layer,result");
        for (int i = 0; i < Sources.Count; i++) SourceRow(src, Sources.At(i), false);
        for (int i = 0; i < Draws.Count; i++) DrawRow(draw, Draws.At(i));
        for (int i = 0; i < Rays.Count; i++)
        {
            ref var v = ref Rays.At(i);
            ray.Begin(v.Stamp);
            ray.Cells(v.Id, v.Stamp.Frame, v.QueryTime, v.LegacyEpoch, v.LegacyActor, v.Index, v.Count, v.Kind);
            ray.Vector(v.Placeholder ? null : v.Offset);
            ray.Vector(v.Placeholder ? null : v.Direction);
            if (v.Placeholder) ray.Cells(null, null, null, "NoCast");
            else ray.Cells(v.Max, v.Hit, v.Layer, v.Hit < 0 ? "Clear" : "Hit");
            ray.End();
        }
        SourceRow(src, new AmbientSource
        {
            Kind = "Summary", Route = "Observe", State = AmbientState.Bypass,
            Reason = Dropped != 0 ? "Capacity" : Batches == MaxBatches ? "BatchLimit" : "Stopped",
            Stamp = new AmbientStamp(0, 0, Batches, -1, 0, ProbeStep.Summary)
        }, true);
    }

    static string Axes(string p)
    {
        var names = new StringBuilder();
        foreach (string axis in new[] { "PY", "NY", "PX", "NX", "PZ", "NZ" })
            foreach (char c in "RGB") names.Append(p).Append(axis).Append(c).Append(',');
        return names.ToString(0, names.Length - 1);
    }

    void SourceRow(Table t, in AmbientSource v, bool summary)
    {
        t.Begin(v.Stamp);
        t.Cells(v.Ordinal, v.Kind, v.Route, v.Scope, v.Id, v.Revision, v.Parent, v.Stack, v.AliasOf,
            v.MatchedView, v.SkyId, v.SameSky, v.Type, v.State, v.Reason, v.Status, v.Ready, v.Recorded,
            v.Check, v.Space, v.Directions.HasValue ? "RawAndClampNegativeOnly" : "None",
            v.Day, v.Day switch { true => "Day", false => "Night", _ => "Unknown" }, v.DayEvidence, v.Hour, v.Zenith, v.Unit, v.Visibility, v.Clear, v.Clouds, v.Fog,
            v.Light, v.SunEnabled, v.Mask, v.Intensity);
        t.Vector(v.SunDirection); t.Vector(v.SkyDirection); t.Vector(v.SunColor);
        t.Vector(v.Color); t.Vector(v.Ground);
        t.Cells(v.Gain, v.ForceIndoor, v.Blend, v.Overrides);
        t.Vector(v.Indoor);
        t.Cells(v.BaseBlend, v.BaseOverrides);
        t.Vector(v.Baseline);
        t.Cells(v.Area, v.ExposureGrey, v.ExposureSpeed, v.Probes, v.Range, v.LampPower);
        t.Vector(v.LampColor);
        t.Cells(v.DrawOrder, v.ShCoefficients, v.RawMask, v.Micros, v.Bytes);
        for (int i = 0; i < 6; ++i) t.Vector(v.Directions?.At(i));
        for (int i = 0; i < 6; ++i) t.Vector(v.Directions?.At(i).Positive);
        if (summary)
            t.Cells(Batches, Views, Uncovered, LostViews, MissedLate, Skipped, Queries, Reuses, PreRoll,
                Sources.Lost, Draws.Lost, Rays.Lost, Faults, FirstFault, FirstSource, Micros(Ticks),
                Micros(WorldTicks), Micros(CameraTicks), Micros(ActorTicks), Allocated);
        else t.Empty(20);
        t.End();
    }

    static void DrawRow(Table t, in AmbientDraw v)
    {
        t.Begin(v.Stamp);
        t.Cells(v.DrawOrder, v.Pass, v.Path, v.Device, v.ViewKind, v.Primary, v.Host, v.Preview, v.Inline,
            v.Hdr, v.Width, v.Height, v.Anchor, v.Renderer, v.Role, v.Area, v.ViewArea, v.Range);
        t.Vector(v.Position); t.Vector(v.Camera);
        t.Cells(v.WorldSample, v.WorldAge, v.ProbeSample, v.ProbeAge, v.Query, v.QueryFrame, v.QueryTime,
            v.Reused, v.BeforeStart, v.LegacyEpoch, v.LegacyActor, v.Mode, v.DaySource);
        if (v.HasLegacy) t.Cells(v.LegacyValid, v.Held, v.Frozen, v.Active, v.SkyAge, v.Zenith, v.Level);
        else t.Empty(7);
        t.Cells(v.HasLegacy, v.Unified, v.Native, v.Committed ? "Legacy" : "Bypass", v.Reason,
            v.Committed, v.GlassReuse, v.RelayFrom, v.Layer, v.Light, v.Rays, v.Coverage);
        if (v.HasLegacy)
        {
            t.Cells(v.Measured, v.Directions, v.Blocked0, v.Blocked, v.Roof0, v.Roof, v.Wall0, v.Wall,
                v.Measured ? v.Side0 : null, v.Measured ? v.Side : null, v.RoofStrength, v.Sealed, v.Cut,
                v.Open, v.Solar, v.Active ? v.T : null, v.Directions ? v.Goal : null,
                (v.Coverage & 2) != 0 && v.Roof0 < .65f ? MathF.Sqrt(MathF.Max(0, 1 - .78f * v.RoofStrength * v.Roof0)) : null);
        }
        else t.Empty(18);
        bool computed = v.Committed && !v.GlassReuse;
        t.Vector(computed ? v.Energy : null);
        if (computed) t.Cells(v.E, v.Limit, v.Fill); else t.Empty(3);
        t.Vector(computed ? v.SourceTop : null); t.Vector(computed ? v.SourceBase : null);
        t.Vector(computed ? v.RawTop : null); t.Vector(computed ? v.RawBase : null); t.Vector(computed ? v.RawSun : null);
        t.Cell(computed ? v.RawPower : null);
        t.Vector(v.Committed ? v.Up : null); t.Vector(v.Committed ? v.Down : null); t.Vector(v.Committed ? v.Sun : null);
        if (v.Committed) t.Cells(v.Power, v.Contact, computed ? v.LegacyDirect : null, v.Direct, v.Field);
        else t.Empty(5);
        t.Cell(v.HasLegacy ? v.Bright : null);
        if (computed) t.Cells(v.Shade, v.Minimum, v.DayMix, v.SharedMix, v.Glass, null, null, v.Lamps);
        else if (v.GlassReuse) t.Cells(null, null, null, null, null, v.DayMix, v.Glass, null);
        else t.Empty(8);
        t.Cells(v.LampTests, v.BlockedLamps, v.Micros, v.Bytes);
        t.End();
    }

    sealed class Table(TextWriter writer, string session)
    {
        const string Keys = "schema,sessionId,worldEpoch,sampleId,batch,frame,t,stage,viewId,renderSequence,actorGeneration,lightGroup";
        readonly StringBuilder line = new(2048);
        int width, cells;
        internal void Header(string suffix)
        {
            var header = Keys + "," + suffix;
            width = header.Split(',').Length;
            writer.WriteLine(header);
        }
        internal void Begin(AmbientStamp k)
        {
            line.Clear();
            cells = 0;
            Cells(Schema, session, k.Epoch, k.Sample, k.Batch, k.Frame, k.Time, k.Stage, k.View, k.Sequence, k.Actor, k.Group);
        }
        internal void Vector(AmbientVec? v) => Cells(v?.X, v?.Y, v?.Z);
        internal void Empty(int count) { for (int i = 0; i < count; i++) Cell(null); }
        internal void Cells(params object[] values) { foreach (var value in values) Cell(value); }
        internal void Cell(object value)
        {
            if (cells++ != 0) line.Append(',');
            switch (value)
            {
                case null: return;
                case float f: line.Append(f.ToString("R", CultureInfo.InvariantCulture)); break;
                case string s:
                    s = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    line.Append('"');
                    if (s.Length > 0 && "=+-@".Contains(s[0])) line.Append('\'');
                    line.Append(s.Replace("\"", "\"\"")).Append('"');
                    break;
                default: line.Append(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
            }
        }
        internal void End()
        {
            if (cells != width) throw new InvalidDataException($"P0 columns {cells}/{width}");
            writer.WriteLine(line);
        }
    }
}
