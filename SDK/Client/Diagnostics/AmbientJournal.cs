using System;
using System.Diagnostics;

namespace CharacterBridge.Diagnostics;

// Intentionally contains no Unity or interop values. The journal changes
// hands once, after recording stops. Only its detached owner can write it.
internal readonly record struct AmbientVec(float X, float Y, float Z)
{
    internal bool Finite => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z);
    internal bool Black => X == 0 && Y == 0 && Z == 0;
    internal float ReceiverY => .23f * X + .68f * Y + .09f * Z; // Receiver weights, not display luma.
    internal float Sqr => X * X + Y * Y + Z * Z;
    internal AmbientVec Minus(AmbientVec b) => new(X - b.X, Y - b.Y, Z - b.Z);
    internal AmbientVec Times(float k) => new(X * k, Y * k, Z * k);
    internal AmbientVec Positive => new(Math.Max(0, X), Math.Max(0, Y), Math.Max(0, Z));
}

internal readonly record struct AmbientSix(AmbientVec Up, AmbientVec Down, AmbientVec East,
    AmbientVec West, AmbientVec North, AmbientVec South)
{
    internal bool Finite => Up.Finite && Down.Finite && East.Finite && West.Finite && North.Finite && South.Finite;
    internal bool Black => Up.Black && Down.Black && East.Black && West.Black && North.Black && South.Black;
    internal AmbientVec At(int i) => i switch
    {
        0 => Up, 1 => Down, 2 => East, 3 => West, 4 => North, 5 => South,
        _ => throw new ArgumentOutOfRangeException(nameof(i))
    };
}

internal enum AmbientModeP0 { Legacy, Observe, Selected }
internal enum AmbientState { Missing, Valid, ValidZero, Failed, Stale, Conflict, Alias, Bypass }
internal enum ProbeStep { World, Before, Submit, After, Summary }
internal enum AmbientScope { Unknown, Context, SkyCandidate, ViewLocal, TotalLocal, KeyLight, LocalLight }
internal readonly record struct AmbientStamp(int Epoch, int Sample, int Batch, int Frame, float Time,
    ProbeStep Stage, int View = 0, int Sequence = 0, int Actor = 0, int Group = 0);

internal struct AmbientSource
{
    internal AmbientStamp Stamp;
    internal int Id, Revision, Stack, AliasOf, Parent, Ordinal, DrawOrder;
    internal int? MatchedView, SkyId;
    internal string Kind, Route, Type, Reason, Space, Unit, Status, Area, DayEvidence, Check;
    internal AmbientScope Scope;
    internal AmbientState State;
    internal bool? Ready, Recorded, Day, Overrides, BaseOverrides, SameSky, SunEnabled;
    internal int? Light, Mask, Probes;
    internal float? Hour, Zenith, Visibility, Clear, Clouds, Fog, ForceIndoor, Blend, BaseBlend,
        Intensity, ExposureGrey, ExposureSpeed, Gain;
    internal AmbientVec? SunDirection, SkyDirection, SunColor, Color, Ground, Indoor, Baseline;
    internal AmbientSix? Directions;
    internal int? ShCoefficients;
    internal int? RawMask;
    internal long Bytes;
    internal float? Range, LampPower;
    internal AmbientVec? LampColor;
    internal long Micros;
}

