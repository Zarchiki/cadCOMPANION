using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using App=Autodesk.AutoCAD.ApplicationServices.Application;

public sealed class LayerSample {
    [CommandMethod("CCDEVLAYERFIXTURE",CommandFlags.Modal)]
    public static void Create(){
        var root=Path.GetDirectoryName(typeof(LayerSample).Assembly.Location)!;
        string disk=Path.Combine(root,"shell.dwg");
        if(!string.Equals(App.DocumentManager.MdiActiveDocument.Name,disk,StringComparison.OrdinalIgnoreCase))return;
        var copy=Path.Combine(root,"vp-fixture.dwg");
        if(File.Exists(copy))return;
        try {
            var input=Path.Combine(root,"return.dwg");
            if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input)))!="6689EA305FDBBB5311377B2A7BB5B7193F565048B80637510DC24C0441D32955")return;
            using var db=new Database(false,true);
            db.ReadDwgFile(input,FileOpenMode.OpenForReadAndAllShare,false,"");
            db.CloseInput(true);
            var old=HostApplicationServices.WorkingDatabase;
            try {
                HostApplicationServices.WorkingDatabase=db;
                var handles=new string[2];
                using(var tr=db.TransactionManager.StartTransaction()){
                    var dict=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
                    var layout=(Layout)tr.GetObject(dict.GetAt("Layout1"),OpenMode.ForWrite);
                    using(var ids=layout.GetViewports()){
                        if(ids.Count==0)layout.Initialize();
                    }
                    var btr=(BlockTableRecord)tr.GetObject(layout.BlockTableRecordId,OpenMode.ForWrite);
                    for(int i=0;i<2;i++){
                        using var vp=new Viewport();
                        vp.SetDatabaseDefaults(db);
                        vp.CenterPoint=new Point3d(2+4*i,2,0);
                        vp.Width=3;
                        vp.Height=2;
                        btr.AppendEntity(vp);
                        tr.AddNewlyCreatedDBObject(vp,true);
                        vp.On=true;
                        handles[i]=vp.Handle.ToString();
                    }
                    tr.Commit();
                }
                db.SaveAs(copy,DwgVersion.AC1032);
                File.WriteAllText(Path.Combine(root,"fixture.json"),JsonSerializer.Serialize(new{handles,pid=Environment.ProcessId,sha=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copy)))}));
            }finally{HostApplicationServices.WorkingDatabase=old;}
        }catch(System.Exception e){File.WriteAllText(Path.Combine(root,"fixture-error.txt"),e.ToString());}
    }
}
