using CharacterBridge.Diagnostics;

namespace CharacterBridge.Tests;

// Independent boundary model for the handoff §3.2. This assembly is excluded
// from the game. Test colors are already calibrated; there is no SH conversion,
// production freshness tuning or estimator for a roof with unknown openings.
internal static class AmbientPolicyTests
{
    enum Domain { WorldSky, ActorDay, ViewLocal, TotalLocal, Unknown }
    enum Phase { Unknown, Day, Night }
    enum Choice { Veto, Bypass, Missing, World, Local, Held, Zero }
    readonly record struct Key(int World, int Actor, int Group);
    readonly record struct Sample(Domain Scope, int World, int Source, int Revision, int Serial,
        double At, AmbientVec Top, AmbientVec Bottom, AmbientState State, int Actor = 0, int Zone = 0,
        bool Verified = true);
    readonly record struct Read(Key Key, int Frame, double Time, AmbientVec Anchor, float T,
        Sample Sky, Sample Local = default, int Zone = 1, Phase Phase = Phase.Day,
        bool Closed = false, bool Geometry = true, bool Receiver = true, int Lamp = 0);
    readonly record struct Reply(Choice Choice, AmbientVec Up = default, AmbientVec Down = default, int Lamp = 0);

    static AmbientVec Grey(float n) => new(n, n, n);
    static bool ValidColor(AmbientVec v) => v.Finite && v.X >= 0 && v.Y >= 0 && v.Z >= 0;

    static bool Eligible(in Sample s, Domain expected, in Read r)
    {
        if (!s.Verified || s.Scope != expected || s.Source <= 0 || s.Revision <= 0 || s.Serial <= 0 ||
            s.World != r.Key.World || !double.IsFinite(s.At) || s.At > r.Time ||
            !ValidColor(s.Top) || !ValidColor(s.Bottom)) return false;
        if (expected == Domain.ActorDay && (s.Actor != r.Key.Actor || s.Zone != r.Zone)) return false;
        // Short freshness window only for this controlled fixture.
        if (r.Time - s.At > .25) return false;
        return s.State == (s.Top.Black && s.Bottom.Black ? AmbientState.ValidZero : AmbientState.Valid);
    }

    sealed class History
    {
        internal int Revision, Source, Frame = -1, Zone;
        internal double Last;
        internal AmbientVec Point, Initial;
        internal Reply Cached;
        internal Sample? Held;
    }

    sealed class Solver
    {
        readonly Dictionary<Key, History> tracks = new();
        int world;
        internal int Evaluations { get; private set; }
        internal void Destroy(Key key) => tracks.Remove(key);

        internal Reply Bind(in Read r)
        {
            if (!r.Receiver) return new(Choice.Bypass);
            if (r.Key.World != world)
            {
                tracks.Clear();
                world = r.Key.World;
            }
            if (!tracks.TryGetValue(r.Key, out var h)) tracks.Add(r.Key, h = new());
            var sky = r.Sky;
            bool reset = r.Frame < h.Frame || r.Time < h.Last || h.Revision != sky.Revision ||
                h.Source != sky.Source || h.Zone != r.Zone || !r.Anchor.Finite ||
                r.Anchor.Minus(h.Point).Sqr > 4;
            if (reset) h.Held = null;
            else if (r.Frame == h.Frame) return h.Cached;
            ++Evaluations;
            h.Revision = sky.Revision;
            h.Source = sky.Source;
            h.Last = r.Time;
            h.Point = r.Anchor;
            h.Frame = r.Frame;
            h.Zone = r.Zone;
            return h.Cached = Resolve(r, h);
        }

