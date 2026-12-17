using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CCQueue;
internal record Job(string id,string owner,string operation,double[][] lines,double[][] circles);
internal record Partial(object data,string error);
internal sealed class Spool
{
    internal const string Pin=Local.Pin;
    internal readonly string Root;
    internal string Fixture => Path.Combine(Root,"CC_QUEUE_TEST.dwg");
    internal Spool(string root) { Root=Path.GetFullPath(root); }
    internal static void Require(bool ok,string why) { if(!ok) throw new InvalidDataException(why); }
    internal static string Hash(string path) {
        Plain(path);
        using var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(s));
    }
    internal static void Plain(string path) {
        for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))
            Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"REDIRECTED_PATH");
    }
    internal void Check() {
        foreach(var d in new[]{"inbox","claimed","jobs","receipts"}) Plain(Path.Combine(Root,d));
        Require(Hash(Fixture)==Pin,"FIXTURE_HASH");
    }
    internal static void Publish(string path,object value,bool replace=false) {
        Plain(Path.GetDirectoryName(path)!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".pending";
        using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            JsonSerializer.Serialize(fs,value);
            fs.Flush(true);
        }
        File.Move(temp,path,replace);
    }
    internal static bool Id(string id)=>Regex.IsMatch(id,@"\A[a-f0-9]{32}\z");
    internal static Job Parse(byte[] bytes,string id) {
        Require(bytes.Length<=65536 && Id(id),"SIZE_OR_ID");
        using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=6});
        var r=doc.RootElement;
        var fields=new HashSet<string>{"schema","id","owner","operation","source_sha256","lines","circles"};
        foreach(var p in r.EnumerateObject()) Require(fields.Remove(p.Name),"FIELD");
        Require(fields.Count==0 && r.GetProperty("schema").GetString()=="CCQ1" &&
            r.GetProperty("id").GetString()==id && r.GetProperty("source_sha256").GetString()==Pin,"CONTRACT");
        var owner=r.GetProperty("owner").GetString()!;
        var op=r.GetProperty("operation").GetString()!;
        Require(owner is "Codex" or "Waew","OWNER");
        Require(op is "inspect" or "write" or "write_plot" or "replot_calibration","OPERATION");
        var lines=r.GetProperty("lines").Deserialize<double[][]>()!;
        var circles=r.GetProperty("circles").Deserialize<double[][]>()!;
        var count=lines.Length+circles.Length;
        Require(op is "inspect" or "replot_calibration"?count==0:count>=1 && count<=200,"COUNT");
        foreach(var l in lines) {
            Require(l.Length==4 && l.All(double.IsFinite),"LINE");
            Require(Inside(l[0],l[1]) && Inside(l[2],l[3]) &&
                Math.Max(Math.Abs(l[2]-l[0]),Math.Abs(l[3]-l[1]))>=0.1,"LINE_RANGE");
        }
        foreach(var c in circles)
            Require(c.Length==3 && c.All(double.IsFinite) && c[2]>=0.1 &&
                Inside(c[0]+c[2],c[1]+c[2]) && Inside(c[0]-c[2],c[1]-c[2]),"CIRCLE_RANGE");
        return new Job(id,owner,op,lines,circles);
    }
    static bool Inside(double x,double y)=>x>=0 && x<=10000 && y>=0 && y<=6000;
    static readonly object DispatchLock=new();
    internal bool Tick(Func<Job,string,object> execute) {
        lock(DispatchLock) return Dispatch(execute);
    }
    bool Dispatch(Func<Job,string,object> execute) {
        Check();
        var inbox=Path.Combine(Root,"inbox");
        foreach(var path in Directory.EnumerateFiles(inbox,"*.json").OrderBy(File.GetCreationTimeUtc).ThenBy(x=>x)) {
            var id=Path.GetFileNameWithoutExtension(path);
            if(!Id(id)) continue;
            var claim=Path.Combine(Root,"claimed",id+".json");
            var result=Path.Combine(Root,"receipts",id+".json");
            if(File.Exists(claim)||File.Exists(result)) continue;
            Plain(path);
            var marker=Path.Combine(Root,"claimed",id+".once");
            try {
                using var once=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                File.Move(path,claim,false);
            } catch(IOException) when(File.Exists(marker)) { continue; }
            string? requestHash=null;
            Job? j=null;
            object? payload=null;
            string status="HOLD",reason="";
            try {
                Plain(claim);
                using(var f=new FileStream(claim,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    Require(f.Length<=65536,"SIZE");
                    var bytes=new byte[(int)f.Length];
                    f.ReadExactly(bytes);
                    requestHash=Convert.ToHexString(SHA256.HashData(bytes));
                    j=Parse(bytes,id);
                }
                var directory=Path.Combine(Root,"jobs",id);
                Require(!Directory.Exists(directory),"NO_REPLAY");
                Directory.CreateDirectory(directory);
                Plain(directory);
                payload=execute(j,directory);
                Check();
                Require(Hash(claim)==requestHash,"REQUEST_DRIFT");
                if(payload is Partial partial) {
                    payload=partial.data;
                    reason=partial.error;
                    status="HOLD_PLOT";
                } else status="EXECUTED_REVIEW_REQUIRED";
            } catch(Exception ex) {
                reason=ex.GetType().Name+": "+ex.Message;
            }
            Publish(result,new {schema="CCQ1_RESULT",id,owner=j?.owner,operation=j?.operation,
                status,reason,requestHash,fixture_sha256=Pin,payload,utc=DateTimeOffset.UtcNow,
                release_authorized=false,automatic_retry=false});
            return true;
        }
        return false;
    }
}
