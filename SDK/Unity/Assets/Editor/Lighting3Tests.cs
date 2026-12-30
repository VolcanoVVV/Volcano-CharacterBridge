using System;
using UnityEngine;
using CharacterBridge;
using System.Reflection;

public static class Lighting3Tests {
 static void Check(bool ok,string name){if(!ok)throw new Exception("Lighting3 "+name);}
 public static void Run(){
  var shader=new CBShaderIsolation("Zenless",Z30Compiler.Adapt,zen30:true,zen40:true,light3:true);
  var old=new CBShaderIsolation("Zenless",Z30Compiler.Adapt,zen30:true,zen40:true);
  string stamped=shader.Bind(shader.Template("Portrait"),false);
  Check(stamped.Contains("\"CBLighting\"=\"3\"")&&stamped.Contains("\"CBScene31\"=\"1\""),"tag");
  Check(!CBShaderIsolation.SceneSource(false).Contains("CBPaintNormal")&&
        CBShaderIsolation.SceneSource(true).Contains("CBPaintNormal(n,_CBReceiver)"),"shared receiver");
  Check(!old.Bind(old.Template("Portrait"),false).Contains("CBLighting"),"fallback");
  var a=typeof(Portrait).GetNestedType("Adaptation",BindingFlags.NonPublic);
  var curve=a.GetMethod("Transfer",BindingFlags.Static|BindingFlags.NonPublic);
  float Eval(float x,float f)=>(float)curve.Invoke(null,new object[]{x,f});
  Check(Eval(0,0)==0&&Eval(0,.115f)>.12f&&Eval(0,.115f)<.22f,"floor");
  float last=0;
  for(int i=0;i<=200;i++){
   float v=Eval(.005f*i,.115f);
   Check(v>=last&&v<=.91f,"monotone");last=v;
  }
  foreach(int fps in new[]{30,60,120}){
   float current=0;
   for(int i=0;i<fps;i++)current=LightingRig.Approach(current,1,1f/fps,.38f);
   Check(Mathf.Abs(current-(1-Mathf.Exp(-1/.38f)))<.0001f,"smoothing "+fps);
  }
  Check31();
  Debug.Log("LIGHTING3 PASS isolation curve 30/60/120");
  Debug.Log("LIGHTING31 PASS incident shoulder head 30/60/120");
 }
 static void Check31(){
  foreach(float strength in new[]{0,.5f,.82f,1f}){
   float last=0;
   for(int i=0;i<=640;i++){
    float input=i*.025f;
    float power=LightingRig.LampGain(input,1,Vector3.zero,1,strength);
    Check(power>=last&&power<=input,"lamp monotone");
    if(input<=1.6f||strength==0)Check(power==input,"weak light");
    else Check(power<input,"strong light");
    Check(LightingRig.LampGain(input,1,Vector3.back*2,1,strength)==input,"remote light");
    last=power;
   }
  }
  Check(LightingRig.LampGain(float.NaN,1,Vector3.zero,1,1)==0,"invalid light");
  var initial=Vector3.forward;
  var next=Quaternion.Euler(0,1,0)*initial;
  foreach(int fps in new[]{30,60,120}){
   var filter=new HeadResponse();
   float dt=1f/fps;
   Check(filter.Sample(initial,dt,.05f,false)==initial,"first");
   var v=filter.Sample(next,dt,.05f,false);
   Check(v.x>0&&v.x<next.x&&Mathf.Abs(v.magnitude-1)<.00001f,"filtered unit");
   Check(filter.Sample(next,0,.05f,false)==v,"second camera");
   for(int f=1;f<fps/5;f++)v=filter.Sample(next,dt,.05f,false);
   Check(Mathf.Abs(v.x/next.x-(1-Mathf.Exp(-4)))<.0001f,"head timing "+fps);
   Check(filter.Sample(Vector3.right,dt,.05f,false)==Vector3.right,"fast");
   Check(filter.Sample(next,dt,.05f,true)==next,"reset");
   Check(filter.Sample(initial,.5f,.05f,false)==initial,"gap");
   Check(filter.Sample(next,dt,0,false)==next,"off");
  }
 }
}