        static Reply Resolve(in Read r, History h)
        {
            Reply Stop(Choice why, int lamp)
            {
                h.Held = null;
                return new(why, Lamp: lamp);
            }

            if (r.Phase != Phase.Day || r.Closed || !r.Geometry || !r.Anchor.Finite ||
                !double.IsFinite(r.Time) || !float.IsFinite(r.T) || r.T < 0 || r.T > 1)
                return Stop(Choice.Veto, r.Lamp);
            if (Eligible(r.Local, Domain.ActorDay, r))
            {
                h.Held = null;
                return new(r.Local.State == AmbientState.ValidZero ? Choice.Zero : Choice.Local,
                    r.Local.Top, r.Local.Bottom, r.Lamp);
            }
            var s = r.Sky;
            if (Eligible(s, Domain.WorldSky, r))
            {
                if (s.State == AmbientState.ValidZero) return Stop(Choice.Zero, r.Lamp);
                if (h.Held?.Serial != s.Serial)
                {
                    h.Held = s;
                    h.Initial = r.Anchor;
                }
                return new(Choice.World, s.Top.Times(r.T), s.Bottom.Times(r.T), r.Lamp);
            }
            if (s.State == AmbientState.Missing && s.World == r.Key.World && s.Verified &&
                s.Scope == Domain.WorldSky && h.Held is { } last && last.At <= r.Time &&
                r.Time - last.At <= .55 && r.Anchor.Minus(h.Initial).Sqr <= 4)
                return new(Choice.Held, last.Top.Times(r.T), last.Bottom.Times(r.T), r.Lamp);
            return Stop(Choice.Missing, r.Lamp);
        }
    }

    // This is a reference transmission only where roof coverage is sufficient.
    static float? Roof(float r, float strength) =>
        r >= 0 && r < .65f && strength is >= 0 and <= 1 ? MathF.Sqrt(Math.Max(0, 1 - .78f * strength * r)) : null;

    static AmbientVec Deficit(AmbientVec e, float own, float d)
    {
        float y = e.ReceiverY;
        return y > 0 ? e.Times(Math.Max(0, y - own - .24f * d) / y) : default;
    }

