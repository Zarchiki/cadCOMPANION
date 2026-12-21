using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.IO.Enumeration;

internal sealed class EntityQuery {
    internal sealed record Row(string handle, string object_name, string layer, double[]? bbox,
        string? text=null, string? block_name=null, bool? closed=null, double? area=null, double? length=null);
    readonly string[] patterns;
    readonly HashSet<string> types;
    readonly string needle;
    readonly double[]? bounds;
    readonly int limit;
    internal string Space { get; }
    static void Check(bool ok) {
        if (!ok) throw new ArgumentException("INVALID_ENTITY_QUERY");
    }
    static string StringValue(JsonElement value) {
        Check(value.ValueKind==JsonValueKind.String);
        var s=value.GetString()!.Trim();
        Check(s.Length<=256 && !s.Any(char.IsControl));
        return s;
    }
    static string[] List(JsonElement value) {
        Check(value.ValueKind==JsonValueKind.Array && value.GetArrayLength()<=32);
        var a=value.EnumerateArray().Select(StringValue).ToArray();
        Check(a.All(s=>s.Length>0));
        return a;
    }
    internal EntityQuery(JsonElement q) {
        var allowed=new HashSet<string>{"op","space","layer_pattern","object_types","bbox","text_contains","limit"};
        foreach(var field in q.EnumerateObject()) Check(allowed.Remove(field.Name));
        Check(q.GetProperty("op").GetString()=="query_entities");
        Space=q.TryGetProperty("space",out var s)?StringValue(s):"Model";
        Check(Space.Length>0);
        patterns=q.TryGetProperty("layer_pattern",out var p)?
            (p.ValueKind==JsonValueKind.String?new[]{StringValue(p)}:List(p)):new[]{"*"};
        Check(patterns.Length>0 && patterns.All(v=>v.Length>0));
        types=new(q.TryGetProperty("object_types",out var t)?List(t):Array.Empty<string>(),StringComparer.OrdinalIgnoreCase);
        needle=q.TryGetProperty("text_contains",out var n)?StringValue(n):"";
        limit=q.TryGetProperty("limit",out var l)?l.GetInt32():200;
        Check(limit>=1 && limit<=1000);
        if(q.TryGetProperty("bbox",out var b)){
            Check(b.ValueKind==JsonValueKind.Array && b.GetArrayLength()==4);
            bounds=b.EnumerateArray().Select(x=>x.GetDouble()).ToArray();
            Check(bounds.All(double.IsFinite) && bounds[0]<=bounds[2] && bounds[1]<=bounds[3]);
        }
    }
    internal bool Candidate(string layer,string type) =>
        (types.Count==0 || types.Contains(type)) &&
        patterns.Any(p=>FileSystemName.MatchesSimpleExpression(p,layer,true));
    internal object Collect(string space,IEnumerable<Row> rows) {
        var entities=new List<Row>();
        var byLayer=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        var byType=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        int count=0,missing=0;
        double area=0,length=0;
        foreach(var row in rows){
            if(!Candidate(row.layer,row.object_name)) continue;
            if(needle.Length>0 && row.text?.Contains(needle,StringComparison.OrdinalIgnoreCase)!=true)continue;
            if(bounds!=null){
                var b=row.bbox;
                if(b==null){missing++;continue;}
                if(b[2]<bounds[0] || b[3]<bounds[1] || b[0]>bounds[2] || b[1]>bounds[3])continue;
            }
            count++;
            byLayer[row.layer]=byLayer.GetValueOrDefault(row.layer)+1;
            byType[row.object_name]=byType.GetValueOrDefault(row.object_name)+1;
            area+=row.area??0;
            length+=row.length??0;
            if(entities.Count<limit)entities.Add(row);
        }
        return new {space,matched_count=count,returned_count=entities.Count,truncated=count>limit,
            total_area=Math.Round(area,4),total_length=Math.Round(length,4),
            by_layer=byLayer,by_type=byType,skipped_missing_bbox=missing,entities};
    }
}
