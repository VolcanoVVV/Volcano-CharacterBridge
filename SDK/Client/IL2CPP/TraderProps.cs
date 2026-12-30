using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge
{
    public sealed partial class Rig
    {
        // Vender scenes animate item/prop tracks alongside the actor pelvis.
        // The original palms already describe each grip, including sliding
        // contacts. Never reparent a track or write to the scene skeleton.
        internal sealed class TraderContacts
        {
            readonly Rig rig;
            readonly Transform root;
            readonly Surface[] surfaces;
            readonly Transform leftShoulder,rightShoulder;
            internal int Count=>surfaces.Length;
            internal bool Ready=>root && rig.firstArm!=null && rig.secondArm!=null;
            internal int Motion {get;private set;}
            bool sampled;
            Vector3 leftStart,rightStart,leftModel,rightModel;
            // Track free gestures independently of props. Stop reading extra
            // positions after both palms on both rigs have moved 2 cm.
            void Observe(Vector3 left,Vector3 right)
            {
                if(Motion==15)return;
                var local=root.worldToLocalMatrix;
                left=local.MultiplyPoint3x4(left);
                right=local.MultiplyPoint3x4(right);
                var a=local.MultiplyPoint3x4(DisplayPalm(true));
                var b=local.MultiplyPoint3x4(DisplayPalm(false));
                if(!sampled)
                {
                    leftStart=left;rightStart=right;leftModel=a;rightModel=b;
                    sampled=true;
                    return;
                }
                if((left-leftStart).sqrMagnitude>.0004f)Motion|=1;
                if((right-rightStart).sqrMagnitude>.0004f)Motion|=2;
                if((a-leftModel).sqrMagnitude>.0004f)Motion|=4;
                if((b-rightModel).sqrMagnitude>.0004f)Motion|=8;
            }
            internal float LeftError {get;private set;}
            internal float RightError {get;private set;}
            internal int Active {get;private set;}
            internal int Seen {get;private set;}
            readonly struct Surface
            {
                readonly Transform track;
                readonly Renderer mesh;
                readonly Mesh rigid;
                readonly Transform basis;
                internal Surface(Transform track,Renderer mesh,Mesh rigid)
                {
                    this.track=track;
                    this.mesh=mesh;
                    this.rigid=rigid;
                    basis=mesh.transform;
                }

                internal void Measure(Transform root,Vector3 left,Vector3 right,ref float l,ref float r)
                {
                    if(!track || track.parent!=root || !track.gameObject.activeInHierarchy ||
                        !mesh || !mesh.enabled || mesh.forceRenderingOff || !mesh.gameObject.activeInHierarchy ||
                        mesh.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)return;
                    if(rigid)
                    {
                        if(!basis.IsChildOf(track))return;
                        // Mesh-local bounds retain the orientation of thin, tilted
                        // clipboards. World AABBs also contain much of the torso.
                        var bounds=rigid.bounds;
                        var toLocal=basis.worldToLocalMatrix;
                        var toWorld=basis.localToWorldMatrix;
                        l=Mathf.Min(l,Gap(bounds,toLocal,toWorld,left));
                        r=Mathf.Min(r,Gap(bounds,toLocal,toWorld,right));
                    }
                    else
                    {
                        var box=mesh.bounds;
                        if(box.size.sqrMagnitude>1.6f)return;
                        l=Mathf.Min(l,(box.ClosestPoint(left)-left).sqrMagnitude);
                        r=Mathf.Min(r,(box.ClosestPoint(right)-right).sqrMagnitude);
                    }
                }
                static float Gap(Bounds box,Matrix4x4 toLocal,Matrix4x4 toWorld,Vector3 point)
                {
                    var closest=box.ClosestPoint(toLocal.MultiplyPoint3x4(point));
                    return (toWorld.MultiplyPoint3x4(closest)-point).sqrMagnitude;
                }
            }

            internal TraderContacts(Rig rig,Transform pelvis)
            {
                this.rig=rig;
                root=pelvis.parent;
                surfaces=Array.Empty<Surface>();
                if(!root || rig.firstArm==null || rig.secondArm==null || rig.P.ik<=0)return;
                foreach(var link in rig.links)
                {
                    if(link.src.name=="Base HumanLCollarbone" && rig.firstArm.a.dst.IsChildOf(link.dst))leftShoulder=link.dst;
                    if(link.src.name=="Base HumanRCollarbone" && rig.secondArm.a.dst.IsChildOf(link.dst))rightShoulder=link.dst;
                }
                var found=new List<Surface>();
                var tracks=new HashSet<Transform>();
                for(int i=0;i<root.childCount;i++)
                {
                    var child=root.GetChild(i);
                    var name=child.name;
                    if(child==pelvis || !(name.StartsWith("item_",StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("prop_",StringComparison.OrdinalIgnoreCase)) ||
                        name.Contains("chair",StringComparison.OrdinalIgnoreCase))continue;
                    tracks.Add(child);
                    foreach(var renderer in child.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var filter=renderer.GetComponent<MeshFilter>();
                        if(filter && filter.sharedMesh)found.Add(new Surface(child,renderer,filter.sharedMesh));
                    }
                }
                // Animated paper may have a sibling skin instead of a mesh
                // beneath the track. Require an explicit link to a prop bone.
                if(tracks.Count>0)
                    foreach(var skin in (root.parent?root.parent:root).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if(!skin || !skin.sharedMesh || !skin.rootBone || Array.IndexOf(rig.Drivers,skin)>=0)continue;
                        var branch=skin.rootBone;
                        while(branch && branch.parent!=root)branch=branch.parent;
                        if(branch && tracks.Contains(branch))found.Add(new Surface(branch,skin,null));
                    }
                surfaces=found.ToArray();
            }
            static Vector3 Native(Chain arm)=>arm.contact?.NativeGrip??arm.c.src.position;
            static Vector3 Display(Chain arm)=>arm.contact?.DisplayGrip(0)??arm.c.dst.position;
            internal Vector3 NativePalm(bool left)=>Native(left?rig.firstArm:rig.secondArm);
            internal Vector3 DisplayPalm(bool left)=>Display(left?rig.firstArm:rig.secondArm);

            float Align(Chain arm,Transform shoulder,Vector3 native,float gap,int bit)
            {
                // A continuous falloff avoids a snap when the actor puts down a prop.
                float weight=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.055f,.135f,Mathf.Sqrt(gap)));
                if(!(weight>0))return 0;
                var upper=arm.a.dst;
                var goal=arm.c.dst.position+(native-Display(arm))*weight;
                var radius=arm.upper+arm.lower-.0001f;
                if(shoulder && (goal-upper.position).sqrMagnitude>radius*radius)
                    rig.Recruit(shoulder,upper,goal,radius,12*weight);
                var start=upper.position;
                rig.SolveGoal(arm,start,goal,arm.b.src.position-start,0,rig.P.ik);
                Active|=bit;
                return Vector3.Distance(native,Display(arm));
            }
            internal void Apply()
            {
                Active=0;
                LeftError=RightError=0;
                if(!Ready || (Count==0 && Motion==15))return;
                var left=Native(rig.firstArm);
                var right=Native(rig.secondArm);
                float l=float.MaxValue,r=float.MaxValue;
                foreach(var item in surfaces)item.Measure(root,left,right,ref l,ref r);
                LeftError=Align(rig.firstArm,leftShoulder,left,l,1);
                RightError=Align(rig.secondArm,rightShoulder,right,r,2);
                Seen|=Active;
                Observe(left,right);
            }
        }
    }
}
