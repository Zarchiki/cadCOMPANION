using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;
using Autodesk.AutoCAD.Runtime;
using Application=Autodesk.AutoCAD.ApplicationServices.Application;
using AcPlotType=Autodesk.AutoCAD.DatabaseServices.PlotType;
using static CCQueue.Spool;
[assembly: ExtensionApplication(typeof(CCQueue.Host))]
[assembly: CommandClass(typeof(CCQueue.Host))]
namespace CCQueue;
public sealed class Host : IExtensionApplication
{
    const string Home=Local.Home;
    const string Original=Local.Original;
    const string Style="BasedOnTrueScale.ctb",Device="DWG To PDF.pc3";
    const string StylePin=Local.StylePin;
    static readonly Spool Q=new(Home);
    static readonly Dictionary<string,(string Id,string Request,string Dwg)> Last=new();
    static readonly DocumentCollection Docs=Application.DocumentManager;
    static bool active,busy;
    static long next,last;
    static string prev="";
    static FileStream? lease;
    public void Initialize() { Start(); }
    public void Terminate() { Stop(); }
    [CommandMethod("CCQ2START")]
    public static void Start() {
        if(active) return;
        try {
            Q.Check();
            Require(Hash(Original)==Pin,"DONOR_CHANGED");
            var lockfile=Path.Combine(Home,"host.lock");
            if(File.Exists(lockfile)) Plain(lockfile);
            lease=new FileStream(lockfile,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            active=true;
            Application.Idle+=Idle;
            State("STARTED");
        } catch(System.Exception ex) {
            Stop();
            Docs.MdiActiveDocument?.Editor.WriteMessage("\nCCQ HOLD "+ex.Message);
        }
    }
    [CommandMethod("CCQ2STOP")]
    public static void Stop() {
        if(busy) return;
        if(active) {
            Application.Idle-=Idle;
            active=false;
            try { State("STOPPED"); } catch(System.Exception) {}
        }
        lease?.Dispose();lease=null;
    }
    [CommandMethod("CCQ2STATUS")]
    public static void Status()=>Docs.MdiActiveDocument?.Editor.WriteMessage("\nCCQ "+(active?prev:"OFF")+" | "+Q.Fixture);
    static void State(string s) {
        if(s==prev && Environment.TickCount64-last<10000) return;
        Publish(Path.Combine(Home,"host.json"),new {state=s,utc=DateTimeOffset.UtcNow,process=Environment.ProcessId,
            fixture=Q.Fixture,version="R02",release_authorized=false},true);
        last=Environment.TickCount64;prev=s;
    }
    static bool Target(Document? d)=>d!=null && string.Equals(d.Name,Q.Fixture,StringComparison.OrdinalIgnoreCase);
    static int Sys(string n)=>Convert.ToInt32(Application.GetSystemVariable(n));
    static void Idle(object? sender,EventArgs e) {
        if(!active || busy || Environment.TickCount64<next) return;
        next=Environment.TickCount64+1500;
        busy=true;
        try {
            var d=Docs.MdiActiveDocument;
            if(!Target(d)) {State("WAIT_TEST_TAB");return;}
            if(!Docs.IsApplicationContext){State("WAIT_APP_CONTEXT");return;}
            if(Sys("CMDACTIVE")!=0){State("WAIT_COMMAND");return;}
            if(!d!.Editor.IsQuiescent){State("WAIT_QUIESCENT");return;}
            if(Sys("BLOCKEDITOR")!=0){State("WAIT_BLOCK_EDITOR");return;}
            if(PlotFactory.ProcessPlotState!=ProcessPlotState.NotPlotting){State("WAIT_PLOT");return;}
            if(Sys("DBMOD")!=0) {State("HOLD_DIRTY_COPY");return;}
            if(Sys("INSUNITS")!=4 || !d.Database.TileMode) {State("HOLD_MM_MODEL");return;}
            State("READY");
            if(!Directory.EnumerateFiles(Path.Combine(Home,"inbox"),"*.json").Any())return;
            Require(Hash(Original)==Pin,"DONOR_CHANGED");
            Q.Tick(Execute);
        } catch(System.Exception ex) {
            try {State("HOLD "+ex.Message);}catch(System.Exception){}
        } finally {busy=false;}
    }
    static BlockTableRecord Model(Database db,Transaction tr) {
        Require(db.Insunits==UnitsValue.Millimeters && db.TileMode,"NOT_MM_MODEL");
        var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
        foreach(ObjectId id in bt) {
            var b=(BlockTableRecord)tr.GetObject(id,OpenMode.ForRead);
            Require(!b.IsFromExternalReference && !b.IsFromOverlayReference,"XREF");
        }
        return (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace],OpenMode.ForRead);
    }
    static object Execute(Job j,string dir) {
        var d=Docs.MdiActiveDocument;
        Require(Target(d) && Sys("DBMOD")==0,"TARGET_CHANGED");
        using(var guard=d.LockDocument())
        using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()) {
            var ms=Model(d.Database,tr);
            Require(!ms.Cast<ObjectId>().Any(),"EXPECTED_BLANK");
            if(j.operation=="inspect") return new {units=Sys("INSUNITS"),layout="Model",entities=0,source=Q.Fixture};
        }
        var input=Path.Combine(dir,"input.dwg");
        var output=Path.Combine(dir,"result.dwg");
        var pdf=Path.Combine(dir,"result.pdf");
        bool replay=j.operation=="replot_calibration";
        string parent="",calibrationHash="",previous="";
        if(replay) {
            Require(Last.TryGetValue(j.owner,out var trusted),"NO_SESSION_OUTPUT");
            parent=trusted.Id;
            calibrationHash=trusted.Dwg;
            var request=Path.Combine(Home,"claimed",parent+".json");
            previous=Path.Combine(Home,"jobs",parent,"result.dwg");
            Plain(request);
            var bytes=File.ReadAllBytes(request);
            Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))==trusted.Request &&
                    Hash(previous)==calibrationHash,"CALIBRATION_DRIFT");
            var source=Parse(bytes,parent);
            Require(source.owner==j.owner && source.operation is "write" or "write_plot","PARENT_MISMATCH");
            j=j with {lines=source.lines,circles=source.circles};
        }
        File.Copy(Q.Fixture,input,false);
        Require(Hash(input)==Pin && !File.Exists(output),"UNVERIFIED_STAGE");
        Publish(Path.Combine(dir,"register.json"),new {j.id,j.owner,input,output,pdf,sha256=Pin,units=4,xrefs=0});
        if(replay) {
            File.Copy(previous,output,false);
            Require(Hash(output)==calibrationHash,"COPY_DRIFT");
        } else using(var db=new Database(false,true)) {
            db.ReadDwgFile(input,FileOpenMode.OpenForReadAndAllShare,false,"");
            db.CloseInput(true);
            using(var tr=db.TransactionManager.StartTransaction()) {
                var ms=Model(db,tr);
                Require(!ms.Cast<ObjectId>().Any(),"EXPECTED_EMPTY_MODEL");
                tr.GetObject(ms.ObjectId,OpenMode.ForWrite);
                void Add(Entity entity) {
                    entity.SetDatabaseDefaults(db);
                    entity.Layer="0";
                    entity.ColorIndex=7;
                    ms.AppendEntity(entity);
                    tr.AddNewlyCreatedDBObject(entity,true);
                }
                foreach(var a in j.lines) Add(new Line(new Point3d(a[0],a[1],0),new Point3d(a[2],a[3],0)));
                foreach(var a in j.circles) Add(new Circle(new Point3d(a[0],a[1],0),Vector3d.ZAxis,a[2]));
                tr.Commit();
            }
            Require(!File.Exists(output) && Target(Docs.MdiActiveDocument),"STAGE_BUSY");
            db.SaveAs(output,DwgVersion.AC1032);
        }
        var dwgHash=Hash(output);
        var handles=new List<string>();
        using(var db=new Database(false,true)) {
            db.ReadDwgFile(output,FileOpenMode.OpenForReadAndAllShare,false,"");
            db.CloseInput(true);
            using var tr=db.TransactionManager.StartOpenCloseTransaction();
            var ms=Model(db,tr);
            var ids=ms.Cast<ObjectId>().ToArray();
            Require(ids.Length==j.lines.Length+j.circles.Length,"ENTITY_COUNT");
            for(int i=0;i<ids.Length;i++) {
                var e=(Entity)tr.GetObject(ids[i],OpenMode.ForRead);
                handles.Add(e.Handle.ToString());
                if(i<j.lines.Length) {
                    var a=j.lines[i];
                    Require(e is Line l && l.StartPoint.DistanceTo(new Point3d(a[0],a[1],0))<1e-6 &&
                        l.EndPoint.DistanceTo(new Point3d(a[2],a[3],0))<1e-6,"LINE_READBACK");
                } else {
                    var a=j.circles[i-j.lines.Length];
                    Require(e is Circle c && c.Center.DistanceTo(new Point3d(a[0],a[1],0))<1e-6 &&
                        Math.Abs(c.Radius-a[2])<1e-6,"CIRCLE_READBACK");
                }
            }
        }
        if(!replay) Last[j.owner]=(j.id,Hash(Path.Combine(Home,"claimed",j.id+".json")),dwgHash);
        string? pdfHash=null;
        string? plotHold=null;
        if(j.operation=="write_plot" || replay) {
            try {
                Plot(output,pdf);
                pdfHash=Hash(pdf);
            } catch(System.Exception ex) {plotHold=ex.Message;}
        }
        Require(Hash(input)==Pin && Hash(output)==dwgHash && Hash(Original)==Pin && (!replay || Hash(previous)==calibrationHash),"FILE_DRIFT");
        var result=new {units=4,layout="Model",output,dwgHash,handles,reopened=true,
            pdf=pdfHash==null?null:pdf,pdfHash,plotHold,paper="A3",scale="1:50",style=Style,fromJob=replay?parent:null};
        return plotHold==null ? result : new Partial(result,plotHold);
    }
    static void Plot(string file,string pdf) {
        Require(Target(Docs.MdiActiveDocument) && Sys("DBMOD")==0 && !File.Exists(pdf),"PLOT_CONTEXT");
        Require(PlotFactory.ProcessPlotState==ProcessPlotState.NotPlotting,"PLOT_BUSY");
        var doc=Docs.Open(file,true);
        try {
            Require(doc==Docs.MdiActiveDocument && string.Equals(doc.Name,file,StringComparison.OrdinalIgnoreCase)
                && doc.IsReadOnly && doc.Database.TileMode,"PLOT_TARGET");
            using var guard=doc.LockDocument();
            using var tr=doc.Database.TransactionManager.StartOpenCloseTransaction();
            var id=LayoutManager.Current.GetLayoutId("Model");
            var layout=(Layout)tr.GetObject(id,OpenMode.ForRead);
            using var ps=new PlotSettings(true);
            ps.CopyFrom(layout);
            var v=PlotSettingsValidator.Current;
            var folder=Path.GetDirectoryName(file)!;
            v.SetPlotConfigurationName(ps,Device,null);
            v.RefreshLists(ps);
            var names=v.GetCanonicalMediaNameList(ps).Cast<string>()
                .Where(s=>s.IndexOf("A3",StringComparison.OrdinalIgnoreCase)>=0)
                .OrderBy(s=>s.IndexOf("full_bleed",StringComparison.OrdinalIgnoreCase)>=0?0:1)
                .ThenBy(s=>s.IndexOf("420.00_x_297.00",StringComparison.OrdinalIgnoreCase)>=0?0:1).ToArray();
            Publish(Path.Combine(folder,"device.json"),new {Device,names});
            bool sized=false;
            foreach(var name in names) {
                try {
                    v.SetCanonicalMediaName(ps,name);
                    v.SetPlotPaperUnits(ps,PlotPaperUnit.Millimeters);
                    var size=ps.PlotPaperSize;
                    if(Math.Abs(Math.Max(size.X,size.Y)-420)>.25 || Math.Abs(Math.Min(size.X,size.Y)-297)>.25) continue;
                    v.SetPlotRotation(ps,size.X>size.Y?PlotRotation.Degrees000:PlotRotation.Degrees090);
                    sized=true;break;
                } catch(Autodesk.AutoCAD.Runtime.Exception) {continue;}
            }
            Require(sized,"NO_A3_MEDIA");
            v.SetPlotWindowArea(ps,new Extents2d(-1000,-1000,11000,7000));
            v.SetPlotType(ps,AcPlotType.Window);
            v.SetUseStandardScale(ps,false);
            v.SetCustomPrintScale(ps,new CustomScale(1,50));
            v.SetPlotCentered(ps,true);
            dynamic preferences=Application.Preferences;
            string styles=preferences.Files.PrinterStyleSheetPath;
            var paths=styles.Split(';',StringSplitOptions.RemoveEmptyEntries)
                .Select(x=>Path.Combine(x.Trim(),Style)).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            Require(paths.Length==1,"CTB_MISSING_OR_AMBIGUOUS");
            var ctb=paths[0];
            Require(Hash(ctb)==StylePin,"CTB_HASH");
            v.SetCurrentStyleSheet(ps,Style);
            ps.PlotPlotStyles=true;
            ps.PrintLineweights=true;
            using var info=new PlotInfo {Layout=id,OverrideSettings=ps};
            using var validate=new PlotInfoValidator {MediaMatchingPolicy=MatchingPolicy.MatchEnabled};
            validate.Validate(info);
            var chosen=info.ValidatedSettings;
            var mm=chosen.PlotPaperSize;
            var scale=chosen.CustomPrintScale;
            Publish(Path.Combine(folder,"validated.json"),new {chosen.CanonicalMediaName,chosen.PlotConfigurationName,
                chosen.CurrentStyleSheet,mm.X,mm.Y,scale.Numerator,scale.Denominator,rotation=chosen.PlotRotation.ToString()});
            Require(chosen.PlotConfigurationName.Equals(Device,StringComparison.OrdinalIgnoreCase)
                && chosen.CurrentStyleSheet.Equals(Style,StringComparison.OrdinalIgnoreCase)
                && chosen.PlotPaperUnits==PlotPaperUnit.Millimeters && !chosen.UseStandardScale
                && Math.Abs(scale.Numerator/scale.Denominator-0.02)<1e-9
                && Math.Abs(Math.Max(mm.X,mm.Y)-420)<.25 && Math.Abs(Math.Min(mm.X,mm.Y)-297)<.25
                && chosen.PlotRotation==(mm.X>mm.Y?PlotRotation.Degrees000:PlotRotation.Degrees090),"VALIDATION_DRIFT");
            using var engine=PlotFactory.CreatePublishEngine();
            using var page=new PlotPageInfo();
            engine.BeginPlot(null,null);
            engine.BeginDocument(info,doc.Name,null,1,true,pdf);
            engine.BeginPage(page,info,true,null);
            engine.BeginGenerateGraphics(null);
            engine.EndGenerateGraphics(null);
            engine.EndPage(null);
            engine.EndDocument(null);
            engine.EndPlot(null);
            using var f=File.OpenRead(pdf);
            Span<byte> magic=stackalloc byte[5];f.ReadExactly(magic);
            Require(magic.SequenceEqual("%PDF-"u8),"PDF_HEADER");
        } finally {
            if(doc==Docs.MdiActiveDocument && doc.IsReadOnly && string.Equals(doc.Name,file,StringComparison.OrdinalIgnoreCase)
                && Sys("DBMOD")==0) doc.CloseAndDiscard();
        }
    }
}
