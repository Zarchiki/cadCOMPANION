using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
#if ISOLATED && !GUI_TEST
using Application=Autodesk.AutoCAD.ApplicationServices.Core.Application;
#endif
public sealed partial class RevisionQueueR06B : IExtensionApplication {
#if ISOLATED
  static readonly string Root=TestRoot();
#elif UPGRADE
  static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"cadCompanion","RevisionV082");
#else
  static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"cadCompanion","RevisionR06BMainContractDEV");
#endif
  static readonly string Inbox=Path.Combine(Root,"inbox"), Claims=Path.Combine(Root,"claimed"), Receipts=Path.Combine(Root,"receipts");
  static bool busy; static DateTime next;
#if !ISOLATED
  static bool started;
  public void Initialize(){ Start(); } public void Terminate(){ Stop(); }
  [CommandMethod("CCREV06BDEVSTART")] public static void Start(){
    if(started)return;
#if UPGRADE
    ConfirmExclusiveHost();
    Plain(Root);
#endif
    foreach(var d in new[]{Root,Inbox,Claims,Receipts})Directory.CreateDirectory(d);
    started=true; Application.Idle+=Idle; State("STARTED");
  }
  [CommandMethod("CCREV06BDEVSTOP")] public static void Stop(){
    if(!started)return; Application.Idle-=Idle; started=false; State("STOPPED");
  }
#if !UPGRADE
  static void State(string state)=>Write(Path.Combine(Root,"host.json"),new{state,pid=Environment.ProcessId,utc=DateTime.UtcNow},true);
