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
public sealed class RevisionQueue : IExtensionApplication {
  static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"cadCompanion","RevisionR03");
  static readonly string Inbox=Path.Combine(Root,"inbox"), Claims=Path.Combine(Root,"claimed"), Receipts=Path.Combine(Root,"receipts");
  static bool busy,started; static DateTime next;
  public void Initialize(){ Start(); } public void Terminate(){ Stop(); }
  [CommandMethod("CCREVSTART")] public static void Start(){
    if(started)return;
    foreach(var d in new[]{Root,Inbox,Claims,Receipts})Directory.CreateDirectory(d);
    started=true; Application.Idle+=Idle; State("STARTED");
  }
  [CommandMethod("CCREVSTOP")] public static void Stop(){
    if(!started)return; Application.Idle-=Idle; started=false; State("STOPPED");
  }
  static void Write(string p,object b,bool overwrite=false){
    var t=p+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(t,JsonSerializer.Serialize(b));File.Move(t,p,overwrite);
  }
  static void State(string state)=>Write(Path.Combine(Root,"host.json"),new{state,pid=Environment.ProcessId,utc=DateTime.UtcNow},true);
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
  static string RevPath(string input){
    string folder=Path.GetDirectoryName(input)!;
    var name=Path.GetFileNameWithoutExtension(input);
    var m=Regex.Match(name,@"^(.*)_R(\d{1,4})$",RegexOptions.IgnoreCase);
    if(m.Success)name=m.Groups[1].Value;
    int n=m.Success?int.Parse(m.Groups[2].Value)+1:1;
    var parts=folder.Split(Path.DirectorySeparatorChar);
    if(parts.Any(x=>new[]{"Approved","Master","Issued"}.Contains(x,StringComparer.OrdinalIgnoreCase))){
      folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"cadCompanion Revisions");
      Directory.CreateDirectory(folder);
    }
    Plain(folder);
    for(;n<10000;n++){var p=Path.Combine(folder,name+"_R"+n.ToString("000")+".dwg"); if(!File.Exists(p))return p;}
    throw new InvalidOperationException("NO_FREE_REVISION");
  }
  static BlockTableRecord Model(Database db,Transaction t,OpenMode mode){
    var bt=(BlockTable)t.GetObject(db.BlockTableId,OpenMode.ForRead);
    return (BlockTableRecord)t.GetObject(bt[BlockTableRecord.ModelSpace],mode);
  }
  static string[] Layouts(Database db,Transaction t)=>((DBDictionary)t.GetObject(db.LayoutDictionaryId,OpenMode.ForRead)).Cast<DBDictionaryEntry>().Select(x=>x.Key).OrderBy(x=>x).ToArray();
  static void Idle(object? sender,EventArgs args){
    if(busy||DateTime.UtcNow<next)return;
    next=DateTime.UtcNow.AddSeconds(2);busy=true;
    try {
      State("IDLE");
      var p=Directory.EnumerateFiles(Inbox,"*.json").OrderBy(x=>x).FirstOrDefault();if(p==null)return;
      string id=Path.GetFileNameWithoutExtension(p);if(!Regex.IsMatch(id,@"^[a-zA-Z0-9_-]{8,64}$"))return;
      var done=Path.Combine(Receipts,id+".json"); var claim=Path.Combine(Claims,id+".json");
      if(File.Exists(done)||File.Exists(claim))return;
      try{File.Move(p,claim,false);}catch(IOException){return;}
      try{
        FileInfo fi=new(claim);Need(fi.Length<64000,"REQUEST_TOO_LARGE");
        using var job=JsonDocument.Parse(File.ReadAllBytes(claim));
        var j=job.RootElement;var op=j.GetProperty("operation").GetString();
        Need(op=="add_closed_polyline","UNSUPPORTED_OPERATION");
        var input=Full(j.GetProperty("source").GetString()!);Plain(input);Need(File.Exists(input),"SOURCE_NOT_FOUND");
        var vertices=j.GetProperty("vertices").EnumerateArray().Select(v=>v.EnumerateArray().Select(n=>n.GetDouble()).ToArray()).ToArray();
        Need(vertices.Length>=3&&vertices.Length<=1000&&vertices.All(v=>v.Length==2&&v.All(n=>double.IsFinite(n)&&Math.Abs(n)<=100000000)),"INVALID_VERTICES");
        var doc=Application.DocumentManager.MdiActiveDocument;
        Need(doc!=null&&string.Equals(Full(doc.Name),input,StringComparison.OrdinalIgnoreCase),"ACTIVE_DWG_MISMATCH");
        Need(Convert.ToInt32(Application.GetSystemVariable("CMDACTIVE"))==0 && Convert.ToInt32(Application.GetSystemVariable("BLOCKEDITOR"))==0,"AUTOCAD_BUSY");
        Need(Convert.ToInt32(Application.GetSystemVariable("DBMOD"))==0,"SAVE_SOURCE_OR_CLEAR_UNSAVED_CHANGES_FIRST");
        var output=RevPath(input); var tmp=Path.Combine(Path.GetDirectoryName(output)!,".cadcompanion-"+Guid.NewGuid().ToString("N")+".dwg");
        string handle; string[] layouts; int entityCount; string units;
        using(doc!.LockDocument()){
          using(var t=doc.Database.TransactionManager.StartOpenCloseTransaction()){layouts=Layouts(doc.Database,t);entityCount=Model(doc.Database,t,OpenMode.ForRead).Cast<ObjectId>().Count();}
          units=doc.Database.Insunits.ToString();
          using var db=doc.Database.Wblock();
          using(var t=db.TransactionManager.StartTransaction()){
            var ms=Model(db,t,OpenMode.ForWrite);
            var pl=new Polyline(vertices.Length);pl.SetDatabaseDefaults(db);pl.Layer="0";pl.ColorIndex=1;
            for(int i=0;i<vertices.Length;i++)pl.AddVertexAt(i,new Point2d(vertices[i][0],vertices[i][1]),0,0,0);
            pl.Closed=true;ms.AppendEntity(pl);t.AddNewlyCreatedDBObject(pl,true);handle=pl.Handle.ToString();t.Commit();
          }
          db.SaveAs(tmp,DwgVersion.AC1032);
        }
        using(var check=new Database(false,true)){
          check.ReadDwgFile(tmp,FileOpenMode.OpenForReadAndAllShare,false,"");check.CloseInput(true);
          using var t=check.TransactionManager.StartOpenCloseTransaction();
          Need(Layouts(check,t).SequenceEqual(layouts)&&check.Insunits.ToString()==units,"LAYOUT_OR_UNITS_DRIFT");
          var list=Model(check,t,OpenMode.ForRead).Cast<ObjectId>().ToArray();
          Need(list.Length==entityCount+1,"COUNT_DRIFT");
          var added=list.Where(x=>x.Handle.ToString()==handle).Select(x=>t.GetObject(x,OpenMode.ForRead)).OfType<Polyline>().SingleOrDefault();
          Need(added!=null&&added.Closed&&added.NumberOfVertices==vertices.Length,"POLYLINE_READBACK");
          for(int i=0;i<vertices.Length;i++){var a=added!.GetPoint2dAt(i);Need(a.GetDistanceTo(new Point2d(vertices[i][0],vertices[i][1]))<1e-6,"COORDINATE_DRIFT");}
        }
        File.Move(tmp,output,false);
        Write(done,new{status="REVISION_WRITTEN_REOPENED",id,source=input,revision=output,handle,units,layouts,vertices=vertices.Length,pid=Environment.ProcessId});
      } catch(System.Exception ex){Write(done,new{status="HOLD",id,reason=ex.Message,utc=DateTime.UtcNow});}
    } catch(System.Exception ex){System.Diagnostics.Trace.WriteLine(ex.ToString());} finally{busy=false;}
  }
}
