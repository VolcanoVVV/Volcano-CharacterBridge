using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge
{
    // The display reads a live transform and an immutable reference pose for
    // each joint. Never infer the reference from an animated or seated frame.
    internal static class HostSkeleton
    {
        internal static Dictionary<string,Matrix4x4> Rest(Transform root)
        {
            var rest=new Dictionary<string,Matrix4x4>(StringComparer.Ordinal);
            var inverse=root.worldToLocalMatrix;
            foreach(var bone in root.GetComponentsInChildren<Transform>(true))
                if (!rest.TryAdd(bone.name,inverse*bone.localToWorldMatrix)) rest[bone.name]=default;
            return rest;
        }

        // An AI may have another copy of the upper body under the same pelvis.
        // Use the body's skinning table, scoped to this player's actual pelvis.
        // Walk from known limb endpoints when the table omits an ancestor.
        internal static void AddChain(Dictionary<string,Transform> body,Transform tip,Transform pelvis)
        {
            if(!tip || !pelvis || !tip.IsChildOf(pelvis))return;
            for(var bone=tip;bone && bone!=pelvis;bone=bone.parent)
            {
                string name=bone.name;
                if(!body.TryAdd(name,bone) && body[name]!=bone)body[name]=null;
            }
        }
        internal static Dictionary<string,(Transform,Matrix4x4)> Map(Profile profile,Transform root,
            Dictionary<string,Matrix4x4> rest,SkinnedMeshRenderer[] skins=null,
            Dictionary<string,Transform> body=null)
        {
            var wanted=new HashSet<string>(StringComparer.Ordinal);
            foreach(var joint in profile.joints) wanted.Add(joint.driver);
            var map=new Dictionary<string,(Transform,Matrix4x4)>(StringComparer.Ordinal);
            Transform pelvis=null;
            if(body!=null)
            {
                if(!body.TryGetValue("Base HumanPelvis",out pelvis) || !pelvis ||
                    pelvis.name!="Base HumanPelvis" || !pelvis.IsChildOf(root))
                    throw new InvalidOperationException("Invalid player pelvis");
            }
            else foreach(var bone in root.GetComponentsInChildren<Transform>(true))
            {
                if(bone.name!="Base HumanPelvis")continue;
                if(pelvis)throw new InvalidOperationException("Ambiguous pelvis");
                pelvis=bone;
            }
            if(!pelvis)throw new InvalidOperationException("Missing pelvis");
            // Some cutscene actors have a same-name helper below the head.
            // Only a unique reference from the host's skin can resolve a tie.
            HashSet<Transform> referenced=null;
            var duplicates=new HashSet<string>(StringComparer.Ordinal);
            foreach(var bone in pelvis.GetComponentsInChildren<Transform>(true))
            {
                string key=bone.name;
                if(!wanted.Contains(key))continue;
                if(body!=null && body.TryGetValue(key,out var driver) && driver && driver.IsChildOf(pelvis))
                {
                    if(driver.name!=key)throw new InvalidOperationException("Invalid player joint "+key);
                    if(bone!=driver)continue;
                }
                if(!rest.TryGetValue(key,out var basis) || float.IsNaN(basis.determinant) ||
                    float.IsInfinity(basis.determinant) || Mathf.Abs(basis.determinant)<.00001f)
                    throw new InvalidOperationException("Invalid rest joint "+key);
                if(map.TryAdd(key,(bone,basis)))continue;
                if(skins==null || !duplicates.Add(key))
                    throw new InvalidOperationException("Ambiguous joint "+key);
                if(referenced==null)
                {
                    referenced=new HashSet<Transform>();
                    foreach(var skin in skins)
                        foreach(var link in skin.bones)
                            if(link)referenced.Add(link);
                }
                var other=map[key].Item1;
                bool used=referenced.Contains(bone);
                if(used==referenced.Contains(other) ||
                    !(bone.IsChildOf(other) || other.IsChildOf(bone)))
                    throw new InvalidOperationException("Ambiguous skin joint "+key);
                if(used)map[key]=(bone,basis);
            }
            if(map.Count!=wanted.Count)
            {
                wanted.ExceptWith(map.Keys);
                throw new InvalidOperationException("Missing drivers: "+string.Join(", ",wanted));
            }
            return map;
        }
    }

    // Visibility is borrowed only for the accepted camera and released on
    // post-render, on the next frame, and on every failure/teardown path.
    internal sealed class HostVisibility
    {
        readonly SkinnedMeshRenderer[] hosts;
        readonly Mesh[] meshes;
        readonly bool[] changed;
        readonly SkinnedMeshRenderer display;
        readonly bool merchant;
        readonly bool[] torso;
        internal string Status {get;private set;}="waiting for camera";
        int approvedMask;
        internal HostVisibility(SkinnedMeshRenderer[] source,SkinnedMeshRenderer skin,bool merchant=false,Transform bodyRoot=null)
        {
            if(source.Length==0) throw new InvalidOperationException("No host skins");
            this.merchant=merchant;
            display=skin;
            hosts=source;
            meshes=new Mesh[source.Length];
            changed=new bool[source.Length];
            if(bodyRoot)torso=new bool[source.Length];
            for(int i=0;i<source.Length;i++)
            {
                meshes[i]=source[i].sharedMesh;
                if(torso!=null)torso[i]=source[i].transform.IsChildOf(bodyRoot);
            }
        }
        internal bool Intact()
        {
            for(int i=0;i<hosts.Length;i++)
                if(!hosts[i] || !meshes[i] || hosts[i].sharedMesh!=meshes[i])return false;
            return true;
        }
        internal bool Ready(int mask)
        {
            Status="no visible body layer";
            int layer=-1;
            for(int i=0;i<hosts.Length;i++)
            {
                var host=hosts[i];
                if(!host || !meshes[i] || host.sharedMesh!=meshes[i]) return false;
                if(!host.enabled || !host.gameObject.activeInHierarchy) continue;
                int current=host.gameObject.layer;
                // AI head, gloves and alternate LODs need not use the torso layer.
                // A hidden torso must never be revealed by an accessory-only camera.
                if(torso!=null)
                {
                    if(torso[i] && (mask&(1<<current))!=0 && !host.forceRenderingOff &&
                        host.shadowCastingMode!=ShadowCastingMode.ShadowsOnly)layer=current;
                    continue;
                }
                if((mask & (1<<current))==0)
                {
                    if(merchant)continue;
                    return false;
                }
                if(host.forceRenderingOff || host.shadowCastingMode==ShadowCastingMode.ShadowsOnly)return false;
                // Use the body layer for a full merchant. A hair-only or
                // portrait-only camera must not receive a complete character.
                if(merchant)
                {
                    if(host.rootBone && host.rootBone.name=="Base HumanPelvis")layer=current;
                }
                else
                {
                    if(layer>=0 && layer!=current)return false;
                    layer=current;
                }
            }
            if(layer<0 || !display || !display.gameObject.activeInHierarchy) return false;
            Status=null;
            approvedMask=mask;
            display.gameObject.layer=layer;
            display.enabled=true;
            return true;
        }
        internal void Commit()
        {
            for(int i=0;i<hosts.Length;i++)
            {
                var host=hosts[i];
                if(!host.enabled || !host.gameObject.activeInHierarchy || host.forceRenderingOff) continue;
                if((approvedMask & (1<<host.gameObject.layer))==0 ||
                    host.shadowCastingMode==ShadowCastingMode.ShadowsOnly)continue;
                changed[i]=true;
                host.forceRenderingOff=true;
            }
        }
        internal void Restore()
        {
            for(int i=0;i<hosts.Length;i++)
            {
                if(!changed[i]) continue;
                var host=hosts[i];
                if(host && host.forceRenderingOff) host.forceRenderingOff=false;
                changed[i]=false;
            }
            if(display && display.enabled) display.enabled=false;
        }
    }
}
