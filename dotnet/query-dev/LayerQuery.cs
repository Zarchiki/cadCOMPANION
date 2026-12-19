using System;
using System.Collections.Generic;
using System.IO.Enumeration;
using System.Linq;
using System.Text.Json;

internal sealed class LayerQuery {
    internal sealed record Row(string handle, string name, bool current, bool on, bool frozen,
        bool locked, bool plottable, int color_index, string linetype, int lineweight,
        bool xref_dependent, bool? viewport_frozen);

    readonly string[] patterns;
    readonly int limit;
    internal string? Viewport {get;}
    static void Check(bool valid){
        if(!valid)throw new ArgumentException("INVALID_LAYER_QUERY");
    }
    internal LayerQuery(JsonElement input){
        var keys=new HashSet<string>{"op","pattern","limit","viewport_handle"};
        foreach(var p in input.EnumerateObject())Check(keys.Remove(p.Name));
        Check(input.GetProperty("op").GetString()=="list_layers");
        limit=input.TryGetProperty("limit",out var n)?n.GetInt32():200;
        Check(limit>=1 && limit<=1000);
        if(input.TryGetProperty("viewport_handle",out var v)){
            var value=v.GetString();
            Check(value is {Length:>0 and <=16} && value.All(Uri.IsHexDigit) &&
                long.TryParse(value,System.Globalization.NumberStyles.HexNumber,null,out long h) && h>0);
            Viewport=value;
        }
        if(!input.TryGetProperty("pattern",out var filter))patterns=new[]{"*"};
        else if(filter.ValueKind==JsonValueKind.String)patterns=new[]{filter.GetString()!};
        else {
            Check(filter.ValueKind==JsonValueKind.Array && filter.GetArrayLength() is >0 and <=32);
            patterns=filter.EnumerateArray().Select(x=>x.GetString()!).ToArray();
        }
        Check(patterns.All(s=>!string.IsNullOrWhiteSpace(s) && s.Length<=256 && !s.Any(char.IsControl)));
    }
    internal object Collect(IEnumerable<Row> rows){
        int matched=0;
        var layers=new List<Row>();
        foreach(var layer in rows){
            if(!patterns.Any(p=>FileSystemName.MatchesSimpleExpression(p,layer.name,true)))continue;
            matched++;
            if(layers.Count<limit)layers.Add(layer);
        }
        return new {viewport_handle=Viewport,matched_count=matched,returned_count=layers.Count,
            truncated=matched>layers.Count,layers};
    }
}
