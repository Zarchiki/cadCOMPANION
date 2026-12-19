using System;
using System.Collections.Generic;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;

internal static class LayerDatabase {
    internal static object Read(Database db,Transaction tr,JsonElement input) {
        var query=new LayerQuery(input);
        HashSet<ObjectId>? frozen=null;
        if(query.Viewport!=null){
            var handle=new Handle(Convert.ToInt64(query.Viewport,16));
            if(!db.TryGetObjectId(handle,out var id) || id.IsErased ||
                tr.GetObject(id,OpenMode.ForRead) is not Viewport viewport || viewport.Number==1)
                throw new InvalidOperationException("PAPER_VIEWPORT_REQUIRED");
            using var ids=viewport.GetFrozenLayers();
            frozen=new HashSet<ObjectId>();
            foreach(ObjectId layer in ids)frozen.Add(layer);
        }
        return query.Collect(Rows(db,tr,frozen));
    }
    static IEnumerable<LayerQuery.Row> Rows(Database db,Transaction tr,HashSet<ObjectId>? frozen) {
        var table=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
        var current=db.Clayer;
        foreach(ObjectId id in table){
            var layer=(LayerTableRecord)tr.GetObject(id,OpenMode.ForRead);
            var lt=(LinetypeTableRecord)tr.GetObject(layer.LinetypeObjectId,OpenMode.ForRead);
            using var color=layer.Color;
            yield return new LayerQuery.Row(id.Handle.ToString(),layer.Name,id==current,
                !layer.IsOff,layer.IsFrozen,layer.IsLocked,layer.IsPlottable,color.ColorIndex,
                lt.Name,(int)layer.LineWeight,layer.IsDependent,frozen?.Contains(id));
        }
    }
}
