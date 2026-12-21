#nullable enable
// Include in a cadCompanion .NET host. This adapter validates the wire format
// and passes staging to a host-owned callback. No commands, file IO or CAD writes.
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Security.Cryptography;

namespace CadCompanion.DotNet {
 public static class MethodBG08 {
  const string Protocol="BTS-PS/G08/MethodB/1";
  static void Require(bool valid) {
   if(!valid)throw new InvalidOperationException("Invalid G08 request");
  }
  static string Text(JsonElement value) {
   var text=value.GetString();
   if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("Invalid G08 request");
   return text;
  }
  static void Unique(JsonElement v){
   if(v.ValueKind==JsonValueKind.Object){
    var keys=new HashSet<string>();
    foreach(var p in v.EnumerateObject()){Require(keys.Add(p.Name));Unique(p.Value);}
   }else if(v.ValueKind==JsonValueKind.Array)foreach(var item in v.EnumerateArray())Unique(item);
  }
  static double Number(JsonElement n) {
   double v=n.GetDouble(); Require(double.IsFinite(v)&&Math.Abs(v)<=1e8); return v;
  }
  static double[] Point(JsonElement a,int n=2) {
   Require(a.GetArrayLength()==n); return a.EnumerateArray().Select(Number).ToArray();
  }
  public static byte[] Receive(byte[] header,byte[] content,string? approvedStagePin=null,
                   Action<string,byte[]>? stage=null) {
   Require(header.Length is >0 and <=16384 && content.Length is >0 and <=16777216);
   using var h=JsonDocument.Parse(header);
   var req=h.RootElement; Unique(req);Require(req.EnumerateObject().Count()==5);
   string op=Text(req.GetProperty("operation"));
   string pin=Text(req.GetProperty("request"));
   string hash=Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
   Require(Text(req.GetProperty("schema"))==Protocol&&!req.GetProperty("execute").GetBoolean());
   Require(hash==Text(req.GetProperty("payload_sha256"))&&pin.Length==64&&pin.All(Uri.IsHexDigit));
   Require(op=="VALIDATE_ONLY"||op=="STAGE_STUDY_ONLY");
   using var d=JsonDocument.Parse(content);
   var data=d.RootElement;Unique(data);
   var sheets=new HashSet<string>();
   foreach(var s in data.GetProperty("sheets").EnumerateArray()){
    string name=Text(s);Require(name=="G"+(sheets.Count+1).ToString("D3")&&sheets.Add(name));
   }
   Require(sheets.Count>0);
   var ids=new HashSet<string>();var seen=new HashSet<string>();
   var layers=data.GetProperty("layers");bool geometry=false;
   foreach(var group in data.GetProperty("groups").EnumerateArray()){
    Require(ids.Add(Text(group.GetProperty("id"))));
    string dest=Text(group.GetProperty("space"));
    bool model=dest=="model";Require(model||sheets.Contains(dest));
    var commands=group.GetProperty("entities");
    Require(commands.GetArrayLength()>0&&commands.GetArrayLength()<=5000);
    foreach(var e in commands.EnumerateArray()){
     string cmd=Text(e[0]),layer=Text(e[1]);
     Require(layers.TryGetProperty(layer,out _));
     switch(cmd){
      case "line": Require(model&&e.GetArrayLength()==4&&!Point(e[2]).SequenceEqual(Point(e[3])));geometry=true;break;
      case "hatch": Require(e.GetArrayLength()==5); var box=Point(e[2],4);Require(model&&box[2]>box[0]&&box[3]>box[1]&&Number(e[3])>0);Number(e[4]);break;
      case "viewport": Require(e.GetArrayLength()==6); Require(!model&&layer=="NONPLOT"&&seen.Add(dest)&&Number(e[5])>0);
       Point(e[2]);Require(Point(e[3]).All(n=>n>0));Point(e[4]);break;
      case "dim": Require(e.GetArrayLength()==8);Require(!model&&Number(e[6])>0&&Number(e[7])>0);Point(e[2]);Point(e[3]);Point(e[4]);e[5].GetBoolean();break;
      case "text": Require(e.GetArrayLength()==7);Require(!model&&Text(e[2]).Contains("STUDY ONLY")&&Number(e[4])>0&&Text(e[6])=="L");Point(e[3]);e[5].GetBoolean();break;
      default:throw new InvalidOperationException("Unsupported G08 operation");
     }
    }
   }
   Require(geometry&&seen.SetEquals(sheets));
   if(op=="STAGE_STUDY_ONLY"){
    Require(stage!=null&&approvedStagePin==pin+":"+hash);
    (stage??throw new InvalidOperationException("Missing callback"))(pin,content.ToArray());
   }
   return JsonSerializer.SerializeToUtf8Bytes(new {schema=Protocol,operation=op,request=pin,
    payload_sha256=hash,execute=false,status=op=="VALIDATE_ONLY"?"VALIDATED":"STAGED"});
  }
 }
}
