using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Colors;

internal sealed class LayerChanges {
    readonly Dictionary<string,LayerEdit.State> layers=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<long,(string layout,string[] frozen)> viewports=new();
    internal object Receipt=>new {layers,viewports=viewports.Select(p=>new {
        viewport_handle=p.Key.ToString("X"),layout=p.Value.layout,frozen_layer_handles=p.Value.frozen}).ToArray()};
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string TypeName(Transaction t,ObjectId id)=>((LinetypeTableRecord)t.GetObject(id,OpenMode.ForRead)).Name;
    static LayerEdit.State Read(Transaction t,LayerTableRecord r){
        using var color=r.Color;
        var identity=color.ColorMethod==ColorMethod.ByAci?"ACI:"+color.ColorIndex:
            $"{color.ColorMethod}:{color.Red},{color.Green},{color.Blue}:{color.BookName}:{color.ColorName}";
        return new(!r.IsOff,r.IsFrozen,r.IsLocked,r.IsPlottable,color.ColorIndex,identity,
            TypeName(t,r.LinetypeObjectId),(int)r.LineWeight);
    }
    static Viewport Resolve(Database db,Transaction t,string name,long handle){
        var dict=(DBDictionary)t.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
        Need(dict.Contains(name),"LAYOUT_MISSING");
        var layout=(Layout)t.GetObject(dict.GetAt(name),OpenMode.ForRead);
        if(layout.ModelType || !db.TryGetObjectId(new Handle(handle),out var id) || id.IsErased ||
           t.GetObject(id,OpenMode.ForRead) is not Viewport v || v.OwnerId!=layout.BlockTableRecordId)
            throw new InvalidOperationException("VIEWPORT_LAYOUT_MISMATCH");
        using var ids=layout.GetViewports();
        Need(v.Number!=1 && ids.Count>1 && ids[0]!=id && ids.Contains(id),"FLOATING_VIEWPORT_REQUIRED");
        return v;
    }
    static string[] Frozen(Viewport v){
        using var ids=v.GetFrozenLayers();
        return ids.Cast<ObjectId>().Select(id=>id.Handle.ToString()).OrderBy(h=>h,StringComparer.Ordinal).ToArray();
    }
    static LayerTableRecord Layer(Transaction t,LayerTable table,string name){
        Need(table.Has(name),"LAYER_MISSING:"+name);
        var r=(LayerTableRecord)t.GetObject(table[name],OpenMode.ForRead);
        Need(r.Name.Equals(name,StringComparison.OrdinalIgnoreCase),"LAYER_NAME_MISMATCH");
        return r;
    }
    internal static LayerChanges Apply(Database db,LayerEdit[] edits){
        var verify=new LayerChanges();
        if(edits.Length==0)return verify;
        using var t=db.TransactionManager.StartTransaction();
        var table=(LayerTable)t.GetObject(db.LayerTableId,OpenMode.ForRead);
        var types=(LinetypeTable)t.GetObject(db.LinetypeTableId,OpenMode.ForRead);
        foreach(var edit in edits){
            var r=Layer(t,table,edit.Layer);
            edit.Guard(db.Clayer==r.ObjectId,r.IsDependent);
            var before=Read(t,r);
            if(edit.Freeze is bool freeze){
                var v=Resolve(db,t,edit.Layout!,edit.Handle);
                var old=Frozen(v);
                var expected=LayerEdit.SetFrozen(old,r.Handle.ToString(),freeze);
                if(!expected.SequenceEqual(old)){
                    if(!v.IsWriteEnabled)v.UpgradeOpen();
                    using var ids=new ObjectIdCollection(new[]{r.ObjectId});
                    if(freeze)v.FreezeLayersInViewport(ids.GetEnumerator());
                    else v.ThawLayersInViewport(ids.GetEnumerator());
                }
                Need(expected.SequenceEqual(Frozen(v)),"VP_FREEZE_NOT_APPLIED");
                verify.viewports[edit.Handle]=(edit.Layout!,expected);
                verify.layers.TryAdd(r.Name,before);
                continue;
            }
            ObjectId lt=r.LinetypeObjectId;
            if(edit.Linetype!=null){
                Need(types.Has(edit.Linetype),"LINETYPE_NOT_FOUND");
                lt=types[edit.Linetype];
                Need(lt!=db.ByBlockLinetype && lt!=db.ByLayerLinetype,"INVALID_LAYER_LINETYPE");
            }
            var target=edit.Expected(before,TypeName(t,lt));
            if(!r.IsWriteEnabled)r.UpgradeOpen();
            if(edit.On.HasValue)r.IsOff=!target.On;
            if(edit.Frozen.HasValue)r.IsFrozen=target.Frozen;
            if(edit.Plottable.HasValue)r.IsPlottable=target.Plottable;
            if(edit.Color.HasValue){
                using var color=Color.FromColorIndex(ColorMethod.ByAci,(short)target.ColorIndex);
                r.Color=color;
            }
            if(edit.Linetype!=null)r.LinetypeObjectId=lt;
            if(edit.Weight.HasValue)r.LineWeight=(LineWeight)target.Lineweight;
            if(edit.Locked.HasValue)r.IsLocked=target.Locked;
            Need(Read(t,r)==target,"LAYER_NOT_APPLIED:"+edit.Layer);
            verify.layers[r.Name]=target;
        }
        t.Commit();
        return verify;
    }
    internal void Verify(Database db,Transaction t){
        var table=(LayerTable)t.GetObject(db.LayerTableId,OpenMode.ForRead);
        foreach(var pair in layers)
            Need(Read(t,Layer(t,table,pair.Key))==pair.Value,"LAYER_STATE_READBACK:"+pair.Key);
        foreach(var pair in viewports){
            var v=Resolve(db,t,pair.Value.layout,pair.Key);
            Need(Frozen(v).SequenceEqual(pair.Value.frozen),"VIEWPORT_FREEZE_READBACK:"+pair.Key.ToString("X"));
        }
    }
}
