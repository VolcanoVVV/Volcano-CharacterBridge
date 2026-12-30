using System;
using CharacterBridge.Diagnostics;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge;

// One reusable pair of native buffers per recording. No history is inferred
// from these tests. A failed check disables SH reads, never other channels.
internal sealed class AmbientHarmonics
{
    Il2CppStructArray<Vector3> axes;
    Il2CppStructArray<Color> result;
    internal string Check { get; private set; } = "NotTested";
    internal bool Ready => Check == "Pass";

    internal void Verify(AmbientObserver observer, AmbientStamp stamp)
    {
        if (Check != "NotTested") return;
        string step = "Buffers";
        try
        {
            axes = new Il2CppStructArray<Vector3>(6);
            result = new Il2CppStructArray<Color>(6);
            axes[0] = Vector3.up; axes[1] = Vector3.down;
            axes[2] = Vector3.right; axes[3] = Vector3.left;
            axes[4] = Vector3.forward; axes[5] = Vector3.back;

            step = "Zero";
            SphericalHarmonicsL2 empty = default;
            var zero = Evaluate(empty);
            if (!Test(observer, stamp, step, zero, zero.Black)) return;

            step = "Constant";
            SphericalHarmonicsL2 constant = default;
            constant.AddAmbientLight(new Color(.125f, .375f, .75f, 1));
            var flat = Evaluate(constant);
            bool uniform = true;
            for (int i = 0; i < 6; i++)
                uniform &= flat.At(i).Minus(new(.125f, .375f, .75f)).Sqr < .0001f;
            if (!Test(observer, stamp, step, flat, uniform)) return;

            for (int axis = 0; axis < 6; axis += 2)
            {
                step = axis switch { 0 => "RedUp", 2 => "GreenRight", _ => "BlueForward" };
                SphericalHarmonicsL2 directional = default;
                var color = axis switch { 0 => Color.red, 2 => Color.green, _ => Color.blue };
                directional.AddDirectionalLight(axes[axis], color, 1);
                var d = Evaluate(directional);
                var plus = d.At(axis);
                float peak = Channel(plus, axis);
                bool orientation = peak > .01f;
                for (int i = 0; i < 6; i++)
                {
                    var v = d.At(i);
                    if (i != axis) orientation &= peak > Channel(v, axis) + .001f;
                    orientation &= MathF.Abs(Channel(v, (axis + 2) % 6)) < .001f &&
                        MathF.Abs(Channel(v, (axis + 4) % 6)) < .001f;
                }
                if (!Test(observer, stamp, step, d, orientation)) return;
            }
            Check = "Pass";
        }
        catch (Exception e)
        {
            Check = step + "." + e.GetType().Name;
            observer.TestResult(stamp, step, default, Check);
        }
    }

    static float Channel(AmbientVec v, int axis) => axis switch { 0 => v.X, 2 => v.Y, _ => v.Z };

    bool Test(AmbientObserver owner, AmbientStamp stamp, string name, AmbientSix values, bool ok)
    {
        ok &= values.Finite;
        if (!ok) Check = name + ".Mismatch";
        owner.TestResult(stamp, name, values, ok ? "Pass" : Check);
        return ok;
    }

    AmbientSix Evaluate(SphericalHarmonicsL2 sh)
    {
        var invalid = new Color(float.NaN, float.NaN, float.NaN, float.NaN);
        for (int i = 0; i < 6; ++i) result[i] = invalid;
        sh.Evaluate(axes, result);
        return new(C(0), C(1), C(2), C(3), C(4), C(5));
    }

    AmbientVec C(int i)
    {
        var c = result[i];
        return new(c.r, c.g, c.b);
    }

    internal void Sample(ref AmbientSource row, SphericalHarmonicsL2 sh)
    {
        row.Check = Check;
        if (!Ready)
        {
            // F2 can start between two 4 Hz world updates. A view that
            // arrives before the self-test has no observation yet.
            if (Check == "NotTested") AmbientObserver.Fail(ref row, "AwaitWorldSelfTest", AmbientState.Missing);
            else AmbientObserver.Fail(ref row, "SH." + Check, AmbientState.Bypass);
            return;
        }
        try
        {
            // These are value-type fields in the target interop. Negative SH
            // coefficients are ordinary; negative evaluated channels are logged too.
            ReadOnlySpan<float> coeff =
            [
                sh.shr0, sh.shr1, sh.shr2, sh.shr3, sh.shr4, sh.shr5, sh.shr6, sh.shr7, sh.shr8,
                sh.shg0, sh.shg1, sh.shg2, sh.shg3, sh.shg4, sh.shg5, sh.shg6, sh.shg7, sh.shg8,
                sh.shb0, sh.shb1, sh.shb2, sh.shb3, sh.shb4, sh.shb5, sh.shb6, sh.shb7, sh.shb8
            ];
            int negative = 0;
            foreach (float value in coeff)
            {
                if (!float.IsFinite(value)) { AmbientObserver.Fail(ref row, "NonFiniteSH"); return; }
                if (value < 0) ++negative;
            }
            row.ShCoefficients = negative;
            var six = Evaluate(sh);
            row.Directions = six;
            if (!six.Finite) { AmbientObserver.Fail(ref row, "NonFiniteEvaluation"); return; }
            int mask = 0;
            for (int i = 0; i < 6; i++)
            {
                var v = six.At(i);
                mask |= ((v.X < 0 ? 1 : 0) | (v.Y < 0 ? 2 : 0) | (v.Z < 0 ? 4 : 0)) << (i * 3);
            }
            row.RawMask = mask;
            row.State = six.Black ? AmbientState.ValidZero : AmbientState.Valid;
            row.Ready = true;
        }
        catch (Exception e)
        {
            Check = "Evaluate." + e.GetType().Name;
            row.Check = Check;
            AmbientObserver.Fail(ref row, Check);
        }
    }
}
