using System;
using UnityEngine;

namespace CharacterBridge {
// Per-view state. Restore the previous frame before pose or role controls
// write to the same blend shapes and materials. Previews never sample health.
internal sealed class OverviewOptics : IDisposable {
    readonly Rig rig;
    readonly Portrait portrait;
    readonly Action<string> report;
    EyeDriver driver;
    internal EyeResponse Response => driver?.state;
#if CB_IL2CPP
    internal Func<SkinnedMeshRenderer, EFT.Player> PlayerOwner;
    PlayerEyes live;
#endif
    EyeLight light;
    internal bool Active => driver != null;
    internal float Motion => driver?.Enabled == true ? driver.state.Motion : 1;
    internal bool Lids => driver?.shade.Available == true;

    internal OverviewOptics(Rig rig, Portrait portrait, EyeSettings settings, Action<string> report,
                            PmxPlayer performance = null) {
        this.rig = rig;
        this.portrait = portrait;
        this.report = report;
        try { driver = new EyeDriver(rig.P, rig.Skin, portrait, performance, settings); }
        catch (Exception error) { Disable(error); }
    }

    internal void Restore() {
        try { driver?.Restore(); }
        catch (Exception error) { Disable(error); }
    }

#if CB_IL2CPP
    bool painted;
    internal void ApplyExpressionPaint(FacePose face,float gain){
        bool apply=gain>0 && face?.HasPaint==true;
        if(apply)face.Paint(portrait,rig.Skin,gain);
        else if(painted)portrait.SetExpressionPaint(rig.Skin,0,0,0);
        painted=apply;
    }
    internal void PauseInput() {
        if (live == null) return;
        live.Dispose();
        live = null;
    }
    internal void Prepare(float dt, Presentation animation, ExpressionMixer expressions = null) {
#else
    internal void Prepare(float dt, Presentation animation) {
#endif
        var input = EyeSignals.Rest;
        input.preview = rig.Preview;
#if CB_IL2CPP
        expressions?.Refresh();
        bool shot = false;
        if (!input.preview && (driver?.Enabled == true || expressions?.Active == true)) {
            var player = PlayerOwner?.Invoke(rig.Drivers[0]);
            if (live == null || live.Player != player) {
                live?.Dispose();
                // Initial activation may itself be a pending idle request.
                if (live != null) expressions?.Reset();
                live = new PlayerEyes(player, report);
            }
            input = live.Read(expressions?.Listen == true ? expressions.Library : null, out shot, driver?.Enabled == true, expressions?.Requested ?? FaceState.None);
        } else PauseInput();
        if (expressions != null)
            animation.Face = expressions.Step(dt, input.preview, input.aiming, shot, input.sprinting, input.damage > 0, live?.State ?? FaceState.None);
#endif
        Prepare(dt, animation, input);
    }

    internal void Prepare(float dt, Presentation animation, EyeSignals input) {
        if (driver == null) return;
        try {
            light = portrait.EyeSample(rig.Skin);
            driver.Prepare(dt, input, light);
            if (driver.Enabled) {
                animation.BlinkRate = driver.state.Speed;
                animation.EyeMotionStrength *= driver.state.Motion;
            }
        } catch (Exception error) { Disable(error); }
    }

    internal void Apply(float dt, Presentation animation) {
        if (driver == null) return;
        try {
            bool expression = animation.ActionId != 0 || animation.PreviewFace || animation.Face?.selected == true;
            driver.Apply(dt, light, true, expression);
        } catch (Exception error) { Disable(error); }
    }

    void Disable(Exception error) {
        Dispose();
        report?.Invoke("Overview optics disabled for " + rig.P.id + ": " + error);
    }

    public void Dispose() {
#if CB_IL2CPP
        live?.Dispose();
        live = null;
#endif
        var owned = driver;
        driver = null;
        owned?.Dispose();
    }
}
}
