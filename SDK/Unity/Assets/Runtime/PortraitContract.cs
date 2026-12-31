using System;
using System.IO;

namespace CharacterBridge {
// The camera consumes these capabilities. Only this reader knows historical
// tag spellings or resource revisions. No Unity calls on the draw path.
internal readonly struct PortraitContract {
 internal enum Blend { Private, PremulRGB, PremulRGBA, FilteredRGBA }
 internal readonly Blend Mode;
 internal readonly bool PrivateDirect;
 internal readonly bool Historical;

 PortraitContract(Blend mode,bool direct=false,bool historical=false){
  Mode=mode;PrivateDirect=direct;Historical=historical;
 }

 // Stable descriptor values. Unknown shader tags keep their own filter.
 internal static string Describe(string tag){
  switch(tag){
   case "PremulRGB":case "PremulRGBA":case "PrivatePremulRGBA":case "FilteredRGBA":return tag;
   case "EF30":return "FilteredRGBA";
   default:return "Private";
  }
 }
 internal static void Validate(string declaration){
  if(!string.IsNullOrEmpty(declaration)&&Describe(declaration)!=declaration)
   throw new InvalidDataException("CB116 unknown portraitComposite declaration");
 }
 internal static PortraitContract Resolve(string declaration,string tag,int pass,uint crc){
  Validate(declaration);
  string kind=Describe(tag);
  if(!string.IsNullOrEmpty(declaration)){
   if(declaration!=kind)throw new InvalidDataException("CB117 portraitComposite does not match shader");
  }else if(string.IsNullOrEmpty(tag)){
   return HistoricalBundle(crc,pass);
  }
  if(pass!=1)return default;
  switch(kind){
   case "PremulRGB":return new PortraitContract(Blend.PremulRGB);
   case "PremulRGBA":return new PortraitContract(Blend.PremulRGBA);
   case "FilteredRGBA":return new PortraitContract(Blend.FilteredRGBA);
   case "PrivatePremulRGBA":return new PortraitContract(Blend.Private,true);
   default:return default;
  }
 }

 // Frozen compatibility table for untagged, undeclared display bundles.
 // A private pass can crop its own resolve but must never join another draw.
 static PortraitContract HistoricalBundle(uint crc,int pass){
  if(pass!=1)return default;
  switch(crc){
   case 0x8c142706u:return new PortraitContract(Blend.Private,true,true);
   case 0x3bb343c2:case 0x1c108666:case 0x5f1731f5:case 0x6dfd0c35:
    return new PortraitContract(Blend.PremulRGB,false,true);
   case 0x28dd5a80:return new PortraitContract(Blend.PremulRGBA,false,true);
   default:return default;
  }
 }
}
}
