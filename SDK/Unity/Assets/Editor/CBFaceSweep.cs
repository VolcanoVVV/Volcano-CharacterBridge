using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Layout=CBStyleProfile.Layout;

// Inspector for the shared field only. Does not touch importers, recipes, installed packages or runtime shaders.
public sealed class CBFaceSweep:EditorWindow {
 [SerializeField] Texture2D field;
 [SerializeField] Texture2D[] marks=new Texture2D[5];
 [SerializeField] Layout layout=Layout.FacePair;
 [SerializeField] float width=.027f,view;
 [SerializeField] bool invert;
 [SerializeField] Mesh mesh;
 [SerializeField] int slot;
 [SerializeField] int forward;
 [SerializeField] string owner;
 Texture2D sheet;
 Vector2 scroll;
 string error;
 bool dirty;
 static readonly string[] Titles={"正面","右 30°","右 60°","右 90°","右 120°","右 150°","背面","头顶",
  "下方","左 30°","左 60°","左 90°","左 120°","左 150°","右侧误差","左侧误差"};
 static readonly string[] Modes={"双侧 RG","R 镜像","R 反向镜像"};
 static readonly Layout[] Decoders={Layout.FacePair,Layout.FaceSDF,Layout.FaceSDFReverse};
 [MenuItem("CharacterBridge/脸影扫灯")]
 public static void Open()=>GetWindow<CBFaceSweep>("脸影扫灯");
 internal static void ShowSlot(CharacterRecipe recipe,CBStyleProfile draft,int index){
  var w=GetWindow<CBFaceSweep>("脸影扫灯");
  var s=draft.slots[index];w.field=s.packed;w.slot=index;w.layout=s.layout;
  w.invert=s.invertFaceField;w.width=draft.style.faceSoftness;
  var avatar=recipe?CBStyleAssets.Avatar(recipe):null;
  var sm=avatar?avatar.GetComponentInChildren<SkinnedMeshRenderer>(true):null;
  w.mesh=sm?sm.sharedMesh:null;
  w.owner=draft.style.faceShadow2||draft.style.nte3?CBFacePriority.Owner(CBGameShader.Key(draft.style)):"未启用共享脸影";
  w.marks=new Texture2D[5];w.dirty=true;w.view=0;w.forward=0;w.error=null;w.Release();
 }
 void Release(){if(sheet)DestroyImmediate(sheet);sheet=null;}
 void OnDisable()=>Release();
 static Texture2D Field(string title,Texture2D source)=>(Texture2D)EditorGUILayout.ObjectField(title,source,typeof(Texture2D),false);
 void OnGUI(){
  scroll=EditorGUILayout.BeginScrollView(scroll);
  EditorGUILayout.LabelField("头部空间  /  固定姿态与曝光",EditorStyles.boldLabel);
  EditorGUILayout.HelpBox("仅预览共享阈值函数。右为头部 +X，前为 +Z。下方转角只转相机。实际材质的高光、遮挡与专用脸影在成品预览核对。"+
    (string.IsNullOrEmpty(owner)?"":" 当前槽 · "+owner),MessageType.Info);
  EditorGUI.BeginChangeCheck();
  field=Field("线性脸影图",field);
  layout=Decoders[EditorGUILayout.Popup("解码",Math.Max(0,Array.IndexOf(Decoders,layout)),Modes)];
  width=EditorGUILayout.Slider("过渡宽度",width,.008f,.12f);
  invert=EditorGUILayout.Toggle("反相",invert);
  if(field)EditorGUILayout.LabelField(field.width+" × "+field.height+" · "+field.graphicsFormat+" · "+(field.isDataSRGB?"sRGB，请改用线性副本":"线性"));
  mesh=(Mesh)EditorGUILayout.ObjectField(new GUIContent("网格（可选）","留空查看 UV 全图。选择角色的静止网格时，以当前子网格中心为旋转中心。"),mesh,typeof(Mesh),false);
  if(mesh){
   slot=EditorGUILayout.IntSlider("子网格",slot,0,Math.Max(0,mesh.subMeshCount-1));
   forward=EditorGUILayout.Popup("网格正面",forward,new[]{"+Z","−Z","+X","−X"});
   view=EditorGUILayout.Slider("相机转角",view,-180,180);
  }
  EditorGUILayout.LabelField("可选标注 · 线性 RG，R 右侧，G 左侧",EditorStyles.boldLabel);
  for(int i=0;i<5;i++)marks[i]=Field((i+1)*30+"°",marks[i]);
  if(EditorGUI.EndChangeCheck())dirty=true;
  if(GUILayout.Button(dirty?"更新扫灯":"生成扫灯")){
   try{
    var next=Render(field,marks,layout,invert,width,mesh,slot,view+new[]{0f,180f,-90f,90f}[forward],256);
    Release();sheet=next;error=null;dirty=false;
   }catch(Exception ex){error=ex.Message;dirty=true;}
  }
  if(!string.IsNullOrEmpty(error))EditorGUILayout.HelpBox(error,MessageType.Error);
  if(sheet){
   if(dirty)EditorGUILayout.HelpBox("参数已变动，下图仍为上一次结果。",MessageType.Warning);
   EditorGUILayout.HelpBox("标注 ≥ 0.8 为亮，≤ 0.2 为暗，中间值与缺图略过。灰色表示不足两次有效标注。绿、橙、红依次表示单阈值最少偏差 0、1、2 次。",MessageType.None);
   int cols=position.width>=620?4:2;
   for(int i=0;i<16;i++){
    if(i%cols==0)EditorGUILayout.BeginHorizontal();
    EditorGUILayout.BeginVertical();
    EditorGUILayout.LabelField(Titles[i],EditorStyles.miniBoldLabel,GUILayout.MinWidth(55));
    var rect=GUILayoutUtility.GetAspectRect(1,GUILayout.MaxWidth(256));
    GUI.DrawTextureWithTexCoords(rect,sheet,new Rect(i%4*.25f,(3-i/4)*.25f,.25f,.25f),false);
    EditorGUILayout.EndVertical();
    if(i%cols==cols-1)EditorGUILayout.EndHorizontal();
   }
  }
  EditorGUILayout.EndScrollView();
 }

