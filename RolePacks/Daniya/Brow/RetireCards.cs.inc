  // The PMX paints opaque cool-grey shadows on six floating islands. Remove
  // only their indices, preserving all vertex addresses, UVs and morphs.
  int lash=System.Array.IndexOf(slots,"M008_jie1");
  int shade=System.Array.IndexOf(slots,"M010_zhou1");
  if(lash<0||shade<0||mesh.GetIndexCount(shade)!=216||mesh.GetIndexCount(lash)!=2634)
   throw new System.InvalidOperationException("Unreviewed Daniya eye geometry");
  var uv=mesh.uv;
  bool Card(int i)=>uv[i].y>.148f&&uv[i].y<.161f&&UnityEngine.Mathf.Abs(uv[i].x-.5f)<.073f;
  var indices=mesh.GetTriangles(lash);
  var kept=new System.Collections.Generic.List<int>(indices.Length);
  for(int j=0;j<indices.Length;j+=3){
   bool drop=Card(indices[j]);
   if(drop!=Card(indices[j+1])||drop!=Card(indices[j+2]))
    throw new System.InvalidOperationException("Daniya crease island crossed a lash triangle");
   if(!drop){kept.Add(indices[j]);kept.Add(indices[j+1]);kept.Add(indices[j+2]);}
  }
  if(indices.Length-kept.Count!=126)throw new System.InvalidOperationException("Unexpected crease triangle count");
  mesh.SetTriangles(kept,lash,true);
  mesh.SetTriangles(System.Array.Empty<int>(),shade,true);
  UnityEngine.Debug.Log("DANIYA BROW 72 brow + 42 crease triangles retired");
