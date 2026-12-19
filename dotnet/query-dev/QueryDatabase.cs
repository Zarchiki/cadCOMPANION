using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;

internal static class QueryDatabase {
    static double? Measure(Func<double> read) {
        try {var d=read();return double.IsFinite(d)?d:null;}
        catch(Autodesk.AutoCAD.Runtime.Exception){return null;}
    }
    static double[]? Bounds(Entity e) {
        try {
            var box=e.GeometricExtents;
            var values=new[]{box.MinPoint.X,box.MinPoint.Y,box.MaxPoint.X,box.MaxPoint.Y};
            return values.All(double.IsFinite)?values:null;
        } catch(Autodesk.AutoCAD.Runtime.Exception ex)
            when(ex.ErrorStatus==Autodesk.AutoCAD.Runtime.ErrorStatus.InvalidExtents ||
                 ex.ErrorStatus==Autodesk.AutoCAD.Runtime.ErrorStatus.NotApplicable) {return null;}
    }
    static IEnumerable<EntityQuery.Row> Rows(Transaction tr,BlockTableRecord space,EntityQuery query) {
        foreach(ObjectId id in space){
            var type=id.ObjectClass.Name;
            var e=(Entity)tr.GetObject(id,OpenMode.ForRead);
            if(!query.Candidate(e.Layer,type))continue;
            var text=e switch {DBText t=>t.TextString,MText m=>m.Text,_=>null};
            string? block=null;
            if(e is BlockReference br){
                var def=br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord;
                block=((BlockTableRecord)tr.GetObject(def,OpenMode.ForRead)).Name;
            }
            double? area=e switch {Hatch h=>Measure(()=>h.Area),Circle c=>Measure(()=>c.Area),
                Polyline p=>Measure(()=>p.Area),Arc a=>Measure(()=>a.Area),Ellipse el=>Measure(()=>el.Area),_=>null};
            double? length=e switch {Line l=>Measure(()=>l.Length),Polyline p=>Measure(()=>p.Length),_=>null};
            yield return new EntityQuery.Row(id.Handle.ToString(),type,e.Layer,Bounds(e),text,block,
                e is Curve curve?curve.Closed:null,area,length);
        }
    }
    internal static object Read(Database db,Transaction tr,JsonElement input) {
        var query=new EntityQuery(input);
        var dict=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
        var entry=ParityLayouts.Entries(dict).SingleOrDefault(x=>string.Equals(query.Space,x.Key,StringComparison.OrdinalIgnoreCase));
        if(entry.Value.IsNull) throw new InvalidOperationException("QUERY_LAYOUT_NOT_FOUND");
        var layout=(Layout)tr.GetObject(entry.Value,OpenMode.ForRead);
        var space=(BlockTableRecord)tr.GetObject(layout.BlockTableRecordId,OpenMode.ForRead);
        return query.Collect(entry.Key,Rows(tr,space,query));
    }
}
