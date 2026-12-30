using System;
using EFT;
using EFT.HealthSystem;

namespace CharacterBridge;

// Lifetime is the bound rig, never the role profile. A pooled body can change
// health controller without changing its renderer. Do not reuse damage across owners.
internal sealed class PlayerEyes : IDisposable
{
    readonly Player player;
    internal Player Player => player;
    readonly Action<string> report;
    IHealthController owner;
    readonly Action<EBodyPart,float,EFT.Ballistics.DamageInfo> onHit;
    float impulse;
    bool limited, disabled;

    internal PlayerEyes(Player player, Action<string> report)
    {
        this.player = player;
        this.report = report;
        onHit = Hit;
    }

    void Hit(EBodyPart _, float amount, EFT.Ballistics.DamageInfo info)
    {
        if (owner != null && amount > impulse && amount < 10000) impulse = amount;
    }

    internal static float Fraction(float value) => float.IsFinite(value) ? Math.Clamp(value, 0, 1) : 1;

    Player.FirearmController gun;
    Action onShot;
    ExpressionLibrary listener;
    long firedAt;

    void Fired()
    {
        if (listener == null) return;
        firedAt = Environment.TickCount64;
        listener.Shots++;
    }

    void ReleaseGun()
    {
        var old = gun;
        gun = null;
        listener = null;
        firedAt = 0;
        if (old != null) old.OnShot -= onShot;
    }

    void ObserveGun(ExpressionLibrary library, Player.FirearmController next)
    {
        try
        {
            if (library == null || library.ShotUnavailable)
            {
                if (gun != null) ReleaseGun();
                return;
            }
            if (next?.Pointer == gun?.Pointer) return;
            ReleaseGun();
            if (next == null) return;
            onShot ??= (Action)Fired;
            next.OnShot += onShot;
            gun = next;
            listener = library;
        }
        catch (Exception error)
        {
            if (library != null) library.ShotUnavailable = true;
            report?.Invoke("Expression shot input unavailable: " + error.Message);
        }
    }

    FaceState sampled;
    const FaceState Effects=FaceState.Bleeding|FaceState.Stunned|
        FaceState.Pain|FaceState.Fracture|FaceState.LightBleeding|FaceState.HeavyBleeding|FaceState.Dehydration|
        FaceState.Starving|FaceState.Tremor|FaceState.Intoxication|FaceState.TunnelVision;
    const FaceState Health=Effects|FaceState.Exhausted|FaceState.LowHealth;
    const FaceState GunStates=FaceState.Reload|FaceState.Malfunction|FaceState.Mounted;
    long nextHealthCheck, nextActionCheck;
    FaceState lastRequest;
    bool leaning;
    internal static bool Leaning(float tilt,bool prior)=>Math.Abs(tilt)>(prior ? .10f : .20f);

    // Only query signals with a binding. A missing interop member must not
    // disable aim, damage, blink or the shot listener on this rig.
    FaceState Actions(FaceState mask, Player.FirearmController weapon)
    {
        FaceState value=FaceState.None;
        if (Environment.TickCount64<nextActionCheck) return value;
        try
        {
            if ((mask&FaceState.HoldBreath)!=0 && player.Physical?.HoldingBreath==true) value|=FaceState.HoldBreath;
            if ((mask&FaceState.Panting)!=0 && player.HeavyBreath) value|=FaceState.Panting;
            if ((mask&FaceState.Prone)!=0 && player.IsInPronePose) value|=FaceState.Prone;
            if ((mask&(FaceState.Lean|FaceState.Mounted))!=0)
            {
                var movement=player.MovementContext;
                leaning=(mask&FaceState.Lean)!=0 && movement!=null && Leaning(movement.Tilt,leaning);
                if (leaning) value|=FaceState.Lean;
                if ((mask&FaceState.Mounted)!=0 && weapon!=null && movement?.IsInMountedState==true) value|=FaceState.Mounted;
            }
            if (weapon!=null)
            {
                if ((mask&FaceState.Malfunction)!=0 && weapon.Malfunction) value|=FaceState.Malfunction;
                if ((mask&FaceState.Reload)!=0 && weapon.IsInReloadOperation()) value|=FaceState.Reload;
            }
        }
        catch(Exception ex)
        {
            if (nextActionCheck==0) report?.Invoke("Expression action input limited: "+ex.Message);
            nextActionCheck=Environment.TickCount64+5000;
        }
        return value;
    }
    bool warned;
    internal FaceState State { get; private set; }