    internal static void Run()
    {
        int count = 0;
        void Check(bool success, string test)
        {
            if (!success) throw new InvalidOperationException("Ambient fixture " + test);
            count++;
        }
        static bool Near(float actual, float expected) => Math.Abs(actual - expected) < .00001f;
        var world = new Sample(Domain.WorldSky, 7, 9, 3, 1, 0, Grey(.06f), Grey(.03f), AmbientState.Valid);
        var local = new Sample(Domain.ActorDay, 7, 10, 4, 2, 0, Grey(.04f), Grey(.012f), AmbientState.Valid, 1, 1);
        var missing = world with { State = AmbientState.Missing, Serial = 0 };
        var start = new Read(new(7, 1, 1), 1, 0, default, .5f, world);
        var lost = start with { Frame = 2, Time = .22, Sky = missing, T = .25f };
        var test = new Solver();
        var a = test.Bind(start);
        Check(a.Choice == Choice.World && Near(a.Up.X, .03f) && Near(a.Down.Y, .015f), "one T");
        var b = test.Bind(lost);
        Check(b.Choice == Choice.Held && Near(b.Up.X, .015f) && Near(b.Down.Z, .0075f), "current T once");
        Check(test.Bind(lost with { Frame = 3, Time = .55, Anchor = new(2, 0, 0) }).Choice == Choice.Held, "closed age and distance");
        Check(test.Bind(lost with { Frame = 4, Time = .551 }).Choice == Choice.Missing, "age not renewed");

        foreach (var bad in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -.001f })
        {
            Check(new Solver().Bind(start with { Sky = world with { Top = new(1, bad, 2) } }).Choice == Choice.Missing, "invalid RGB");
            Check(new Solver().Bind(start with { T = bad }).Choice == Choice.Veto, "invalid T");
        }
        foreach (var s in new[] { missing, world with { At = .02 }, world with { At = double.NaN },
            world with { At = double.PositiveInfinity }, world with { At = -.5 }, world with { World = 9 },
            world with { State = AmbientState.Stale }, world with { State = AmbientState.Failed },
            world with { State = AmbientState.Conflict }, world with { Verified = false },
            world with { State = AmbientState.ValidZero }, world with { Scope = Domain.TotalLocal },
            world with { Scope = Domain.ViewLocal }, world with { Scope = Domain.Unknown } })
            Check(new Solver().Bind(start with { Sky = s }).Choice == Choice.Missing, "reject unfit source");
        foreach (var veto in new[] { start with { Phase = Phase.Night }, start with { Phase = Phase.Unknown },
            start with { Geometry = false }, start with { Closed = true }, start with { Time = double.NaN },
            start with { Anchor = Grey(float.NaN) } })
        {
            test = new Solver();
            test.Bind(start);
            Check(test.Bind(veto with { Frame = 2, Lamp = 3 }).Choice == Choice.Veto, "independent day veto");
            Check(test.Bind(lost with { Frame = 3 }).Choice == Choice.Missing, "veto clears history");
        }
        foreach (var change in new[] { lost with { Sky = missing with { Revision = 4 } },
            lost with { Sky = missing with { Source = 99 } }, lost with { Zone = 2 },
            lost with { Key = new(7, 2, 1) }, lost with { Key = new(7, 1, 2) },
            lost with { Key = new(8, 1, 1) }, lost with { Time = -.1 },
            lost with { Anchor = new(2.001f, 0, 0) } })
        {
            test = new Solver();
            test.Bind(start);
            Check(test.Bind(change).Choice == Choice.Missing, "identity, clock or teleport");
        }
        test = new Solver();
        test.Bind(start);
        test.Bind(start with { Frame = 2, Time = .2, Anchor = new(1, 0, 0) });
        Check(test.Bind(lost with { Frame = 3, Anchor = new(2.01f, 0, 0) }).Choice == Choice.Missing, "read cannot move origin");
        test = new Solver();
        test.Bind(start);
        test.Bind(lost);
        Check(test.Bind(lost with { Frame = 3, Time = .20 }).Choice == Choice.Missing, "clock reversal inside hold");
        test = new Solver();
        test.Bind(start);
        var localZero = local with { State = AmbientState.ValidZero, Top = default, Bottom = default };
        var localResult = test.Bind(start with { Frame = 2, Local = local });
        Check(localResult.Choice == Choice.Local && Near(localResult.Up.Y, .04f) && Near(localResult.Down.X, .012f), "local already occluded");
        Check(test.Bind(lost with { Frame = 3 }).Choice == Choice.Missing, "no local history");
        Check(new Solver().Bind(start with { Zone = 2, Local = local }).Choice == Choice.World, "local does not cross door");
        foreach (var black in new[] { start with { Local = localZero },
            start with { Sky = world with { State = AmbientState.ValidZero, Top = default, Bottom = default } } })
        {
            test = new Solver(); test.Bind(start);
            a = test.Bind(black with { Frame = 2, Lamp = 8 });
            Check(a.Choice == Choice.Zero && a.Up.Black && a.Down.Black && a.Lamp == 8, "confirmed zero, independent lamp");
            Check(test.Bind(lost with { Frame = 3 }).Choice == Choice.Missing, "zero clears history");
        }
        foreach (int rate in new[] { 30, 60, 120 })
        {
            test = new Solver();
            for (int i = 0; i < rate; i++)
            {
                var t = (double)i / rate;
                var outer = start with { Frame = i, Time = t, Sky = world with { At = t, Serial = i + 1 }, Lamp = i % 2 };
                var inner = outer with { Key = new(7, 2, 1), Closed = true, Lamp = 4 };
                var first = test.Bind(i % 2 == 0 ? outer : inner);
                var second = test.Bind(i % 2 == 0 ? inner : outer);
                Check(test.Bind(outer with { Receiver = false }) == new Reply(Choice.Bypass), "device or hidden");
                Check(test.Bind(outer) == (i % 2 == 0 ? first : second) && test.Bind(inner) == (i % 2 == 0 ? second : first), "repeated views and glass");
                Check(test.Bind(inner).Lamp == 4 && test.Bind(inner).Up.Black && test.Bind(outer).Lamp == i % 2 &&
                    Near(test.Bind(outer).Up.X, .03f), "separate lights");
            }
            Check(test.Evaluations == 2 * rate, "one solve per actor and frame");
        }
        test = new Solver(); test.Bind(start); test.Destroy(start.Key);
        Check(test.Bind(lost).Choice == Choice.Missing, "destroy");
        Check(Roof(0, .92f) == 1 && MathF.Abs(Roof(.3f, .92f).Value - .886f) < .001f &&
            MathF.Abs(Roof(.6f, .92f).Value - .755f) < .001f && !Roof(.65f, .92f).HasValue, "unmeasured sector");
        var energy = new AmbientVec(.08f, .04f, .01f);
        Check(Deficit(default, 0, 0).Black && Deficit(energy, .3f, 0).Black, "no double count");
        var added = Deficit(energy, .01f, .03f);
        Check(Near(added.ReceiverY, energy.ReceiverY - .01f - .24f * .03f) && Near(added.X, 2 * added.Y), "direct only reduces deficit");
        Console.WriteLine($"PASS independent ambient policy assertions={count} (controlled values only)");
    }
}
