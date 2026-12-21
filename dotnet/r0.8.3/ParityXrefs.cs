using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
public static class ParityXrefs {
 static StringComparer CI=StringComparer.OrdinalIgnoreCase;
 static void Need(bool b,string e){if(!b)throw new InvalidOperationException(e);}
 static void Plain(string p){
   for(string? x=p;!string.IsNullOrEmpty(x);x=Path.GetDirectoryName(x))
     if(File.Exists(x)||Directory.Exists(x))Need((File.GetAttributes(x)&FileAttributes.ReparsePoint)==0,"XREF_REPARSE_PATH");
 }
 static string Hash(string p){using var s=File.Open(p,FileMode.Open,FileAccess.Read,FileShare.Read);return Convert.ToHexString(SHA256.HashData(s));}
 public static string[] Declared(Database db){
   using var t=db.TransactionManager.StartOpenCloseTransaction();
   var b=(BlockTable)t.GetObject(db.BlockTableId,OpenMode.ForRead);
   var records=b.Cast<ObjectId>().Select(x=>(BlockTableRecord)t.GetObject(x,OpenMode.ForRead)).ToArray();
  // A direct attachment can be flagged dependent after a native DXF/DWG round-trip.
  // Only a reference owned by this database's local definition/layout can establish that
  // direct edge. Never promote a nested record owned by an external definition.
  var localTargets=new HashSet<ObjectId>();
  foreach(var owner in records.Where(r=>!r.IsDependent&&!r.IsFromExternalReference&&!r.IsFromOverlayReference&&!r.Name.Contains('|')))
   foreach(ObjectId id in owner)
    if(id.ObjectClass.DxfName=="INSERT"&&t.GetObject(id,OpenMode.ForRead) is BlockReference br)
     localTargets.Add(br.BlockTableRecord);
  return records.Where(r=>(r.IsFromExternalReference||r.IsFromOverlayReference)&&
    (!r.IsDependent||(!r.Name.Contains('|')&&localTargets.Contains(r.ObjectId))))
    .Select(r=>r.PathName??"").OrderBy(x=>x,CI).ToArray();
 }
 static string Relative(string s){
   Need(!string.IsNullOrWhiteSpace(s)&&!Path.IsPathRooted(s)&&!s.Contains(':'),"XREF_LOCAL_RELATIVE_DWG_REQUIRED");
   var segments=s.Replace('/','\\').Split('\\',StringSplitOptions.RemoveEmptyEntries).Where(c=>c!=".").ToArray();
   Need(segments.Length>0&&segments.All(c=>c!=".."&&c.Trim()==c&&!c.EndsWith('.')),"XREF_PATH_ESCAPE_OR_ALIAS");
   var r=Path.Combine(segments);
   Need(Path.GetExtension(r).Equals(".dwg",StringComparison.OrdinalIgnoreCase),"XREF_DWG_EXTENSION_REQUIRED");
   return r;
 }
 public static Dictionary<string,string> Verify(Database snapshot,string sourceFolder,string outputFolder,string staging,JsonElement declared){
   var root=Path.GetFullPath(sourceFolder);var dst=Path.GetFullPath(outputFolder);Plain(root);Plain(dst);
   var expected=new Dictionary<string,string>(CI);
   if(declared.ValueKind==JsonValueKind.Object)
     foreach(var row in declared.EnumerateObject()){
       var key=Relative(row.Name);var val=row.Value.GetString()??"";
       Need(System.Text.RegularExpressions.Regex.IsMatch(val,"^[A-Fa-f0-9]{64}$")&&expected.TryAdd(key,val.ToUpperInvariant()),"INVALID_XREF_PIN");
     }
   else Need(declared.ValueKind==JsonValueKind.Undefined||declared.ValueKind==JsonValueKind.Null,"INVALID_XREF_MAP");
   Need(expected.Count<=40,"XREF_TOO_MANY");
   var found=new Dictionary<string,string>(CI);
   var stack=new HashSet<string>(CI);
   void Walk(Database db,string dir,int depth){
     Need(depth<=12,"XREF_CHAIN_TOO_DEEP");
     foreach(var name in Declared(db)){
       var child=Relative(name);
       var full=Path.GetFullPath(Path.Combine(dir,child));
       var key=Relative(Path.GetRelativePath(root,full));
       Need(expected.TryGetValue(key,out var pin),"XREF_NOT_PINNED:"+key);
       Need(!stack.Contains(key),"XREF_CYCLE:"+key);
       if(found.ContainsKey(key))continue;
       var outRef=Path.GetFullPath(Path.Combine(dst,key));Plain(full);Plain(outRef);
       Need(File.Exists(full)&&File.Exists(outRef),"XREF_MISSING_INPUT_OR_OUTPUT:"+key);
       Need(Hash(full)==pin&&Hash(outRef)==pin,"XREF_HASH_DRIFT:"+key);
       var copy=Path.Combine(staging,"xref_"+Guid.NewGuid().ToString("N")+".dwg");
       File.Copy(full,copy,false);Need(Hash(copy)==pin,"XREF_COPY_CHANGED:"+key);
       found[key]=pin!;
       stack.Add(key);
       using(var x=new Database(false,true)){x.ReadDwgFile(copy,FileOpenMode.OpenForReadAndAllShare,false,"");x.CloseInput(true);Walk(x,Path.GetDirectoryName(full)!,depth+1);}
       stack.Remove(key);
     }
   }
   Walk(snapshot,root,0);
   Need(found.Count==expected.Count,"XREF_PIN_DOES_NOT_MATCH_GRAPH");
   return found;
 }
 public static void CheckUnchanged(string sourceFolder,string outputFolder,Dictionary<string,string> expected){
   foreach(var row in expected){
     var a=Path.Combine(sourceFolder,row.Key);var b=Path.Combine(outputFolder,row.Key);Plain(a);Plain(b);
     Need(Hash(a)==row.Value&&Hash(b)==row.Value,"XREF_DRIFT_BEFORE_PUBLISH:"+row.Key);
   }
 }
}
