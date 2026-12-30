using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge;

// Positions are proportions of projected eye spacing. An axis only takes
// ownership after movement, and only when a corresponding channel exists.
internal readonly record struct FaceHandle(string Label,float X,float Y,string Up,string Down,string Out=null,string In=null)
{
    internal static readonly FaceHandle[] All=[
        new("右眉",-.53f,-.34f,"raiseR","lowerR",null,"browInR"),
        new("左眉", .53f,-.34f,"raiseL","lowerL",null,"browInL"),
        new("眉心",0,-.29f,"browCenterUp","browCenterDown"),
        new("双眉",0,-.55f,"browUp","browDown"),
        new("右上眼睑",-.50f,-.08f,"wideEyeR","upperR"),
        new("左上眼睑", .50f,-.08f,"wideEyeL","upperL"),
        new("右下眼睑",-.50f,.15f,"lowerLidR",null),
        new("左下眼睑", .50f,.15f,"lowerLidL",null),
        new("右颊",-.74f,.35f,"cheekR",null),
        new("左颊", .74f,.35f,"cheekL",null),
        new("右嘴角",-.24f,.62f,"liftR","frownR","stretchR","narrowR"),
        new("左嘴角", .24f,.62f,"liftL","frownL","stretchL","narrowL"),
        new("嘴部",0,.60f,"mouthUp","mouthDown","wide","narrow"),
        new("下颌",0,.86f,"jawUp","open","jawLeft","jawRight")
    ];

    internal static bool Axis(string positive,string negative,float delta,HashSet<string> keys,
        Dictionary<string,float> basis,Dictionary<string,float> dst,Dictionary<string,float> inherited=null)
    {
        bool plus=positive!=null && keys.Contains(positive);
        bool minus=negative!=null && keys.Contains(negative);
        if (!plus && !minus) return false;
        if (Math.Abs(delta)<.035f)
        {
            if (plus) { if (basis.TryGetValue(positive,out var p)) dst[positive]=p; else dst.Remove(positive); }
            if (minus) { if (basis.TryGetValue(negative,out var m)) dst[negative]=m; else dst.Remove(negative); }
            return false;
        }
        float Start(string key)=>basis.TryGetValue(key,out var v)?v:inherited?.GetValueOrDefault(key)??0;
        float old=(plus?Start(positive):0)-(minus?Start(negative):0);
        float value=MathF.Round(Math.Clamp(old+delta,-1,1)*100)*.01f;
        if (plus) dst[positive]=Math.Max(0,value);
        if (minus) dst[negative]=Math.Max(0,-value);
        return true;
    }
}

internal sealed partial class StudioPanel
{
    Vector2 dragOrigin;
    FaceHandle heldNode;
    readonly Dictionary<string,float> inheritedValues=new();
    bool Supported(string key)=>key!=null && editor.Keys.Contains(key);

