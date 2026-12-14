
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices.Core;
public class NativeLibrarySymbol {
 static void Need(bool v,string message){if(!v)throw new InvalidDataException(message);}
 static string S(JsonElement q,string key)=>q.GetProperty(key).GetString();
 static double D(JsonElement q,string key)=>q.GetProperty(key).GetDouble();
 static BlockTableRecord Table(Database db,Transaction t,ObjectId id)=> (BlockTableRecord)t.GetObject(id,OpenMode.ForRead);
 static string Name(BlockReference b,Transaction t)=>Table(b.Database,t,b.DynamicBlockTableRecord).Name;
 static Dictionary<string,DynamicBlockReferenceProperty> Dyn(BlockReference b)=>b.DynamicBlockReferencePropertyCollection.Cast<DynamicBlockReferenceProperty>().Where(p=>!p.ReadOnly).ToDictionary(p=>p.PropertyName);
 static void Set(BlockReference b,string k,double n){
  var p=Dyn(b)[k];if(Math.Abs(Convert.ToDouble(p.Value)-n)>1e-9)p.Value=Convert.ChangeType(n,p.Value.GetType());
 }
 static object Check(BlockReference b, Database db, Transaction t, JsonElement q) {
  string kind=S(q,"kind"), expected=kind=="section"?"SectionSYM":"ElevationSYM";
  Need(b.IsDynamicBlock&&Name(b,t)==expected,"Native dynamic definition mismatch");
  Need(b.Position.DistanceTo(new Point3d(D(q,"x"),D(q,"y"),0))<1e-6&&b.Layer==S(q,"layer"),"Position/layer readback mismatch");
  Need(Math.Abs(b.Rotation-D(q,"rotation"))<1e-8&&Math.Abs(b.ScaleFactors.X-D(q,"scale"))<1e-8,"Rotation/scale readback mismatch");
  SectionHorizontalDivider.Confirm(b);
  var labels=SectionLabelAnchors.Apply(b,db,t,false);
  var attrs=b.AttributeCollection.Cast<ObjectId>().Select(x=>(AttributeReference)t.GetObject(x,OpenMode.ForRead)).ToDictionary(a=>a.Tag,a=>a.TextString);
  Need(attrs["SEC"]==S(q,"id")&&attrs["DWG"]==S(q,"sheet"),"Labels changed");
  var dyn=Dyn(b);
  Need(Math.Abs(Convert.ToDouble(dyn["Angle1"].Value)-D(q,"anchor_angle"))<1e-8&&Convert.ToInt32(dyn["Flip state1"].Value)==q.GetProperty("flip").GetInt32(),"Dynamic properties changed");
  var parts=new DBObjectCollection();
  b.Explode(parts);
  try {
   var (c,r)=SectionLabelAnchors.Bubble(b);
   var a=parts.Cast<DBObject>().OfType<Polyline>().Where(p=>p.Visible&&p.Closed&&p.NumberOfVertices==5).Select(p=>Enumerable.Range(0,5).Select(p.GetPoint3dAt).ToArray()).Where(p=>p.Any(z=>z.DistanceTo(c)<2*r)).GroupBy(p=>string.Join(";",p.Select(z=>$"{z.X:F6},{z.Y:F6}"))).Select(g=>g.First()).Single();
   var v=a[1]-(a[0]+(a[2]-a[0])*.5);
   Need(v.Length>1e-6,"Arrow geometry is ambiguous");
   string look=Math.Abs(v.X)>Math.Abs(v.Y)?(v.X>0?"E":"W"):(v.Y>0?"N":"S");
   Need(look==S(q,"look"),"Native arrow does not point to intended view");
   double? length=null;
   if(kind=="section"){
    var endpoints=parts.Cast<DBObject>().OfType<Polyline>().Where(p=>p.Visible&&!p.Closed&&p.NumberOfVertices==2).Select(p=>new[]{p.GetPoint3dAt(0),p.GetPoint3dAt(1)}).Single(p=>p.Any(z=>z.DistanceTo(b.Position)<1e-5));
    length=endpoints[0].DistanceTo(endpoints[1]);
    Need(Math.Abs(length.Value-D(q,"length"))<1e-5,"Native cut length mismatch; measured "+length+" expected "+D(q,"length"));
   }
   return new {handle=b.Handle.ToString(),effective_name=expected,look,layer=b.Layer,position=b.Position.ToArray(),labels,attrs,cut_length=length};
  }finally{foreach(DBObject x in parts)x.Dispose();}
 }
 [CommandMethod("CCLIBRARYSYMBOL")] public static void Create()=>Run(false);
 [CommandMethod("CCLIBRARYSYMBOLVERIFY")] public static void Verify()=>Run(true);
 static void Run(bool verify) {
  var doc=Application.DocumentManager.MdiActiveDocument;
  var dir=Path.GetDirectoryName(doc.Name);
  var receipt=Path.Combine(dir,verify?"verify.json":"write.json");
  try {
   Need(Path.GetFileName(dir).StartsWith(".cc-symbol-")&&Path.GetFileName(doc.Name)==(verify?"result.dwg":"source.dwg"),"Isolated run required");
   using var job=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,"job.json")));
   var items=job.RootElement.GetProperty("items").EnumerateArray().ToArray();
   var db=doc.Database;
   Need(db.Insunits==UnitsValue.Millimeters,"Millimetre DWG required");
   var results=new List<object>();
   var groups=new List<object>();
   var placed=new List<BlockReference>();
   var assemblies=job.RootElement.GetProperty("assemblies").EnumerateArray().ToArray();
   void ProcessGroups(Transaction tx) {
    var dict=(DBDictionary)tx.GetObject(db.GroupDictionaryId,verify?OpenMode.ForRead:OpenMode.ForWrite);
    foreach(var g in assemblies){
     var indexes=g.GetProperty("indexes").EnumerateArray().Select(i=>i.GetInt32()).ToArray();
     Need(indexes.Length==4&&indexes.Distinct().Count()==4,"Four-way group membership");
     var center=g.GetProperty("center").EnumerateArray().Select(i=>i.GetDouble()).ToArray();
     var step=D(g,"spacing");
     var positions=new[]{new Point3d(center[0],center[1]+step,0),new Point3d(center[0]+step,center[1],0),
                         new Point3d(center[0],center[1]-step,0),new Point3d(center[0]-step,center[1],0)};
     var members=indexes.Select(i=>placed[i]).ToArray();
     for(int j=0;j<4;j++){
      Need(Name(members[j],tx)=="ElevationSYM"&&S(items[indexes[j]],"look")=="NESW"[j].ToString(),"Four-way must use original ElevationSYM and cardinal directions");
      Need(SectionLabelAnchors.Bubble(members[j]).center.DistanceTo(positions[j])<1e-5,"Four-way bubble centre mismatch");
     }
     var key="CC_EL4_"+members[0].Handle.ToString();
     var memberIds=members.Select(b=>b.ObjectId).ToArray();
     if(verify){
      Need(dict.Contains(key),"Four-way group missing after reopen");
      var group=(Group)tx.GetObject(dict.GetAt(key),OpenMode.ForRead);
      Need(group.Selectable&&group.GetAllEntityIds().SequenceEqual(memberIds),"Four-way group readback mismatch");
     }else{
      Need(!dict.Contains(key),"Four-way group name collision");
      var group=new Group("Studio four-way elevation / four native ElevationSYM inserts",true);
      dict.SetAt(key,group);tx.AddNewlyCreatedDBObject(group,true);
      group.Append(new ObjectIdCollection(memberIds));
     }
     groups.Add(new {kind="interior_elevation_4way",group=key,center,spacing=step,handles=members.Select(b=>b.Handle.ToString()).ToArray()});
    }
   }
   using var t=db.TransactionManager.StartTransaction();
   var bt=(BlockTable)t.GetObject(db.BlockTableId,OpenMode.ForRead);
   var model=(BlockTableRecord)t.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),verify?OpenMode.ForRead:OpenMode.ForWrite);
   if(verify) {
    using var w=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,"write.json")));
    var prior=w.RootElement.GetProperty("symbols").EnumerateArray().ToArray();
    Need(prior.Length==items.Length,"Write record count mismatch");
    for(int i=0;i<items.Length;i++){
     var o=db.GetObjectId(false,new Handle(Convert.ToInt64(S(prior[i],"handle"),16)),0);
     var b=(BlockReference)t.GetObject(o,OpenMode.ForRead);
     Need(b.OwnerId==model.ObjectId,"Marker is not ModelSpace");
     results.Add(Check(b,db,t,items[i]));placed.Add(b);
    }
    ProcessGroups(t);
   }else{
    var layers=(LayerTable)t.GetObject(db.LayerTableId,OpenMode.ForRead);
    foreach(var q in items){
     var ln=S(q,"layer");
     Need(layers.Has(ln),"Approved target layer does not exist: "+ln);
     var l=(LayerTableRecord)t.GetObject(layers[ln],OpenMode.ForRead);
     Need(!l.IsLocked&&!l.IsFrozen&&!l.IsOff&&!l.IsDependent&&l.IsPlottable,"Layer not writable/plottable");
    }
    var defs=new Dictionary<string,ObjectId>();
    foreach(var key in items.Select(q=>S(q,"kind")).Distinct()){
     string n=key=="section"?"SectionSYM":"ElevationSYM";
     Need(!bt.Has(n),"Shared/same-name definition exists: "+n+"; do not overwrite");
     using var donor=new Database(false,true);
     donor.ReadDwgFile(Path.Combine(dir,n+".dwg"),FileOpenMode.OpenForReadAndAllShare,false,null);donor.CloseInput(true);
     using var dt=donor.TransactionManager.StartTransaction();
     var tb=(BlockTable)dt.GetObject(donor.BlockTableId,OpenMode.ForRead);
     if(!tb.Has(n)){
      defs[key]=db.Insert(n,donor,true);
      Need(!defs[key].IsNull,"WBLOCK model insert failed: "+n);
      continue;
     }
     var id=tb[n];
     var map=new IdMapping();
     donor.WblockCloneObjects(new ObjectIdCollection(new[]{id}),db.BlockTableId,map,DuplicateRecordCloning.Ignore,false);
     Need(map[id].IsCloned,"Clone did not produce the pinned definition");
     defs[key]=map[id].Value;
    }
    foreach(var q in items){
     string k=S(q,"kind"); var def=Table(db,t,defs[k]);
     double scale=D(q,"scale");
     var b=new BlockReference(new Point3d(D(q,"x"),D(q,"y"),0),defs[k]);
     b.SetDatabaseDefaults(db);b.Layer=S(q,"layer");b.ScaleFactors=new Scale3d(scale);
     model.AppendEntity(b);t.AddNewlyCreatedDBObject(b,true);
     b.Rotation=D(q,"rotation");
     foreach(ObjectId id in def) {
      if(t.GetObject(id,OpenMode.ForRead) is not AttributeDefinition ad||ad.Constant)continue;
      var ar=new AttributeReference();ar.SetAttributeFromBlock(ad,b.BlockTransform);
      b.AttributeCollection.AppendAttribute(ar);t.AddNewlyCreatedDBObject(ar,true);
     }
     Set(b,"Flip state1",q.GetProperty("flip").GetInt32());
     Set(b,"Angle1",D(q,"anchor_angle"));
     if(k=="section") {
      double Measure() {
       var exploded=new DBObjectCollection(); b.Explode(exploded);
       try {
        return exploded.Cast<DBObject>().OfType<Polyline>().Where(p=>p.Visible&&!p.Closed&&p.NumberOfVertices==2)
           .Where(p=>p.GetPoint3dAt(0).DistanceTo(b.Position)<1e-5||p.GetPoint3dAt(1).DistanceTo(b.Position)<1e-5)
           .Select(p=>p.GetPoint3dAt(0).DistanceTo(p.GetPoint3dAt(1))).Single();
       }finally{foreach(DBObject z in exploded)z.Dispose();}
      }
      var want=D(q,"length"); Set(b,"Distance1",want);
      for(int probe=0;probe<3;probe++){
       var got=Measure();
       if(Math.Abs(got-want)<1e-5)break;
       Need(got>1e-4,"Invalid native cut geometry");
       Set(b,"Distance1",Convert.ToDouble(Dyn(b)["Distance1"].Value)*want/got);
      }
     }
     foreach(ObjectId ai in b.AttributeCollection){
      var ar=(AttributeReference)t.GetObject(ai,OpenMode.ForWrite);
      ar.TextString=ar.Tag=="SEC"?S(q,"id"):S(q,"sheet");
     }
     try{SectionHorizontalDivider.Apply(b,t);}catch(InvalidDataException e){throw new InvalidDataException(k+" "+S(q,"look")+": "+e.Message);}
     SectionLabelAnchors.Apply(b,db,t,true);
     results.Add(Check(b,db,t,q));placed.Add(b);
    }
    ProcessGroups(t);
    t.Commit();db.SaveAs(Path.Combine(dir,"result.dwg"),DwgVersion.Current);
   }
   if(verify&&job.RootElement.TryGetProperty("plot",out var pl)&&pl.ValueKind!=JsonValueKind.Null) {
    Need(!bt.Cast<ObjectId>().Any(i=>Table(db,t,i).IsFromExternalReference),"Plot requires verification of relative Xrefs outside the staging copy");
    string layout=pl.GetString();
    Need(layout!="Model"&&PlotFactory.ProcessPlotState==ProcessPlotState.NotPlotting,"Paper-space plot required");
    LayoutManager.Current.CurrentLayout=layout;
    using var pi=new PlotInfo{Layout=LayoutManager.Current.GetLayoutId(layout)};
    using var val=new PlotInfoValidator{MediaMatchingPolicy=MatchingPolicy.MatchEnabled};val.Validate(pi);
    using var e=PlotFactory.CreatePublishEngine();using var page=new PlotPageInfo();
    e.BeginPlot(null,null);e.BeginDocument(pi,doc.Name,null,1,true,Path.Combine(dir,"symbol-review.pdf"));e.BeginPage(page,pi,true,null);
    e.BeginGenerateGraphics(null);e.EndGenerateGraphics(null);e.EndPage(null);e.EndDocument(null);e.EndPlot(null);
    Need(File.Exists(Path.Combine(dir,"symbol-review.pdf")),"Missing PDF");
   }
   File.WriteAllText(receipt,JsonSerializer.Serialize(new {status="PASS",symbols=results,groups}));
  }catch(System.Exception e){File.WriteAllText(receipt,JsonSerializer.Serialize(new {status="HOLD",reason=e.Message}));}
 }
}
