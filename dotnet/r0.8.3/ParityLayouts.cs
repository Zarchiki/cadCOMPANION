using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
public static class ParityLayouts {
 static void Need(bool b,string e){if(!b)throw new InvalidOperationException(e);}
 static string Name(JsonElement o,string k){string s=o.GetProperty(k).GetString()??"";Need(s.Length>0&&s.Length<=70&&!s.Any(char.IsControl)&&s!="Model","INVALID_PAPER_LAYOUT_NAME");return s;}
 static double Val(JsonElement o,string k,double lo,double hi){var d=o.GetProperty(k).GetDouble();Need(double.IsFinite(d)&&d>=lo&&d<=hi,"INVALID_VIEWPORT_"+k);return d;}
 public static bool IsLayout(string op)=>op=="layout_clone"||op=="layout_rename"||op=="viewport_scale";
 internal static IEnumerable<(string Key,ObjectId Value)> Entries(DBDictionary dict) {
   var en=(System.Collections.IDictionaryEnumerator)((System.Collections.IEnumerable)dict).GetEnumerator();
   using var ownedEnumerator=en as IDisposable;
#if ISOLATED && !GUI_TEST
   RevisionQueueR06B.ObserveWrapper(en);
#endif
   while(en.MoveNext()){
     var entry=en.Entry;
     if(entry.Key is not string key || entry.Value is not ObjectId value)throw new InvalidOperationException("INVALID_LAYOUT_DICTIONARY_ENTRY");
     yield return (key,value);
   }
 }
 public static object Inspect(Database db,Transaction t){
   var dict=(DBDictionary)t.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
   return Entries(dict).OrderBy(e=>e.Key,StringComparer.OrdinalIgnoreCase).Select(e=>{
     var a=(Layout)t.GetObject(e.Value,OpenMode.ForRead);
     using var ids=a.GetViewports();
#if ISOLATED && !GUI_TEST
     RevisionQueueR06B.ObserveWrapper(ids);
#endif
     var vp=ids.Cast<ObjectId>().Select(i=>(Viewport)t.GetObject(i,OpenMode.ForRead)).Where(v=>v.Number!=1);
     return new{layout=e.Key, a.ModelType, a.TabOrder, a.PlotConfigurationName, a.CanonicalMediaName, a.CurrentStyleSheet, paper_units=a.PlotPaperUnits.ToString(), viewports=vp.Select(v=>new{handle=v.Handle.ToString(),scale=Math.Round(v.CustomScale,10),v.Locked}).OrderBy(v=>v.handle).ToArray()};
   }).ToArray();
 }
 public static void Apply(Database db,JsonElement o){
   var op=o.GetProperty("op").GetString();
   var name=Name(o,"layout");
   if(op=="layout_clone"||op=="layout_rename"){
     var to=Name(o,"new_layout");
     using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
       var d=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
       Need(d.Contains(name)&&!d.Contains(to),"LAYOUT_SOURCE_MISSING_OR_DESTINATION_EXISTS");
     }
     var old=HostApplicationServices.WorkingDatabase;
     try {
       HostApplicationServices.WorkingDatabase=db;
       if(op=="layout_clone") LayoutManager.Current.CopyLayout(name,to);
       else LayoutManager.Current.RenameLayout(name,to);
     }finally{HostApplicationServices.WorkingDatabase=old;}
   }else if(op=="viewport_scale"){
     var h=o.GetProperty("handle").GetString()??"";
     Need(System.Text.RegularExpressions.Regex.IsMatch(h,"^[A-Fa-f0-9]{1,15}$"),"INVALID_HANDLE");
     using var t=db.TransactionManager.StartTransaction();
     var d=(DBDictionary)t.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
     Need(d.Contains(name),"LAYOUT_MISSING");
     var l=(Layout)t.GetObject(d.GetAt(name),OpenMode.ForRead);Need(!l.ModelType,"PAPER_LAYOUT_REQUIRED");
     var id=db.GetObjectId(false,new Handle(Convert.ToInt64(h,16)),0);
     var v=t.GetObject(id,OpenMode.ForWrite) as Viewport;
     Need(v!=null&&v.OwnerId==l.BlockTableRecordId&&v.Number!=1,"NAMED_LAYOUT_VIEWPORT_REQUIRED");
     var denom=Val(o,"denom",1,10000); // Reject invalid input before touching the viewport.
     var viewport=v!;
     var wasLocked=viewport.Locked;
     try{
       if(wasLocked)viewport.Locked=false;
       viewport.CustomScale=1.0/denom;
     }finally{
       if(viewport.Locked!=wasLocked)viewport.Locked=wasLocked;
     }
     t.Commit();
   }else throw new InvalidOperationException("UNSUPPORTED_LAYOUT_OPERATION");
 }
}
