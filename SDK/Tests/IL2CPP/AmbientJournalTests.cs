using System.Globalization;
using System.Reflection;
using CharacterBridge.Diagnostics;

namespace CharacterBridge.Tests;

internal static class AmbientJournalTests
{
    static void Require(bool ok, string test)
    {
        if (!ok) throw new InvalidDataException("Ambient journal " + test);
    }

    static void Detached(Type type, HashSet<Type> seen)
    {
        if (!seen.Add(type) || type.IsPrimitive || type.IsEnum || type == typeof(string)) return;
        if (type.IsArray) { Detached(type.GetElementType(), seen); return; }
        if (Nullable.GetUnderlyingType(type) is { } item) { Detached(item, seen); return; }
        Require(type.Namespace == "CharacterBridge.Diagnostics", "live or external type " + type.FullName);
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            Detached(field.FieldType, seen);
    }

    internal static void Run()
    {
        Detached(typeof(AmbientJournal), new());
        var tick = new AmbientCadence();
        Require(tick.Visit(1, 40, 9) && tick.Visit(1, 40, 9) && tick.Batches == 1, "same batch for multiple views");
        Require(!tick.Visit(1, 41, 9.01f) && !tick.Visit(1, 41, 9.01f), "skipped batch");
        Require(tick.Visit(1, 42, 9.05f) && tick.Visit(1, 43, 2) && tick.Visit(2, 44, 2), "time and world reset");
        Require(!tick.Visit(2, 44, float.NaN), "non-finite clock");
        for (int i = tick.Batches; i < AmbientJournal.MaxBatches; i++) Require(tick.Visit(2, 45 + i, 3 + i), "accepted batch");
        Require(!tick.Visit(2, 1900, 2200) && tick.Batches == AmbientJournal.MaxBatches, "capacity");
        var pages = new AmbientPages<AmbientRay>(129);
        for (int i = 0; i < 127; i++) pages.Add(new AmbientRay { Id = i });
        Require(!pages.Reserve(3) && pages.Count == 127 && pages.Lost == 3, "atomic group");
        Require(pages.Add(new() { Id = 127 }) && pages.Add(new() { Id = 128 }) &&
            !pages.Add(default) && pages.Lost == 4 && pages.At(128).Id == 128, "page boundary");
        var log = new AmbientJournal(2, 3, 2);
        var stamp = new AmbientStamp(4, 8, 3, 50, 2.5f, ProbeStep.Submit, 7, 3, 5, 6);
        var upper = new AmbientVec(-.02f, .03f, 6);
        var lower = new AmbientVec(.03f, .05f, .11f);
        var field = new AmbientSix(upper, lower, default, upper, lower, default);
        Require(field.Finite && !field.Black && field.At(4) == lower &&
            !new AmbientVec(1, float.NaN, 0).Finite, "finite, HDR and axes");
        var source = new AmbientSource
        {
            Stamp = stamp, Ordinal = 1, State = AmbientState.Valid,
            Kind = "Sample", Id = 2, Directions = field, Reason = "Pending"
        };
        log.Sources.Add(source);
        source.Ordinal = 2;
        source.Directions = default;
        source.State = AmbientState.Failed;
        source.Reason = "Probe";
        log.Sources.Add(source);
        Require(!log.Sources.Add(source) && log.Full && log.Dropped == 1, "bounded capture");
        log.Draws.Add(new AmbientDraw
        {
            Stamp = stamp, Committed = true, HasLegacy = true, Up = lower, E = .05f, Power = .75f,
            Role = " =name,\"test\"\nx", Coverage = 3, Roof0 = .6f, RoofStrength = .92f
        });
        log.Draws.Add(new() { Stamp = stamp, GlassReuse = true, Committed = true, DayMix = .4f });
        log.Draws.Add(new() { Stamp = stamp, Path = "Thermal", Reason = "Bypass" });
        log.Rays.Add(new() { Stamp = stamp, Hit = -1, Layer = -1 });
        log.Rays.Add(new() { Stamp = stamp, Placeholder = true });
        using var a = new StringWriter();
        using var b = new StringWriter();
        using var c = new StringWriter();
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            log.Write(a, b, c);
        }
        finally { CultureInfo.CurrentCulture = previous; }
        var rows = a.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Require(rows.Length == 4 && rows[1].Contains("-0.02,0.03,6,") && rows[1].Contains(",0,0.03,6,") &&
            rows[2].Contains("Failed") && rows[3].Contains("Capacity"), "raw color, failure, summary");
        Require(b.ToString().Contains("\"'=name,\"\"test\"\" x\"") && b.ToString().Contains("Thermal") &&
            b.ToString().Contains("0.4"), "detached CSV and bypass");
        Require(c.ToString().Contains("Clear") && c.ToString().Contains("NoCast"), "negative hit and no measurement");
        Require(log.Sources.At(0).Directions.Value.Up == upper, "immutable journal");
        Console.WriteLine("PASS ambient P0 detached writer, HDR, legacy/bypass/relay, caps, query grouping and cadence");
    }
}