    void DrawFaceView()
    {
        const int x=983+StateWidth;
        var view=editor.View;
        var cam=view.Camera;
        Box(R(x,0,PreviewWidth,PanelHeight),Rail,12);
        Text(R(x+18,13,218,36),view.World?"战局  /  正脸镜头":"自定义  /  角色预览",Mint,17,TextAnchor.MiddleLeft,true);
        if (Button(R(x+256,15,104,32),"回到正面")) view.Reset();
        var rect=R(x+18,62,342,456);
        Box(rect,Background);
        if (cam!=null && cam.Target)
        {
            if (ev.type==EventType.Repaint) GUI.DrawTexture(rect,cam.Target,ScaleMode.StretchToFill,false);
            if (nodes && !manual && !compare && editor.Simulation==null) DrawHandles(cam,rect);
            if (Hit(rect)) { expressionDrag="@orbit"; dragOrigin=ev.mousePosition; }
            if (Moving && expressionDrag=="@orbit")
            {
                var d=ev.mousePosition-dragOrigin;
                dragOrigin=ev.mousePosition;
                view.Orbit(d.x,d.y);
            }
            if (Over(rect) && ev.type==EventType.ScrollWheel)
            {
                view.Zoom=Mathf.Clamp(view.Zoom*Mathf.Exp(-ev.delta.y*.08f),.55f,1.65f);
                ev.Use();
            }
        }
        else if (view.Error!=null)
        {
            if (Button(R(x+65,250,248,36),view.Error+"  ↻")) view.Open();
        }
        else Text(rect,"正在准备角色预览…",Soft,15,TextAnchor.MiddleCenter);
        Text(R(x+18,523,338,29),"缩放  "+Mathf.RoundToInt(view.Zoom*100)+"%",Soft,13);
        Hint(R(x+18,523,338,29),"拖动预览旋转 360°，滚轮缩放。不会改变游戏视角。");
        if (Button(R(x+18,560,166,36),"观察",!nodes || manual)) nodes=false;
        if (Button(R(x+194,560,166,36),"节点编辑  ·  实验",nodes && !manual))
        {
            if (manual) SetManual(false);
            StopSimulation();
            compare=false;
            editor.Preview=selectedPreset;
            nodes=true;
            view.Reset();
        }
        string tip=nodes&&!manual ? (compare || editor.Simulation!=null ? "返回草稿后可拖动节点" :
            Math.Abs(view.Yaw)>12 && Math.Abs(view.Yaw)<348 || Math.Abs(view.Pitch)>12 ?
            "回到正面继续编辑节点" : "拖动面部节点调整预设，空白处旋转") :
            view.Customization ? "自定义 · 头部机位" :
            cam?.Following==true ? "跟随当前角色姿态" : "独立模型预览";
        Text(R(x+18,611,343,30),tip,White,14);
        Hint(R(x+18,560,166,36),"拖动旋转，滚轮缩放。只影响右侧预览。");
        Hint(R(x+194,560,166,36),"正面视图中拖动节点调整表情。可用节点取决于模型通道，位置为估算值。");
        for(int i=0;i<3;i++) Box(R(x+363-i*5,701,3,3),Soft);
    }

    void DrawHandles(ExpressionCamera cam,Rect rect)
    {
        var view=editor.View;
        if ((Math.Abs(view.Yaw)>12 && Math.Abs(view.Yaw)<348) || Math.Abs(view.Pitch)>12) return;
        float unit=cam.EyeSpan*rect.width;
        var origin=rect.position+Vector2.Scale(cam.EyeCenter,rect.size);
        if (!float.IsFinite(unit) || unit<1) return;
        foreach (var handle in FaceHandle.All)
        {
            if (!Supported(handle.Up) && !Supported(handle.Down) && !Supported(handle.Out) && !Supported(handle.In)) continue;
            var center=origin+new Vector2(handle.X,handle.Y)*unit;
            bool dragging=expressionDrag=="@node" && heldNode==handle;
            if (!rect.Contains(center) && !dragging) continue;
            var hit=R(center.x-9,center.y-9,18,18);
            if (Hit(hit))
            {
                Remember();
                inheritedValues.Clear();
                foreach(var channel in editor.Source.channels) inheritedValues[channel.key]=channel.value;
                expressionDrag="@node";
                heldNode=handle;
                dragOrigin=ev.mousePosition;
                dragging=true;
                var first=Supported(handle.Up)?handle.Up:Supported(handle.Down)?handle.Down:Supported(handle.Out)?handle.Out:handle.In;
                section="全部";
                FilterChannels();
                channelsList.Reveal(visibleChannels.FindIndex(c=>c.key==first),ChannelRows);
            }
            if (dragging && Moving && undo!=null)
            {
                var movement=(ev.mousePosition-dragOrigin)/65;
                var values=selectedPreset.Channels;
                FaceHandle.Axis(handle.Up,handle.Down,-movement.y,editor.Keys,undo,values,inheritedValues);
                FaceHandle.Axis(handle.Out,handle.In,handle.X<0?-movement.x:movement.x,editor.Keys,undo,values,inheritedValues);
                Touch();
            }
            if (Over(hit) || dragging) help=handle.Label+"   ·   上下拖动调节幅度，有横向通道时左右拖动调节宽度";
            if (dragging) center+=Vector2.ClampMagnitude(ev.mousePosition-dragOrigin,18);
            Box(R(center.x-6,center.y-6,12,12),Ink,6,true);
            Box(R(center.x-4,center.y-4,8,8),dragging||Over(hit)?Amber:Mint,4,true);
        }
    }
}