 static void Linear(Texture2D t){
  if(!t)return;
  var importer=AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
  if(t.isDataSRGB||importer&&(importer.sRGBTexture||importer.textureType!=TextureImporterType.Default||importer.alphaIsTransparency))
   throw new InvalidDataException(t.name+" 需为 Default 线性数据，关闭 Alpha 透明扩边。原图未改动。");
 }
 internal static Vector3 Direction(int id){
  if(id==7)return Vector3.up;
  if(id==8)return Vector3.down;
  float angle=id<=6?id*30:id<=13?(8-id)*30:0;
  return Quaternion.AngleAxis(angle,Vector3.up)*Vector3.forward;
 }
 internal static Texture2D Render(Texture2D map,Texture2D[] targets,Layout mode,bool reverse,float feather,
  Mesh face,int index,float cameraAngle,int size){
  if(!map||targets==null||targets.Length!=5||Array.IndexOf(Decoders,mode)<0||!(feather>=.008f&&feather<=.12f)||size<8||size>512)
   throw new ArgumentException("请选择线性脸影图和对应解码方式。");
  Linear(map);foreach(var t in targets)Linear(t);
  if(face&&(index<0||index>=face.subMeshCount||face.GetTopology(index)!=MeshTopology.Triangles||!face.HasVertexAttribute(VertexAttribute.TexCoord0)||face.GetIndexCount(index)==0))
   throw new ArgumentException("该子网格需要三角面和 UV0。");
  var src=File.ReadAllText("ShaderSources/Shared/FaceShadowV2.cginc");
  int start=src.IndexOf("float CBFaceCoverage(",StringComparison.Ordinal);
  int end=src.IndexOf("float3 CBFaceShadowV2(",StringComparison.Ordinal);
  if(start<0||end<=start||src.LastIndexOf("float CBFaceCoverage(",StringComparison.Ordinal)!=start)
   throw new InvalidDataException("共享脸影函数有变化，请更新 SDK 扫灯工具。");
  var old=RenderTexture.active;bool async=ShaderUtil.allowAsyncCompilation;
  Shader shader=null;Material mat=null;Mesh quad=null;RenderTexture rt=null;Texture2D result=null;
  try{
   ShaderUtil.allowAsyncCompilation=false;
   shader=ShaderUtil.CreateShaderAsset(Header+src.Substring(start,end-start)+Footer,false);
   if(!shader||ShaderUtil.ShaderHasError(shader))throw new InvalidDataException("扫灯着色器编译失败，请检查 Unity 日志。");
   mat=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
   mat.SetTexture("_CBPacked",map);
   int mask=0;
   for(int j=0;j<5;j++)if(targets[j]){mat.SetTexture("_Mark"+j,targets[j]);mask|=1<<j;}
   mat.SetInt("_Marks",mask);
   mat.SetVector("_CBMapOptions",new Vector4((int)mode,0,0,0));
   mat.SetVector("_CBPaintMode",new Vector4(0,0,0,reverse?-feather:feather));
   Matrix4x4 viewMatrix=Matrix4x4.identity;
   if(!face){
    quad=new Mesh{hideFlags=HideFlags.HideAndDontSave};
    quad.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
    quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};quad.triangles=new[]{0,1,2,2,3,0};
    index=0;
   }else{
    var bounds=face.GetSubMesh(index).bounds;
    float radius=Mathf.Max(.00001f,bounds.extents.magnitude*1.02f);
    viewMatrix=Matrix4x4.Scale(Vector3.one/radius)*Matrix4x4.Rotate(Quaternion.Euler(0,cameraAngle,0))*Matrix4x4.Translate(-bounds.center);
   }
   mat.SetMatrix("_View",GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-1,1,-1,1,-2,2),true)*viewMatrix);
   rt=RenderTexture.GetTemporary(size*4,size*4,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear,1);
   using(var cmd=new CommandBuffer{name="CB Face field inspection"}){
    cmd.SetRenderTarget(rt);cmd.ClearRenderTarget(true,true,new Color(.025f,.032f,.04f,1));
    var block=new MaterialPropertyBlock();
    for(int j=0;j<16;j++){
     cmd.SetViewport(new Rect(j%4*size,(3-j/4)*size,size,size));
     var d=Direction(j);
     block.SetVector("_Ray",new Vector4(d.x,d.y,d.z,j<14?0:j==14?1:2));
     cmd.DrawMesh(face?face:quad,Matrix4x4.identity,mat,index,0,block);
    }
    Graphics.ExecuteCommandBuffer(cmd);
   }
   RenderTexture.active=rt;
   result=new Texture2D(size*4,size*4,TextureFormat.RGBA32,false,true){hideFlags=HideFlags.HideAndDontSave};
   result.ReadPixels(new Rect(0,0,size*4,size*4),0,0,false);result.Apply(false,false);
   if(ShaderUtil.ShaderHasError(shader))throw new InvalidDataException("扫灯着色器未通过编译。");
   return result;
  }catch{if(result)DestroyImmediate(result);throw;}
  finally{
   RenderTexture.active=old;ShaderUtil.allowAsyncCompilation=async;
   if(rt)RenderTexture.ReleaseTemporary(rt);
   if(quad)DestroyImmediate(quad);if(mat)DestroyImmediate(mat);if(shader)DestroyImmediate(shader);
  }
 }
 const string Header=@"Shader ""Hidden/CB/FieldSweep"" {
 Properties{ _CBPacked(""field"",2D)=""gray""{} }
 SubShader{Pass{Cull Off ZTest LEqual ZWrite On
 CGPROGRAM
 #pragma target 4.5
 #pragma vertex vert
 #pragma fragment frag
 #include ""UnityCG.cginc""
 float4x4 _View;
 float4 _CBMapOptions,_CBPaintMode,_Ray;
 static const float3 _CBFaceAxisX=float3(1,0,0),_CBFaceAxisY=float3(0,1,0);
 // A sweep has no color pass to provide the shared shade sampler.
 UNITY_DECLARE_TEX2D(_CBPacked);
 #undef UNITY_SAMPLE_TEX2D_SAMPLER
 #define UNITY_SAMPLE_TEX2D_SAMPLER(tex,other,coord) UNITY_SAMPLE_TEX2D(tex,coord)
 sampler2D _Mark0,_Mark1,_Mark2,_Mark3,_Mark4;
 float _Marks;
 struct CB2Pixel{float2 uv;float3 l;float nl;};
 float3 CBWaveUnit(float3 v,float3 alternate){return normalize(v);}
 float3 CBToneUnit(float3 v){return normalize(v);}
 struct Input{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
 Input vert(appdata_base a){Input o;o.pos=mul(_View,a.vertex);o.uv=a.texcoord.xy;return o;}
 ";
 const string Footer=@"
 float4 frag(Input i):SV_Target{
  if(_Ray.w==0){
   CB2Pixel p;p.uv=i.uv;p.l=_Ray.xyz;p.nl=_Ray.z;
   float lit=CBFaceCoverage(p);return float4(lit,lit,lit,1);
  }
  float2 m[5]={tex2D(_Mark0,i.uv).rg,tex2D(_Mark1,i.uv).rg,tex2D(_Mark2,i.uv).rg,tex2D(_Mark3,i.uv).rg,tex2D(_Mark4,i.uv).rg};
  int count=0,dark=0,mistakes=0;
  // Minimum error for a prefix of lit pixels, including empty and full prefixes.
  [unroll] for(int j=0;j<5;j++){
   float v=_Ray.w==1?m[j].r:m[j].g;
   if((((int)_Marks>>j)&1)==0||(v>.2&&v<.8))continue;
   count++;
   if(v<=.2)dark++;else mistakes=min(dark,mistakes+1);
  }
  return count<2?float4(.22,.22,.22,1):mistakes==0?float4(.04,.53,.25,1):mistakes==1?float4(1,.49,.05,1):float4(.95,.04,.07,1);
 }
 ENDCG
 }}}
 ";
}
