using System;
using UnityEngine;
namespace CharacterBridge;

internal sealed class ExpressionView
{
    internal ExpressionCamera Camera;
    internal ExpressionMixer Mixer;
    internal bool World,Customization;
    bool previousWorld;
    float nextCameraSample;
    // The native selector owns transitions and lights. Read its Head framing
    // without changing its camera, current profile or viewport.
    internal void MatchCamera(EFT.UI.PlayerProfilePreview profile,Action<string> log)
    {
        if (Time.unscaledTime<nextCameraSample && previousWorld==World) return;
        previousWorld=World;
        nextCameraSample=Time.unscaledTime+1;
        Customization=false;
        Camera.ViewAngle=25;
        Camera.HeadTilt=0;
        if (World || !profile || !profile._camera) return;
        try
        {
            var node=profile.GetPositionNode(EFT.UI.PlayerProfilePreview.ECameraViewType.Head);
            if (node==null || !node.CameraPosition) return;
            Camera.ViewAngle=Mathf.Clamp(profile._camera.fieldOfView,18,42);
            Camera.HeadTilt=Mathf.Clamp(Mathf.DeltaAngle(0,node.CameraPosition.localEulerAngles.x),-8,8);
            Customization=true;
        }
        catch(Exception ex)
        {
            nextCameraSample=float.PositiveInfinity;
            log?.Invoke("Using independent portrait framing: "+ex.Message);
        }
    }
    internal float Yaw,Pitch,Zoom=1,Delta;
    internal string Error;
    float previous;
    internal void Open() { Error=null; Reset(); }
    internal void Reset() { Yaw=Pitch=0; Zoom=1; }
    internal void Orbit(float dx,float dy)
    {
        Yaw=(Yaw+dx*.5f)%360;
        Pitch=Math.Clamp(Pitch+dy*.4f,-70,70);
    }
    internal bool Due()
    {
        if (Error!=null) return false;
        float now=Time.unscaledTime;
        if (Camera!=null && now-previous<1f/30f) return false;
        Delta=Camera==null?0:Math.Clamp(now-previous,0,.15f);
        previous=now;
        return true;
    }
    internal void Close()
    {
        var owned=Camera;
        Camera=null;
        Mixer=null;
        Customization=false;
        nextCameraSample=0;
        owned?.Dispose();
    }
}