#endif
#endif
  static void Write(string p,object b,bool overwrite=false){
    var t=p+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(t,JsonSerializer.Serialize(b));File.Move(t,p,overwrite);
  }
  static void Need(bool b,string why){if(!b)throw new InvalidOperationException(why);}
  static string Full(string raw){
    Need(Path.IsPathFullyQualified(raw)&&raw.Length>3&&char.IsLetter(raw[0])&&raw[1]==':',"LOCAL_ABSOLUTE_PATH_REQUIRED");
    var p=Path.GetFullPath(raw);
    Need(Path.GetExtension(p).Equals(".dwg",StringComparison.OrdinalIgnoreCase),"DWG_REQUIRED");return p;
  }
  static void Plain(string p){
    for(string? q=p;!string.IsNullOrEmpty(q);q=Path.GetDirectoryName(q))
      if(File.Exists(q)||Directory.Exists(q))Need((File.GetAttributes(q)&FileAttributes.ReparsePoint)==0,"REPARSE_PATH");
  }
  static string Hash(string p){using var f=File.Open(p,FileMode.Open,FileAccess.Read,FileShare.Read); return Convert.ToHexString(SHA256.HashData(f));}
  static bool Protected(string folder)=>folder.Split(Path.DirectorySeparatorChar).Any(x=>new[]{"Approved","Master","Issued"}.Contains(x,StringComparer.OrdinalIgnoreCase));
  static string[] Xrefs(Database db,Transaction t){
    var bt=(BlockTable)t.GetObject(db.BlockTableId,OpenMode.ForRead);
    return bt.Cast<ObjectId>().Select(id=>(BlockTableRecord)t.GetObject(id,OpenMode.ForRead)).Where(x=>x.IsFromExternalReference||x.IsFromOverlayReference).Select(x=>x.PathName??"").OrderBy(x=>x).ToArray();
  }
  static string RevPath(string input,string? customFolder){
    string folder=Path.GetDirectoryName(input)!;
    var name=Path.GetFileNameWithoutExtension(input);
    var m=Regex.Match(name,@"^(.*)_R(\d{1,4})$",RegexOptions.IgnoreCase);
    if(m.Success)name=m.Groups[1].Value;
    int n=m.Success?int.Parse(m.Groups[2].Value)+1:1;
    if(!string.IsNullOrWhiteSpace(customFolder)){
      Need(Path.IsPathFullyQualified(customFolder)&&customFolder.Length>3&&char.IsLetter(customFolder[0])&&customFolder[1]==':',"LOCAL_OUTPUT_FOLDER_REQUIRED");
      folder=Path.GetFullPath(customFolder);
    } else if(Protected(folder)) throw new InvalidOperationException("SELECT_EXISTING_NONPROTECTED_OUTPUT_FOLDER");
    Need(Directory.Exists(folder)&&!Protected(folder),"OUTPUT_FOLDER_MISSING_OR_PROTECTED");
    Plain(folder);
    for(;n<10000;n++){var p=Path.Combine(folder,name+"_R"+n.ToString("000")+".dwg"); if(!File.Exists(p))return p;}
    throw new InvalidOperationException("NO_FREE_REVISION");
  }
  static BlockTableRecord Model(Database db,Transaction t,OpenMode mode){
    var bt=(BlockTable)t.GetObject(db.BlockTableId,OpenMode.ForRead);
    return (BlockTableRecord)t.GetObject(bt[BlockTableRecord.ModelSpace],mode);
  }
  static string[] Layouts(Database db,Transaction t)=>ParityLayouts.Entries((DBDictionary)t.GetObject(db.LayoutDictionaryId,OpenMode.ForRead)).Select(x=>x.Key).OrderBy(x=>x).ToArray();
  static Point3d Pt(JsonElement v){var c=v.EnumerateArray().Select(n=>n.GetDouble()).ToArray();Need(c.Length==2&&c.All(n=>double.IsFinite(n)&&Math.Abs(n)<=1e8),"INVALID_POINT_MM");return new Point3d(c[0],c[1],0);}
  static double Val(JsonElement o,string k,double min,double max){double a=o.GetProperty(k).GetDouble();Need(double.IsFinite(a)&&a>=min&&a<=max,"INVALID_VALUE:"+k);return a;}
  static string LayerName(JsonElement o){var n=o.GetProperty("layer").GetString()??"";Need(Regex.IsMatch(n,@"^[A-Za-z0-9_ -]{1,80}$"),"INVALID_LAYER");return n;}
  static ObjectId WritableEntity(Database db,Transaction t,BlockTableRecord ms,JsonElement o,out Entity e){
    var h=o.GetProperty("handle").GetString()??"";Need(Regex.IsMatch(h,"^[A-Fa-f0-9]{1,15}$"),"INVALID_HANDLE");
    var id=db.GetObjectId(false,new Handle(Convert.ToInt64(h,16)),0);
    e=(Entity)t.GetObject(id,OpenMode.ForWrite);Need(e.OwnerId==ms.ObjectId&&!e.IsErased,"MODELSPACE_ENTITY_REQUIRED");
    return id;
  }
  static double R(double x)=>Math.Round(x,7);
  static double[] P(Point3d p)=>new[]{R(p.X),R(p.Y),R(p.Z)};
  static double[] V(Vector3d p)=>new[]{R(p.X),R(p.Y),R(p.Z)};
  static string Stamp(Entity e){
    object shape=e switch {
      Line l=>new{start=P(l.StartPoint),end=P(l.EndPoint)},
      Circle c=>new{center=P(c.Center),radius=R(c.Radius),normal=V(c.Normal)},
      Arc a=>new{center=P(a.Center),radius=R(a.Radius),start=R(a.StartAngle),end=R(a.EndAngle),normal=V(a.Normal)},
      Polyline pl=>new{closed=pl.Closed,pts=Enumerable.Range(0,pl.NumberOfVertices).Select(i=>new{p=P(pl.GetPoint3dAt(i)),bulge=R(pl.GetBulgeAt(i)),sw=R(pl.GetStartWidthAt(i)),ew=R(pl.GetEndWidthAt(i))}).ToArray()},
      RotatedDimension dm=>new{a=P(dm.XLine1Point),b=P(dm.XLine2Point),d=P(dm.DimLinePoint),rot=R(dm.Rotation),m=R(dm.Measurement),txt=R(dm.Dimtxt),tick=R(dm.Dimtsz),dec=dm.Dimdec},
      Hatch h=>new{pattern=h.PatternName,scale=R(h.PatternScale),angle=R(h.PatternAngle),n=h.NumberOfLoops,area=R(h.Area),assoc=h.Associative},
      MLeader ml=>new{text=ml.MText.Contents,location=P(ml.TextLocation),arrow=R(ml.ArrowSize),height=R(ml.TextHeight),landing=R(ml.DoglegLength)},
      DBText tx=>new{pos=P(tx.Position),height=R(tx.Height),rotation=R(tx.Rotation),text=tx.TextString},
      _=>throw new InvalidOperationException("UNSUPPORTED_READBACK_ENTITY")
    };
    return JsonSerializer.Serialize(new{kind=e.GetType().Name,e.Layer,shape});
  }
  static string StampAny(Database db,Transaction t,Entity e)=>R04NativeParity.TryStamp(db,t,e,out var result)?result!:Stamp(e);
  static void ApplyBatch(Database db,JsonElement[] ops,out int delta,out string[] created,
    out System.Collections.Generic.Dictionary<string,string> stamps,out string[] erased,out string[] createdLayers,out System.Collections.Generic.Dictionary<string,string> definitions,out object[] inspections){
    var added=new System.Collections.Generic.List<ObjectId>(); var touched=new System.Collections.Generic.HashSet<ObjectId>(); var removed=new System.Collections.Generic.HashSet<string>(); var layersAdded=new System.Collections.Generic.HashSet<string>(); var defs=new System.Collections.Generic.HashSet<string>(); var infos=new System.Collections.Generic.List<object>(); delta=0;
    using var t=db.TransactionManager.StartTransaction(); var ms=Model(db,t,OpenMode.ForWrite);
    var layers=(LayerTable)t.GetObject(db.LayerTableId,OpenMode.ForRead);
    var marks=new System.Collections.Generic.Dictionary<string,ObjectId>(StringComparer.Ordinal);
    ObjectId Loop(JsonElement h){
      var v=h.GetString()??""; ObjectId id;
      if(v.StartsWith("$HANDLE:",StringComparison.Ordinal)){
        Need(marks.TryGetValue(v.Substring(8),out id),"UNKNOWN_BOUNDARY_MARK");
      } else {
        Need(Regex.IsMatch(v,"^[A-Fa-f0-9]{1,15}$"),"INVALID_BOUNDARY_HANDLE");
        id=db.GetObjectId(false,new Handle(Convert.ToInt64(v,16)),0);
      }
      var e=(Entity)t.GetObject(id,OpenMode.ForRead);
      Need(e.OwnerId==ms.ObjectId && (e is Circle || e is Polyline pl && pl.Closed && pl.NumberOfVertices>=3),"CLOSED_MODEL_BOUNDARY_REQUIRED");
      return id;
    }
    LayerTableRecord GetOrCreateLayer(string n,short? aci=null,bool preserve=true){
      if(layers.Has(n)){
        var r=(LayerTableRecord)t.GetObject(layers[n],OpenMode.ForRead);
        if(!preserve && aci.HasValue){if(!r.IsWriteEnabled)r.UpgradeOpen();r.Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,aci.Value);}
        return r;
      }
      if(!layers.IsWriteEnabled)layers.UpgradeOpen();
      var rec=new LayerTableRecord{Name=n};if(aci.HasValue)rec.Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,aci.Value);
      layers.Add(rec);t.AddNewlyCreatedDBObject(rec,true);layersAdded.Add(n);return rec;
    }
    foreach(var o in ops){
      string k=o.GetProperty("op").GetString()??"";
      if(R04NativeParity.Supports(k)){
        var effect=R04NativeParity.Apply(db,t,ms,k,o);added.AddRange(effect.AddedModel);
        touched.UnionWith(effect.TouchedModel);defs.UnionWith(effect.ChangedDefinitions);
        if(effect.Inspection!=null)infos.Add(effect.Inspection);delta+=effect.ModelDelta;continue;
      }
      Entity? en=null;
      var pi=Point3d.Origin;double a;
      switch(k){
        case "line": en=new Line(Pt(o.GetProperty("a")),Pt(o.GetProperty("b")));break;
        case "circle": en=new Circle(Pt(o.GetProperty("center")),Vector3d.ZAxis,Val(o,"radius",.001,1e7));break;
        case "arc": en=new Arc(Pt(o.GetProperty("center")),Val(o,"radius",.001,1e7),Val(o,"start_deg",-360,360)*Math.PI/180,Val(o,"end_deg",-360,360)*Math.PI/180);break;
        case "polyline":
          var pts=o.GetProperty("vertices").EnumerateArray().Select(Pt).ToArray();Need(pts.Length>=2&&pts.Length<=1000,"INVALID_VERTEX_COUNT");
          var pl=new Polyline(pts.Length);for(int i=0;i<pts.Length;i++)pl.AddVertexAt(i,new Point2d(pts[i].X,pts[i].Y),0,0,0);
          pl.Closed=o.TryGetProperty("closed",out var close)&&close.GetBoolean();Need(!pl.Closed||pts.Length>=3,"CLOSED_NEEDS_THREE_VERTICES");
          en=pl;break;
        case "text":
          var tx=o.GetProperty("text").GetString()??"";Need(tx.Length>=1&&tx.Length<=200&&!tx.Any(char.IsControl),"INVALID_TEXT");
          en=new DBText{Position=Pt(o.GetProperty("at")),Height=Val(o,"height",.001,1e6),TextString=tx};break;
        case "main_dim":
          var pa=Pt(o.GetProperty("a"));var pb=Pt(o.GetProperty("b"));var dp=Pt(o.GetProperty("at"));
          var kind=o.GetProperty("orientation").GetString();
          Need(pa.DistanceTo(pb)>0.0001 && (kind=="aligned" || kind=="horizontal" || kind=="vertical"),"INVALID_DIMENSION");
          Dimension dm=kind=="aligned"?new AlignedDimension(pa,pb,dp,"",db.Dimstyle):
            new RotatedDimension(kind=="vertical"?Math.PI/2:0,pa,pb,dp,"",db.Dimstyle);
          dm.SetDatabaseDefaults(db);
          var th=Val(o,"text_height",.001,1e6);dm.Dimtxt=th;dm.Dimasz=th*.75;dm.Dimtsz=th*.375;
          dm.Dimexo=th*.6;dm.Dimexe=th*.5;dm.Dimgap=th*.35;dm.Dimdec=(short)Val(o,"precision",0,8);dm.Dimlunit=2;
          if(o.GetProperty("model_mm").GetBoolean()){dm.Dimscale=1;dm.Dimlfac=1;}
          var dl=GetOrCreateLayer(LayerName(o));Need(!dl.IsLocked,"LAYER_LOCKED");dm.Layer=dl.Name;
          var di=ms.AppendEntity(dm);t.AddNewlyCreatedDBObject(dm,true);
          added.Add(di);delta++;break;
        case "hatch_closed":
          var pattern=o.GetProperty("pattern_name").GetString()??"";
          Need(Regex.IsMatch(pattern,@"^[A-Za-z0-9_-]{1,32}$"),"INVALID_HATCH_PATTERN");
          var outer=Loop(o.GetProperty("outer_handle"));
          var holes=o.GetProperty("inner_handles").EnumerateArray().Select(Loop).ToArray();
          Need(holes.Length<=25 && !holes.Contains(outer) && holes.Distinct().Count()==holes.Length,"INVALID_HATCH_LOOPS");
          var hatch=new Hatch();hatch.SetDatabaseDefaults(db);
          var hl=GetOrCreateLayer(LayerName(o));Need(!hl.IsLocked,"LAYER_LOCKED");hatch.Layer=hl.Name;
          var hi=ms.AppendEntity(hatch);t.AddNewlyCreatedDBObject(hatch,true);
          hatch.SetHatchPattern(HatchPatternType.PreDefined,pattern);hatch.Associative=true;
          if(!pattern.Equals("SOLID",StringComparison.OrdinalIgnoreCase)){
            hatch.PatternScale=Val(o,"pattern_scale",.001,1e5);hatch.PatternAngle=Val(o,"pattern_angle_deg",-360,360)*Math.PI/180;
          }
          hatch.AppendLoop(HatchLoopTypes.External,new ObjectIdCollection(new[]{outer}));
          foreach(var hole in holes)hatch.AppendLoop(HatchLoopTypes.Default,new ObjectIdCollection(new[]{hole}));
          hatch.EvaluateHatch(true);Need(hatch.Area>0,"EMPTY_HATCH");
          added.Add(hi);delta++;break;
        case "mleader":
          var tip=Pt(o.GetProperty("tip"));var elbow=Pt(o.GetProperty("elbow"));var note=Pt(o.GetProperty("note"));
          var words=o.GetProperty("text").GetString()??"";
          Need(words.Length>=1&&words.Length<=1500&&!words.Any(c=>char.IsControl(c)&&c!='\n')&&!words.Contains("%<")&&!words.Contains('\\'),"INVALID_LEADER_TEXT");
          var ht=Val(o,"text_height",.001,1e6);
          var ml=new MLeader();ml.SetDatabaseDefaults(db);
          ml.ContentType=ContentType.MTextContent;
          using(var mt=new MText()){mt.SetDatabaseDefaults(db);mt.Contents=words.Replace("\n","\\P");mt.TextHeight=ht;mt.LineSpacingFactor=1.22;mt.BackgroundFill=true;ml.MText=mt;}
          ml.TextHeight=ht;ml.ArrowSize=Val(o,"arrow_size",.001,1e6);
          ml.EnableDogleg=true;ml.DoglegLength=Val(o,"landing_length",.001,1e6);ml.LandingGap=ht*.4;
          var side=note.X>=elbow.X?Vector3d.XAxis:-Vector3d.XAxis;
          var leg=ml.AddLeader();var lead=ml.AddLeaderLine(leg);
          ml.AddFirstVertex(lead,tip);ml.AddLastVertex(lead,elbow);ml.SetDogleg(leg,side);ml.TextLocation=note;
          var mlLayer=GetOrCreateLayer(LayerName(o));Need(!mlLayer.IsLocked,"LAYER_LOCKED");ml.Layer=mlLayer.Name;
          added.Add(ms.AppendEntity(ml));t.AddNewlyCreatedDBObject(ml,true);delta++;break;
        case "add_layer":
          short? aci=o.TryGetProperty("color_index",out var cindex)?(short)Val(o,"color_index",1,255):null;
          GetOrCreateLayer(LayerName(o),aci,!o.TryGetProperty("preserve_existing",out var preserve)||preserve.GetBoolean());break;
        case "move":
        case "copy":
        case "rotate":
        case "scale":
        case "mirror":
        case "erase":
        case "set_layer":
          var oldId=WritableEntity(db,t,ms,o,out Entity old); touched.Add(oldId);
          Need(old is Line||old is Circle||old is Arc||old is Polyline||old is DBText,"UNSUPPORTED_EXISTING_ENTITY_TYPE");
          if(k=="erase"){removed.Add(old.Handle.ToString());old.Erase();delta--;break;}
          if(k=="set_layer"){string l2=LayerName(o);Need(layers.Has(l2),"UNKNOWN_LAYER");old.Layer=l2;break;}
          if(k=="move"||k=="copy"){
            pi=Pt(o.GetProperty("offset"));
            var mat=Matrix3d.Displacement(pi-Point3d.Origin);
            if(k=="copy"){en=(Entity)old.Clone();en.TransformBy(mat);}else old.TransformBy(mat);
          }else if(k=="rotate"){
            pi=Pt(o.GetProperty("base"));a=Val(o,"degrees",-36000,36000);old.TransformBy(Matrix3d.Rotation(a*Math.PI/180,Vector3d.ZAxis,pi));
          }else if(k=="scale"){
            pi=Pt(o.GetProperty("base"));old.TransformBy(Matrix3d.Scaling(Val(o,"factor",.0001,10000),pi));
          }else{
            var m1=Pt(o.GetProperty("a"));var m2=Pt(o.GetProperty("b"));Need(m1.DistanceTo(m2)>.000001,"INVALID_MIRROR_AXIS");
            old.TransformBy(Matrix3d.Mirroring(new Line3d(m1,m2)));
          }
          break;
        default:throw new InvalidOperationException("UNSUPPORTED_OPERATION:"+k);
      }
      if(en!=null){
        if(k!="copy"){en.SetDatabaseDefaults(db);var l=o.TryGetProperty("layer",out _)?LayerName(o):"0";var lr=GetOrCreateLayer(l);Need(!lr.IsLocked,"LAYER_LOCKED");en.Layer=lr.Name;}
#if UPGRADE
        if(k=="polyline" && o.TryGetProperty("color_index",out var color)){
          var index=color.GetInt16();Need(index>=1 && index<=255,"INVALID_POLYLINE_COLOR");en.ColorIndex=index;
        }
#endif
        var eid=ms.AppendEntity(en);added.Add(eid);t.AddNewlyCreatedDBObject(en,true);delta++;
        if(o.TryGetProperty("bind_handle_as",out var mb)){
          var mark=mb.GetString()??"";Need(Regex.IsMatch(mark,@"^[A-Za-z0-9_-]{1,80}$")&&marks.TryAdd(mark,eid),"INVALID_OR_DUPLICATE_MARK");
        }
      }
    }
    created=added.Where(x=>!x.IsErased).Select(x=>x.Handle.ToString()).ToArray();
    stamps=added.Concat(touched).Distinct().Where(x=>!x.IsErased).ToDictionary(x=>x.Handle.ToString(),x=>StampAny(db,t,(Entity)t.GetObject(x,OpenMode.ForRead)),StringComparer.OrdinalIgnoreCase);
    erased=removed.ToArray();createdLayers=layersAdded.ToArray();definitions=defs.ToDictionary(x=>x,x=>R04NativeParity.StampDefinition(db,t,x));inspections=infos.ToArray();t.Commit();
  }
  static void CleanupJob(string? stage,string? pending){
    try{
      if(pending!=null){Plain(pending);File.Delete(pending);}
    }catch(System.Exception ex){System.Diagnostics.Trace.WriteLine(ex);}
    if(stage==null)return;
    try{
      Plain(stage);
      foreach(var f in Directory.EnumerateFiles(stage)){
        if(!Regex.IsMatch(Path.GetFileName(f),@"\A(bound-input|xref_[a-f0-9]{32})\.dwg\z"))continue;
        Plain(f);File.Delete(f);
      }
      Directory.Delete(stage,false);
    }catch(System.Exception ex){System.Diagnostics.Trace.WriteLine(ex);}
  }
  static void Idle(object? sender,EventArgs args){
    if(busy||DateTime.UtcNow<next)return;
    next=DateTime.UtcNow.AddSeconds(2);busy=true;
    try {
#if UPGRADE
      if(pendingPlot is PendingPlot pendingJob){
        if(DateTime.UtcNow<pendingJob.Deadline){State("PLOT_PENDING");return;}
        pendingPlot=null;
        Write(Path.Combine(Receipts,pendingJob.Id+".json"),new{status="HOLD",id=pendingJob.Id,reason="PLOT_DISPATCH_TIMEOUT"});
        return;
      }
      if(!Ready())return;
#else
      State("IDLE");
#endif
      var p=Directory.EnumerateFiles(Inbox,"*.json").OrderBy(x=>x).FirstOrDefault();if(p==null)return;
#if UPGRADE
      using(var preview=JsonDocument.Parse(File.ReadAllBytes(p))){
        if(!preview.RootElement.TryGetProperty("session",out var session)||session.GetString()!=Session)return;
      }
#endif
      string id=Path.GetFileNameWithoutExtension(p);if(!Regex.IsMatch(id,@"^[a-zA-Z0-9_-]{8,64}$"))return;
      var done=Path.Combine(Receipts,id+".json"); var claim=Path.Combine(Claims,id+".json");
      string? boundSource=null,boundPin=null,ownedStage=null,pending=null,published=null;
      try{if(!RevisionPublication.Claim(Root,id,p,claim,done))return;}catch(IOException){return;}
      try{
        FileInfo fi=new(claim);Need(fi.Length<64000,"REQUEST_TOO_LARGE");
        var requestBytes=File.ReadAllBytes(claim);
        var requestHash=Convert.ToHexString(SHA256.HashData(requestBytes));
        using var job=JsonDocument.Parse(requestBytes);
        var j=job.RootElement;var op=j.GetProperty("operation").GetString();
#if UPGRADE
        if(op==CadCompanion.DotNet.G08QueueValidation.Operation){
          try {
            var validation=CadCompanion.DotNet.G08QueueValidation.Receive(j,id,Environment.ProcessId,Session,HostHash,requestHash,DateTimeOffset.UtcNow);
            Write(done,validation);
          } catch (System.Exception ex) when (ex is InvalidOperationException or FormatException) {
            Write(done,new{status="HOLD",id,operation=op,reason=ex.Message,pid=Environment.ProcessId,session=Session,host_sha256=HostHash,claim_sha256=requestHash,write_performed=false,cad_dispatch=false});
          }
          return;
        }
#endif
        Need(op=="edit_batch"||op=="inspect_copy"||op=="plot_staged_a3","UNSUPPORTED_OPERATION");
        Need(j.GetProperty("host_pid").GetInt32()==Environment.ProcessId,"HOST_MISMATCH");
#if UPGRADE
        Need(j.GetProperty("session").GetString()==Session,"SESSION_CHANGED");
        Need(j.GetProperty("expires").GetDateTimeOffset()>DateTimeOffset.UtcNow,"EXPIRED_NO_WRITE");
#endif
#if ISOLATED
        CheckTestJob(j);
#endif
        if(op=="plot_staged_a3"){QueuePlot(id,j,requestHash);return;}
        var input=Full(j.GetProperty("source").GetString()!);Plain(input);Need(File.Exists(input),"SOURCE_NOT_FOUND");
        var pin=j.GetProperty("source_sha256").GetString()??"";
        Need(Regex.IsMatch(pin,"^[A-Fa-f0-9]{64}$"),"SOURCE_PIN_REQUIRED");
        pin=pin.ToUpperInvariant();
        boundSource=input;boundPin=pin;
        Need(Hash(input)==pin,"SOURCE_DRIFT_BEFORE_COPY");
        var mgr=Application.DocumentManager;
        var active=mgr.MdiActiveDocument;
#if ISOLATED && !GUI_TEST
        Need((Convert.ToInt32(Application.GetSystemVariable("CMDACTIVE")) & ~5)==0 && Convert.ToInt32(Application.GetSystemVariable("BLOCKEDITOR"))==0,"AUTOCAD_BUSY");
#else
        Need(Convert.ToInt32(Application.GetSystemVariable("CMDACTIVE"))==0 && Convert.ToInt32(Application.GetSystemVariable("BLOCKEDITOR"))==0,"AUTOCAD_BUSY");
#endif
        foreach(Document open in mgr){
          if(!string.Equals(open.Name,input,StringComparison.OrdinalIgnoreCase))continue;
          Need(ReferenceEquals(active,open),"SOURCE_OPEN_NOT_ACTIVE_UNSAVED_STATE_UNKNOWN");
          Need(Convert.ToInt32(Application.GetSystemVariable("DBMOD"))==0,"SOURCE_HAS_UNSAVED_CHANGES");
        }
        var stage=Path.Combine(Root,"stage_"+id);Need(!Directory.Exists(stage),"STAGING_ALREADY_EXISTS");
        Directory.CreateDirectory(stage);Plain(stage);ownedStage=stage;
        var snap=Path.Combine(stage,"bound-input.dwg");
        File.Copy(input,snap,false);
        Need(Hash(input)==pin&&Hash(snap)==pin,"SOURCE_DRIFT_DURING_COPY");
        using var db=new Database(false,true);
        db.ReadDwgFile(snap,FileOpenMode.OpenForReadAndAllShare,false,"");db.CloseInput(true);
        string[] layouts, xrefs; int entityCount; object layoutInfo; string units=db.Insunits.ToString();
        using(var t=db.TransactionManager.StartOpenCloseTransaction()){
          layouts=Layouts(db,t);layoutInfo=ParityLayouts.Inspect(db,t);xrefs=Xrefs(db,t);entityCount=Model(db,t,OpenMode.ForRead).Cast<ObjectId>().Count();
        }
        if(op=="inspect_copy"){
          var answers=new System.Collections.Generic.List<object>();
          object? queryResult=null,layerResult=null;
          if(j.TryGetProperty("edits",out var queries)){
            var qs=queries.EnumerateArray().ToArray();Need(qs.Length<=50,"TOO_MANY_READ_QUERIES");
            using var read=db.TransactionManager.StartOpenCloseTransaction();
            var ms=Model(db,read,OpenMode.ForRead);
            foreach(var query in qs){
              if(query.GetProperty("op").GetString()=="list_layers"){
                Need(qs.Length==1,"SINGLE_LAYER_QUERY_REQUIRED");
                layerResult=LayerDatabase.Read(db,read,query);
                continue;
              }
              if(query.GetProperty("op").GetString()=="query_entities"){
                Need(qs.Length==1,"SINGLE_ENTITY_QUERY_REQUIRED");
                queryResult=QueryDatabase.Read(db,read,query);
                continue;
              }
              Need(query.GetProperty("op").GetString()=="block_read","UNSUPPORTED_READ_QUERY");
              var data=R04NativeParity.Apply(db,read,ms,"block_read",query).Inspection;
              if(data!=null)answers.Add(data);
            }
          }
          Need(Hash(input)==pin,"SOURCE_DRIFT_AFTER_INSPECT");
          Write(done,new{list_layers=layerResult,query_entities=queryResult,status="SAVED_COPY_INSPECTED",id,source=input,source_sha256=pin,units,layouts,layout_details=layoutInfo,xref_path_declarations=xrefs,block_inspections=answers,model_entities=entityCount,pid=Environment.ProcessId,write_performed=false,title_and_plot_verified=false});
          return;
        }
        var sourceDir=Path.GetDirectoryName(input)!;
        // Read contained attached drawings using staged side databases; no absolute/default-search Xrefs.
        var depsPin=j.TryGetProperty("xref_pins",out var dx)?dx:default;

        Need(units=="Millimeters","WRITE_REQUIRES_MODEL_MM");
        var ops=j.GetProperty("edits").EnumerateArray().ToArray();Need(ops.Length>=1&&ops.Length<=100,"INVALID_BATCH_COUNT");
        var output=RevPath(input,j.TryGetProperty("output_folder",out var od)?od.GetString():null);
        var outputDir=Path.GetDirectoryName(output)!;
        var deps=ParityXrefs.Verify(db,sourceDir,outputDir,stage,depsPin);
        var tmp=Path.Combine(outputDir,".cadcompanion-"+Guid.NewGuid().ToString("N")+".dwg");
        Need(ops.All(o=>o.GetProperty("op").GetString() is not ("block_read" or "query_entities" or "list_layers")),"USE_READ_ONLY_INSPECTION_FOR_BLOCK_READ");
        // Layout, model and then layer properties. Each phase preserves input order.
        var layerOps=ops.Where(o=>LayerEdit.Supports(o.GetProperty("op").GetString())).Select(o=>new LayerEdit(o)).ToArray();
        foreach(var op2 in ops.Where(x=>ParityLayouts.IsLayout(x.GetProperty("op").GetString()??"")))ParityLayouts.Apply(db,op2);
        var modelOps=ops.Where(x=>!LayerEdit.Supports(x.GetProperty("op").GetString()) && !ParityLayouts.IsLayout(x.GetProperty("op").GetString()??"")).ToArray();
        ApplyBatch(db,modelOps,out int delta,out string[] created,out var stamps,out var erased,out var createdLayers,out var definitions,out var inspections);
        var layerChanges=LayerChanges.Apply(db,layerOps);
        string layoutStamp;
        using(var t=db.TransactionManager.StartOpenCloseTransaction()){layouts=Layouts(db,t);layoutStamp=JsonSerializer.Serialize(ParityLayouts.Inspect(db,t));}
#if ISOLATED && !GUI_TEST
        StageProbe("BeforeSave");
#endif
        db.SaveAs(tmp,DwgVersion.AC1032);
        pending=tmp;
#if ISOLATED && !GUI_TEST
        StageProbe("AfterSave");
#endif
        using(var check=new Database(false,true)){
          check.ReadDwgFile(tmp,FileOpenMode.OpenForReadAndAllShare,false,"");check.CloseInput(true);
          using var t=check.TransactionManager.StartOpenCloseTransaction();
          Need(Layouts(check,t).SequenceEqual(layouts)&&check.Insunits.ToString()==units&&Xrefs(check,t).SequenceEqual(xrefs),"LAYOUT_UNITS_OR_XREF_DRIFT");
          Need(JsonSerializer.Serialize(ParityLayouts.Inspect(check,t))==layoutStamp,"LAYOUT_OR_VIEWPORT_READBACK");

          var list=Model(check,t,OpenMode.ForRead).Cast<ObjectId>().ToArray();
          Need(list.Length==entityCount+delta,"COUNT_DRIFT");
          var remaining=list.ToDictionary(x=>x.Handle.ToString(),StringComparer.OrdinalIgnoreCase);
          foreach(var kv in stamps)
            Need(remaining.TryGetValue(kv.Key,out var found)&&StampAny(check,t,(Entity)t.GetObject(found,OpenMode.ForRead))==kv.Value,"ENTITY_READBACK:"+kv.Key);
          Need(erased.All(h=>!remaining.ContainsKey(h)),"ERASE_READBACK");
          var lt=(LayerTable)t.GetObject(check.LayerTableId,OpenMode.ForRead);
          Need(createdLayers.All(lt.Has),"LAYER_READBACK");
          layerChanges.Verify(check,t);
          foreach(var kv in definitions)Need(R04NativeParity.StampDefinition(check,t,kv.Key)==kv.Value,"BLOCK_DEFINITION_READBACK:"+kv.Key);
        }
#if ISOLATED && !GUI_TEST
        StageProbe("AfterReopen");
#endif
        Need(Hash(input)==pin,"HOLD_SOURCE_DRIFT_AFTER_SAVE_STAGED_REVISION_NOT_PUBLISHED");
        ParityXrefs.CheckUnchanged(sourceDir,outputDir,deps);
        var outHash=Hash(tmp);
        RevisionPublication.Publish(Root,id,input,pin,tmp,output,outHash,requestHash);
        pending=null;published=output;
        Write(done,new{status="REVISION_WRITTEN_REOPENED",id,source=input,source_sha256=pin,revision=output,revision_sha256=outHash,created_handles=created,verified_modified_handles=stamps.Keys.ToArray(),erased_handles=erased,created_layers=createdLayers,verified_layer_changes=layerChanges.Receipt,verified_relative_xref_hashes=deps,verified_block_definitions=definitions.Keys.ToArray(),inspections,model_entity_delta=delta,units,layouts,operations=ops.Length,pid=Environment.ProcessId,title_and_plot_verified=false});

      } catch(System.Exception ex){Write(done,new{status=published==null?"HOLD":"PUBLISHED_RECEIPT_ERROR",id,revision=published,source=boundSource,source_sha256=boundPin,reason=ex.Message,utc=DateTime.UtcNow});}
      finally{CleanupJob(ownedStage,pending);}
    } catch(System.Exception ex){System.Diagnostics.Trace.WriteLine(ex.ToString());} finally{busy=false;}
  }
}
