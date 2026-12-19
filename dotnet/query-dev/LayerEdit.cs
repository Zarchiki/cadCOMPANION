using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;

internal sealed class LayerEdit {
    internal sealed record State(bool On,bool Frozen,bool Locked,bool Plottable,
        int ColorIndex,string ColorIdentity,string Linetype,int Lineweight);
    internal readonly string Layer;
    internal readonly string? Layout;
    internal readonly long Handle;
    internal readonly bool? Freeze;
    internal readonly int? Color;
    internal readonly string? Linetype;
    internal readonly int? Weight;
    internal readonly bool? On,Frozen,Locked,Plottable;
    internal static bool Supports(string? op)=>op is "layer_update" or "viewport_layer";
    static void Need(bool ok,string error){
        if(!ok)throw new ArgumentException(error);
    }
    static string Name(JsonElement op,string field){
        var value=op.GetProperty(field).GetString()??"";
        Need(value.Length is >0 and <=255 && value==value.Trim() && !value.Any(char.IsControl) &&
             value.IndexOfAny(new[]{'*','?','|','[',']',','})<0,"EXACT_LOCAL_NAME_REQUIRED");
        return value;
    }
    static bool? Flag(JsonElement op,string field){
        if(!op.TryGetProperty(field,out var v))return null;
        Need(v.ValueKind is JsonValueKind.True or JsonValueKind.False,"BOOLEAN_REQUIRED");
        return v.GetBoolean();
    }
    internal LayerEdit(JsonElement op){
        var action=op.GetProperty("op").GetString();
        Need(Supports(action),"INVALID_LAYER_OPERATION");
        var fields=new HashSet<string>{"op","layer"};
        fields.UnionWith(action=="viewport_layer"?
            new[]{"layout","viewport_handle","action"}:
            new[]{"on","frozen","locked","plottable","color","linetype","lineweight"});
        foreach(var p in op.EnumerateObject())Need(fields.Remove(p.Name),"UNEXPECTED_LAYER_FIELD");
        Layer=Name(op,"layer");
        if(action=="viewport_layer"){
            Layout=Name(op,"layout");
            Need(!Layout.Equals("Model",StringComparison.OrdinalIgnoreCase),"PAPER_LAYOUT_REQUIRED");
            var h=op.GetProperty("viewport_handle").GetString()??"";
            Need(h.Length is >0 and <=16 && h.All(Uri.IsHexDigit) &&
                 long.TryParse(h,System.Globalization.NumberStyles.HexNumber,null,out Handle) && Handle>0,"INVALID_VIEWPORT_HANDLE");
            Freeze=op.GetProperty("action").GetString() switch {
                "freeze"=>true,"thaw"=>false,_=>throw new ArgumentException("INVALID_VIEWPORT_ACTION")};
            return;
        }
        On=Flag(op,"on");Frozen=Flag(op,"frozen");Locked=Flag(op,"locked");Plottable=Flag(op,"plottable");
        if(op.TryGetProperty("color",out var c)){
            Color=c.GetInt32();
            Need(Color is >=1 and <=255,"ACI_REQUIRED");
        }
        if(op.TryGetProperty("lineweight",out var w)){
            Weight=w.GetInt32();
            Need(Weight is -3 or 0 or 5 or 9 or 13 or 15 or 18 or 20 or 25 or 30 or 35 or 40 or 50 or 53 or 60 or 70 or 80 or 90 or 100 or 106 or 120 or 140 or 158 or 200 or 211,"INVALID_LINEWEIGHT");
        }
        if(op.TryGetProperty("linetype",out _))Linetype=Name(op,"linetype");
        Need(On!=null || Frozen!=null || Locked!=null || Plottable!=null || Color!=null ||
             Weight!=null || Linetype!=null,"EMPTY_LAYER_UPDATE");
    }
    internal void Guard(bool current,bool dependent){
        Need(!dependent,"XREF_LAYER_READ_ONLY");
        Need(!current || (On!=false && Frozen!=true),"CURRENT_LAYER_VISIBILITY");
        Need(!Layer.Equals("Defpoints",StringComparison.OrdinalIgnoreCase) || Plottable!=true,"DEFPOINTS_NOT_PLOTTABLE");
    }
    internal State Expected(State old,string? resolvedType=null){
        if(Linetype!=null)Need(Linetype.Equals(resolvedType,StringComparison.OrdinalIgnoreCase),"LINETYPE_NOT_FOUND");
        return new State(On??old.On,Frozen??old.Frozen,Locked??old.Locked,Plottable??old.Plottable,
            Color??old.ColorIndex,Color.HasValue?"ACI:"+Color.Value:old.ColorIdentity,
            Linetype==null?old.Linetype:resolvedType!,Weight??old.Lineweight);
    }
    internal static string[] SetFrozen(IEnumerable<string> original,string handle,bool freeze){
        var set=new SortedSet<string>(original,StringComparer.Ordinal);
        if(freeze)set.Add(handle);else set.Remove(handle);
        return set.ToArray();
    }
}
