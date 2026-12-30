using System;
using UnityEngine;

namespace CharacterBridge
{
    // Sample the animated NPC mesh, without modifying it or its audio player.
    // Resolve names once. Only the display owns the written weights.
    internal sealed class TraderFace
    {
        readonly SkinnedMeshRenderer source,target;
        readonly Mesh original,model;
        readonly SpeechPose voice;
        readonly Transform head,driver;
        readonly Quaternion offset;
        readonly int[] input,output;
        readonly float[] previous,written;
        int changed;
        [Flags] internal enum Signal { Speech=1, Blink=2, Gaze=4, Head=8 }
        internal Signal Observed { get; private set; }
        readonly Quaternion initialHead;
        static readonly string[] Names={
            "eyeBlinkLeft","eyeBlinkRight","eyeLookOutLeft","eyeLookInRight","eyeLookInLeft","eyeLookOutRight",
            "eyeLookUpLeft","eyeLookUpRight","eyeLookDownLeft","eyeLookDownRight",
            "Phoneme_A","Phoneme_I","Phoneme_U","Phoneme_E","Phoneme_O","Phoneme_M_B_P","Phoneme_F_V",
            "Phoneme_W_Q","Phoneme_L","Phoneme_C_D_G_J_K_N_R_S_Y_Z","Phoneme_C_D_G_K_N_R_S_Y_Z",
            "jawOpen","mouthClose","mouthFunnel","mouthPucker","mouthStretchLeft","mouthStretchRight"
        };
        static int Find(Mesh mesh,string name)
        {
            int Exact(string key)
            {
                int id=mesh.GetBlendShapeIndex("ARKIT_Blendshapes."+key);
                return id>=0?id:mesh.GetBlendShapeIndex(key);
            }
            int index=Exact(name);
            // Both conventions occur in the same game build. A working jaw
            // channel alone doesn't mean that the dialogue drives the jaw.
            return index<0 && name.StartsWith("Phoneme_",StringComparison.Ordinal)
                ?Exact("Phonemes_"+name.Substring(8)):index;
        }
        internal static SkinnedMeshRenderer Locate(SkinnedMeshRenderer[] skins)
        {
            SkinnedMeshRenderer fallback=null;
            foreach(var skin in skins)
            {
                if(!skin || !skin.sharedMesh || skin.sharedMesh.blendShapeCount==0)continue;
                var mesh=skin.sharedMesh;
                if(Find(mesh,"Phoneme_A")>=0)return skin;
                if(Find(mesh,"jawOpen")>=0 || Find(mesh,"eyeBlinkLeft")>=0)fallback=skin;
            }
            return fallback;
        }
        internal bool Blink=>input[0]>=0 && input[1]>=0 && output[0]>=0 && output[1]>=0;
        internal bool Look=>input[2]>=0 && input[4]>=0 && input[6]>=0 && input[8]>=0 &&
            output[2]>=0 && output[3]>=0 && output[4]>=0 && output[5]>=0;
        internal bool Phonemes=>input[10]>=0;
        internal Func<SpeechSpectrum.Vowels> Dialogue;
        internal bool Speech=>(Phonemes || input[21]>=0 || Dialogue!=null) && voice.Available;
        // Some importers discard phoneme names. Only borrow indices from
        // the game's own player for this exact mesh, never a global table.
        internal void BindChannel(string sound,int id)
        {
            if(!original || id<0 || id>=original.blendShapeCount)return;
            int slot=sound switch
            {
                "A"=>10,"I"=>11,"U"=>12,"E"=>13,"O"=>14,"BP" or "M"=>15,"FV"=>16,
                "L"=>18,"KGH"=>19,"DT" or "N" or "R" or "SH_ZH" or "C_S_Z"=>20,_=>-1
            };
            if(slot<0 || input[slot]>=0)return;
            // Several sounds can deliberately refer to the same curve.
            // E and I on a shared channel must never count twice.
            if(Array.IndexOf(input,id)>=0)return;
            input[slot]=id;
        }
        internal bool Head=>driver && head;
        internal TraderFace(SkinnedMeshRenderer originalFace,Rig rig,Transform sourceHead)
        {
            source=originalFace;
            original=source?source.sharedMesh:null;
            target=rig.Skin;
            model=target.sharedMesh;
            var role=rig.P.art.role;
            var face=new FacePose(model,role?.performance);
            voice=new SpeechPose(target,face,role?.performance);
            input=Array.ConvertAll(Names,name=>original?Find(original,name):-1);
            int Key(string key)=>face.channels.Find(c=>c.key==key)?.shape??-1;
            int Gaze(int slot)=>role?.gaze?.channels!=null && role.gaze.channels.Length>slot?
                model.GetBlendShapeIndex(role.gaze.channels[slot]):-1;
            output=new[]{Key("closeL"),Key("closeR"),Gaze(0),Gaze(1),Gaze(2),Gaze(3),Key("press"),Key("bite")};
            previous=new float[output.Length];
            written=new float[output.Length];
            driver=sourceHead;
            foreach(var joint in rig.P.joints)
                if(joint.driver=="Base HumanHead")
                {
                    foreach(var bone in target.bones)
                        if(bone && bone.name==joint.source){head=bone;break;}
                    break;
                }
            // Rig has already converted the bind axes. Preserve that correction
            // while tracking late head turns from the original animation.
            if(Head)
            {
                initialHead=driver.localRotation;
                offset=Quaternion.Inverse(driver.rotation)*head.rotation;
            }
        }
        float Read(int slot)
        {
            if(input[slot]<0)return 0;
            float value=source.GetBlendShapeWeight(input[slot])*.01f;
            return value>0?Mathf.Min(1,value):0;
        }
        void Write(int slot,float amount)
        {
            int id=output[slot];
            if(id<0)return;
            float before=target.GetBlendShapeWeight(id);
            float next=100*Mathf.Clamp01(amount);
            if(Mathf.Abs(before-next)<.001f)return;
            previous[slot]=before;
            written[slot]=next;
            changed|=1<<slot;
            target.SetBlendShapeWeight(id,next);
        }
        internal void Restore()
        {
            voice.Restore();
            if(changed!=0 && target && target.sharedMesh==model)
                for(int j=0;j<output.Length;j++)
                    if((changed&(1<<j))!=0 && Mathf.Abs(target.GetBlendShapeWeight(output[j])-written[j])<.001f)
                        target.SetBlendShapeWeight(output[j],previous[j]);
            changed=0;
        }
        internal void Apply(float dt)
        {
            if(!target || target.sharedMesh!=model)return;
            if(!ReferenceEquals(original,null) && (!source || source.sharedMesh!=original))return;
            if(Head)
            {
                head.rotation=driver.rotation*offset;
                if((Observed&Signal.Head)==0 && Quaternion.Angle(initialHead,driver.localRotation)>1)
                    Observed|=Signal.Head;
            }
            if(Blink)
            {
                float l=Read(0),r=Read(1);
                if(Mathf.Max(l,r)>.12f)Observed|=Signal.Blink;
                Write(0,l);Write(1,r);
            }
            if(Look)
            {
                float left=(Read(2)+Read(3)-Read(4)-Read(5))*.5f;
                float up=(Read(6)+Read(7)-Read(8)-Read(9))*.5f;
                if(Mathf.Abs(left)+Mathf.Abs(up)>.03f)Observed|=Signal.Gaze;
                Write(2,left);Write(3,-left);Write(4,up);Write(5,-up);
            }
            if(!Speech)return;
            float press=Mathf.Max(Read(15),Read(22)),bite=Read(16);
            float spread=(Read(25)+Read(26))*.5f;
            float consonant=Mathf.Max(Read(19),Read(20));
            var v=new SpeechSpectrum.Vowels{
                a=Read(10),i=Mathf.Max(Read(11),consonant*.36f),
                u=Mathf.Max(Read(12),Read(17)*.75f),e=Mathf.Max(Read(13),Read(18)*.44f),o=Read(14)
            };
            if(v.Sum<.01f)
            {
                float jaw=Read(21);
                v.u=Read(24)*jaw;v.o=Read(23)*jaw;v.i=spread*jaw;
                v.a=jaw*Mathf.Clamp01(1-v.u-v.o-v.i);
            }
            if(v.Sum<.01f && press<=0 && bite<=0 && Dialogue!=null)v=Dialogue();
            if(press>.8f)voice.Reset();
            voice.Apply(v,dt,1-press);
            if(v.Sum>.01f && voice.Contribution>1)Observed|=Signal.Speech;
            if(press>0)Write(6,press);
            if(bite>0)Write(7,bite);
        }
    }
}
