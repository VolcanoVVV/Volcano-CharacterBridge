using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// The host remains a valid stand-alone shader. Resolve only the selected
// style's slots before Unity scans includes, even those under inactive #ifs.
internal static class CBPassModules {
 static readonly Regex Name=new Regex(@"^[A-Za-z][A-Za-z0-9_]{0,63}$");

 internal static string Bind(string key,string file,string host){
  string module=CBGameShader.HasPassModule(key,file)
   ?File.ReadAllText("ShaderSources/Games/"+key+"/Passes/"+file)
   :null;
  return Compose(host,module);
 }

 internal static string Compose(string host,string module){
  var parts=new Dictionary<string,string>(StringComparer.Ordinal);
  if(module!=null){
   Walk(module,(name,body)=>{
    if(name==null){
     if(!string.IsNullOrWhiteSpace(body))throw new InvalidDataException("HLSL outside a pass slot");
    }else{
     if(string.IsNullOrWhiteSpace(body))throw new InvalidDataException("Empty pass slot "+name);
     parts.Add(name,body);
    }
   });
   if(parts.Count==0)throw new InvalidDataException("Missing pass specialisation");
  }
  var output=new StringBuilder(host.Length);
  Walk(host,(name,body)=>{
   if(name!=null&&parts.TryGetValue(name,out var replacement)){
    output.Append(replacement);parts.Remove(name);
   }else output.Append(body);
  });
  if(parts.Count!=0)throw new InvalidDataException("Unknown pass slots "+string.Join(", ",parts.Keys));
  return output.ToString();
 }

 // Comment-delimited slots allow neutral defaults with no preprocessor.
 // Each has exactly one owner, no nesting and an explicit end.
 static void Walk(string source,Action<string,string> emit){
  var names=new HashSet<string>(StringComparer.Ordinal);
  var body=new StringBuilder();
  string slot=null;
  using var input=new StringReader(source);
  for(string line;(line=input.ReadLine())!=null;){
   var token=line.Trim();
   if(token.StartsWith("// @cb",StringComparison.Ordinal)){
    if(slot!=null||!token.StartsWith("// @cb ",StringComparison.Ordinal))
     throw new InvalidDataException("Invalid pass slot "+line);
    emit(null,body.ToString());body.Clear();
    slot=token.Substring("// @cb ".Length);
    if(!Name.IsMatch(slot)||!names.Add(slot))throw new InvalidDataException("Invalid or duplicate pass slot "+slot);
   }else if(token.StartsWith("// @end",StringComparison.Ordinal)){
    if(slot==null||token!="// @end")throw new InvalidDataException("Invalid pass terminator");
    emit(slot,body.ToString());body.Clear();slot=null;
   }else body.Append(line).Append('\n');
  }
  if(slot!=null)throw new InvalidDataException("Unclosed pass slot "+slot);
  emit(null,body.ToString());
 }
}
