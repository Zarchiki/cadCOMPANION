using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices;
using App=Autodesk.AutoCAD.ApplicationServices.Application;

// Test-only command, compiled separately. Only the hash-pinned disposable shell is eligible.
public sealed class PlotSample {
    static string Root=>Path.GetDirectoryName(typeof(PlotSample).Assembly.Location)!;
    static string Hash(string path){
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(f));
    }
    static DateTime deadline;
    static void Record(string name,object info)=>File.WriteAllText(Path.Combine(Root,name),JsonSerializer.Serialize(info));
    [CommandMethod("CCDEVPLOTSAMPLE",CommandFlags.Modal)]
    public static void Prepare(){
        var doc=App.DocumentManager.MdiActiveDocument;
        string file=Path.Combine(Root,"shell.dwg");
        if(doc==null || !string.Equals(doc.Name,file,StringComparison.OrdinalIgnoreCase) ||
           Hash(file)!="6689EA305FDBBB5311377B2A7BB5B7193F565048B80637510DC24C0441D32955")return;
        try {
            var db=doc.Database;
            var manager=LayoutManager.Current;
            manager.CurrentLayout="Layout1";
            doc.Editor.SwitchToPaperSpace();
            using var tr=db.TransactionManager.StartTransaction();
            var p=(Layout)tr.GetObject(manager.GetLayoutId("Layout1"),OpenMode.ForWrite);
            var validator=PlotSettingsValidator.Current;
            string device="DWG To PDF.pc3";
            validator.SetPlotConfigurationName(p,device,null);
            validator.RefreshLists(p);
            var media=validator.GetCanonicalMediaNameList(p).Cast<string>()
               .First(x=>x.StartsWith("ISO_A3_",StringComparison.OrdinalIgnoreCase) &&
                 x.Contains("420.00") && x.Contains("297.00"));
            validator.SetCanonicalMediaName(p,media);
            validator.SetPlotPaperUnits(p,PlotPaperUnit.Millimeters);
            validator.SetPlotRotation(p,p.PlotPaperSize.X>p.PlotPaperSize.Y?PlotRotation.Degrees000:PlotRotation.Degrees090);
            validator.SetPlotType(p,Autodesk.AutoCAD.DatabaseServices.PlotType.Layout);
            validator.SetPlotOrigin(p,Point2d.Origin);
            validator.SetUseStandardScale(p,false);
            validator.SetCustomPrintScale(p,new CustomScale(1,1));
            p.PlotPlotStyles=false;
            var b=(BlockTableRecord)tr.GetObject(p.BlockTableRecordId,OpenMode.ForWrite);
            void Add(Entity e){
                using(e){e.SetDatabaseDefaults(db);b.AppendEntity(e);tr.AddNewlyCreatedDBObject(e,true);}
            }
            void LineAt(double x,double y,double x2,double y2)=>Add(new Line(new Point3d(x,y,0),new Point3d(x2,y2,0)));
            void Label(double x,double y,double h,string word)=>Add(new DBText {Position=new Point3d(x,y,0),Height=h,TextString=word});
            LineAt(16,16,380,16);LineAt(380,16,380,258);LineAt(380,258,16,258);LineAt(16,258,16,16);
            LineAt(16,220,380,220);LineAt(16,54,380,54);LineAt(200,54,200,220);
            Label(26,234,9,"cadCompanion  /  A3 PLOT TEST");
            Label(313,235,5,"DEV   01 / 01");
            Add(new Circle(new Point3d(108,140,0),Vector3d.ZAxis,50));
            LineAt(48,140,168,140);LineAt(108,80,108,200);
            Label(74,65,4,"DIAMETER 100 mm");
            LineAt(240,90,340,90);LineAt(340,90,340,190);LineAt(340,190,240,190);LineAt(240,190,240,90);
            LineAt(240,90,340,190);LineAt(240,190,340,90);
            Label(258,65,4,"100 x 100 mm");
            Label(26,31,5,"PAPER SPACE   /   1:1   /   MILLIMETRES");
            Label(244,31,4.5,"TEST ONLY - NOT FOR ISSUE");
            var details=new {layout=p.LayoutName,media,device,style=p.CurrentStyleSheet??"",rotation=p.PlotRotation.ToString(),
                background=App.GetSystemVariable("BACKGROUNDPLOT"),pid=Environment.ProcessId};
            tr.Commit();
            Record("fixture.json",details);
            deadline=DateTime.UtcNow.AddSeconds(90);
            App.Idle+=OpenTrial;
        }catch(System.Exception ex){Record("sample-error.json",ex.ToString());}
    }
    static void OpenTrial(object? sender,EventArgs args){
        if(DateTime.UtcNow>deadline){App.Idle-=OpenTrial;return;}
        var message=Path.Combine(Root,"open.id");
        if(!File.Exists(message))return;
        App.Idle-=OpenTrial;
        try{
            var id=File.ReadAllText(message);
            if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException("ID");
            var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "cadCompanion","RevisionQueryDev","plots",id,"sheet.dwg");
            if(Hash(file)!=Hash(Path.Combine(Root,"shell.dwg")))throw new InvalidDataException("COPY");
            var dm=App.DocumentManager;
            var doc=dm.Open(file,true);
            dm.MdiActiveDocument=doc;
            Record("opened.json",new {id,path=doc.Name,pid=Environment.ProcessId});
        }catch(System.Exception e){Record("sample-error.json",e.ToString());}
    }
}