internal struct AmbientDraw
{
    internal AmbientStamp Stamp;
    internal int WorldSample, ProbeSample, Query, QueryFrame, LegacyActor, LegacyEpoch, DrawOrder;
    internal string Path, Pass, Device, Mode, ViewKind, Area, ViewArea, Reason, Role, DaySource;
    internal bool Primary, Unified, Native, Committed, Host, Preview, Inline, Reused, BeforeStart;
    internal bool HasLegacy, GlassReuse, LegacyValid, Held, Frozen, Active, Measured, Directions, Sealed, Cut, Hdr;
    internal int? Layer, Light, Width, Height, RelayFrom;
    internal int Anchor, Renderer;
    internal int Rays, Lamps, BlockedLamps, LampTests, Coverage;
    internal float? Range, WorldAge, ProbeAge, QueryTime;
    internal AmbientVec? Position, Camera;
    internal AmbientVec RawTop, RawBase, RawSun, Up, Down, Sun, Energy, SourceTop, SourceBase;
    internal float RawPower, Power, Direct, LegacyDirect, Roof0, Roof, Wall0, Wall, Side0, Side,
        Blocked0, Blocked, Open, Solar, T, Goal, RoofStrength, E, Limit, Field, Bright, Shade,
        Minimum, DayMix, SharedMix, Fill, Glass, Zenith, Level, SkyAge, Contact;
    internal long Micros, Bytes;
}

internal struct AmbientRay
{
    internal AmbientStamp Stamp;
    internal int Id, LegacyActor, LegacyEpoch, Index, Count, Layer;
    internal float QueryTime, Max, Hit;
    internal AmbientVec Offset, Direction;
    internal string Kind;
    internal bool Placeholder;
}

// Allocate pages only when needed. Never resize an array containing every
// observation mid-frame, never retain a renderer or a live scene reference.
internal sealed class AmbientPages<T>(int capacity) where T : struct
{
    const int Width = 128;
    readonly T[][] pages = new T[(capacity + Width - 1) / Width][];
    internal int Count { get; private set; }
    internal int Lost { get; private set; }
    internal bool Reserve(int n)
    {
        if (n >= 0 && n <= capacity - Count) return true;
        Lost += Math.Max(0, n);
        return false;
    }
    internal bool Add(in T row)
    {
        if (!Reserve(1)) return false;
        int page = Count / Width;
        (pages[page] ??= new T[Width])[Count % Width] = row;
        Count++;
        return true;
    }
    internal ref T At(int i)
    {
        if ((uint)i >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(i));
        return ref pages[i / Width][i % Width];
    }
}

internal sealed partial class AmbientJournal
{
    internal const string Schema = "P0.1";
    internal const int MaxBatches = 1800;
    internal readonly string Session = Guid.NewGuid().ToString("N");
    internal readonly AmbientPages<AmbientSource> Sources;
    internal readonly AmbientPages<AmbientDraw> Draws;
    internal readonly AmbientPages<AmbientRay> Rays;
    internal int Batches, Views, Uncovered, LostViews, MissedLate, Faults, Queries, Reuses, PreRoll;
    internal long Ticks, Allocated, WorldTicks, CameraTicks, ActorTicks;
    internal int Skipped;
    internal string FirstFault, FirstSource;
    internal int Dropped => Sources.Lost + Draws.Lost + Rays.Lost;
    internal bool Full => Batches >= MaxBatches || Dropped != 0;

    // Caps include all views in one batch. Drop whole query groups on overflow.
    internal AmbientJournal(int sources = 65536, int draws = 49152, int rays = 98304)
    {
        Sources = new(sources);
        Draws = new(draws);
        Rays = new(rays);
    }

    internal void Reject(string code)
    {
        Faults++;
        FirstFault ??= code;
    }

    internal static long Micros(long ticks) => (long)(ticks * (1_000_000.0 / Stopwatch.Frequency));
}

internal sealed class AmbientCadence
{
    int frame = -1, epoch = -1;
    float time = -1, acceptedAt = -1;
    bool accepted;
    internal int Batches { get; private set; }

    internal bool Visit(int world, int index, float now)
    {
        if (!float.IsFinite(now)) return false;
        if (world == epoch && index == frame && now >= time) return accepted;
        bool reset = world != epoch || index < frame || now < time;
        frame = index;
        epoch = world;
        time = now;
        accepted = Batches < AmbientJournal.MaxBatches && (reset || now - acceptedAt >= .049f);
        if (accepted) { Batches++; acceptedAt = now; }
        return accepted;
    }
}