    // A closed or unbound workshop incurs no extra health queries. Poll continuous
    // conditions at 5 Hz, independent of the render rate and damage callbacks.
    void SampleHealth(FaceState requested)
    {
        long now=Environment.TickCount64;
        if (now<nextHealthCheck && lastRequest==requested) return;
        lastRequest=requested;
        nextHealthCheck=now+200;
        sampled=FaceState.None;
        try
        {
            if ((requested & FaceState.LowHealth)!=0)
            {
                var hp=owner.GetBodyPartHealth(EBodyPart.Common,false);
                if (hp.Maximum>0 && hp.Normalized<=.30f) sampled|=FaceState.LowHealth;
            }
            if ((requested & FaceState.Exhausted)!=0 && player.Physical?.Exhausted==true)
                sampled|=FaceState.Exhausted;
            if ((requested & Effects)==0) return;
            bool analgesic=false;
            var effects=owner.GetAllActiveEffects(EBodyPart.Common);
            if (effects==null) return;
            var e=effects.GetEnumerator();
            try
            {
                while (e.MoveNext())
                {
                    var effect=e.Current;
                    if (effect==null || !effect.Active) continue;
                    var type=effect.Type;
                    if (type==null) continue;
                    bool Has<T>() => Il2CppInterop.Runtime.Il2CppType.Of<T>().IsAssignableFrom(type);
                    if ((requested&FaceState.Bleeding)!=0 && Has<IBleeding>()) sampled|=FaceState.Bleeding;
                    if ((requested&FaceState.Stunned)!=0 && (Has<IStun>() || Has<IContusion>())) sampled|=FaceState.Stunned;
                    if ((requested&FaceState.Pain)!=0 && (Has<IPainKiller>() || Has<IPainSuppressed>())) analgesic=true;
                    if ((requested&FaceState.Pain)!=0 && Has<IPain>()) sampled|=FaceState.Pain;
                    if ((requested&FaceState.Fracture)!=0 && Has<IFracture>()) sampled|=FaceState.Fracture;
                    if ((requested&FaceState.LightBleeding)!=0 && Has<ILightBleeding>()) sampled|=FaceState.LightBleeding;
                    if ((requested&FaceState.HeavyBleeding)!=0 && Has<IHeavyBleeding>()) sampled|=FaceState.HeavyBleeding;
                    if ((requested&FaceState.Dehydration)!=0 && Has<IDehydration>()) sampled|=FaceState.Dehydration;
                    if ((requested&FaceState.Starving)!=0 && Has<IExhaustion>()) sampled|=FaceState.Starving;
                    if ((requested&FaceState.Tremor)!=0 && Has<ITremor>()) sampled|=FaceState.Tremor;
                    if ((requested&FaceState.Intoxication)!=0 && Has<IIntoxication>()) sampled|=FaceState.Intoxication;
                    if ((requested&FaceState.TunnelVision)!=0 && Has<ITunnelVision>()) sampled|=FaceState.TunnelVision;
                }
                if (analgesic) sampled&=~FaceState.Pain;
            }
            finally { e.Dispose(); }
        }
        catch (Exception ex)
        {
            nextHealthCheck=now+5000;
            if (!warned) report?.Invoke("Expression health input limited: "+ex.Message);
            warned=true;
        }
    }

    internal EyeSignals Read(ExpressionLibrary library, out bool shot, bool vitals, FaceState requested=FaceState.None)
    {
        shot = false;
        State=FaceState.None;
        var input = EyeSignals.Rest;
        if (disabled) return input;
        try
        {
            var health = player ? player.HealthController : null;
            if (health != null && !health.IsAlive) { State=FaceState.Dead; health=null; }
            if (health?.Pointer != owner?.Pointer)
            {
                Release();
                if (health != null)
                {
                    health.ApplyDamageEvent += onHit;
                    owner = health;
                }
            }
            if (owner == null) return input;
            if ((requested & Health)!=0)
            {
                SampleHealth(requested&Health);
                State=sampled & requested;
            }
            var hands = player.HandsController;
            var weapon=library!=null || gun!=null || (requested&GunStates)!=0 ? hands as Player.FirearmController ?? hands?.TryCast<Player.FirearmController>() : null;
            if (library != null || gun != null) ObserveGun(library, weapon);
            if ((requested&~(Health|FaceState.Dead))!=0) State|=Actions(requested,weapon);
            shot = firedAt != 0 && Environment.TickCount64 - firedAt <= 250;
            firedAt = 0;
            input.damage = impulse;
            impulse = 0;
            input.aiming = hands?.IsAiming == true || player.ProceduralWeaponAnimation?.IsAiming == true;
            input.sprinting = player.IsSprintEnabled;
            if (!vitals || limited) return input;
            ReadVitals(ref input);
        }
        catch (Exception error)
        {
            Dispose();
            report?.Invoke("Eye input unavailable for this player: " + error.Message);
        }
        return input;
    }

    void ReadVitals(ref EyeSignals input)
    {
        try
        {
            var body = player.Physical;
            if (body != null)
            {
                input.exhausted = body.Exhausted;
                if (body.StaminaCapacity > 0 && body.Stamina is { } stamina)
                    input.stamina = Fraction(stamina.NormalValue);
            }
            var water = owner.Hydration;
            var energy = owner.Energy;
            if (water.Maximum > 0) input.water = Fraction(water.Normalized);
            if (energy.Maximum > 0) input.energy = Fraction(energy.Normalized);
        }
        catch (Exception error) when (error is NotSupportedException or NotImplementedException)
        {
            limited = true;
        }
    }

    void Release()
    {
        var previous = owner;
        owner = null;
        impulse = 0;
        limited = warned = false;
        sampled=FaceState.None;
        nextHealthCheck=nextActionCheck=0;
        leaning=false;
        lastRequest=FaceState.None;
        try { ReleaseGun(); }
        finally { if (previous != null) previous.ApplyDamageEvent -= onHit; }
    }

    public void Dispose()
    {
        disabled = true;
        try { Release(); }
        catch (Exception error) { report?.Invoke("Eye input release: " + error.Message); }
    }
}
