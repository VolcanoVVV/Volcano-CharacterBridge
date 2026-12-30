using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace CharacterBridge;

// Some actors have a masked head with no facial mesh channels. Their own
// dialogue player still feeds a dedicated source. Never sample the listener,
// other scene sounds or the user's microphone.
internal sealed class TraderVoice
{
    readonly uLipSync.uLipSyncBakedDataPlayer player;
    readonly AudioSource source;
    readonly SpeechSpectrum spectrum=new();
    readonly Il2CppStructArray<float> samples;
    readonly float[] pcm;
    readonly Action<string> log;
    bool failed;
    internal TraderVoice(uLipSync.uLipSyncBakedDataPlayer player,Action<string> log)
    {
        this.player=player;
        source=player.audioSource;
        this.log=log;
        pcm=new float[AudioSettings.outputSampleRate>48000?2048:1024];
        samples=new Il2CppStructArray<float>(pcm.Length);
    }
    internal SpeechSpectrum.Vowels Read()
    {
        if(failed)return default;
        try
        {
            if(!player || !source || !player.isPlaying || player.audioSource!=source ||
               !source.isActiveAndEnabled || !source.isPlaying || source.mute || source.volume<=0)return default;
            source.GetOutputData(samples,0);
            samples.AsSpan().CopyTo(pcm);
            return spectrum.Analyze(pcm,pcm.Length,AudioSettings.outputSampleRate);
        }
        catch(Exception e)
        {
            failed=true;
            log("CB trader dialogue sample disabled: "+e.Message);
            return default;
        }
        finally
        {
            samples.AsSpan().Clear();
            Array.Clear(pcm);
            spectrum.Clear();
        }
    }
}
