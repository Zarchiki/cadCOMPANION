using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CCQueue;
try {
var root=Path.Combine(Path.GetTempPath(),"ccqtest-"+Guid.NewGuid().ToString("N"));
foreach(var n in new[]{"inbox","claimed","receipts","jobs"})Directory.CreateDirectory(Path.Combine(root,n));
var q=new Spool(root);
File.Copy(Path.Combine(Local.Home,"CC_QUEUE_TEST.dwg"),q.Fixture);
int calls=0,checks=0;
void Assert(bool b,string msg) {if(!b)throw new Exception(msg);Console.WriteLine("OK "+(++checks)+" "+msg);}
object Fake(Job job,string d) {Interlocked.Increment(ref calls);return new {test=true};}
string Send(string id,string owner="Codex",string op="write",string lines="[[0,0,2000,0]]",string extra="") {
    var data="{\"schema\":\"CCQ1\",\"source_sha256\":\""+Spool.Pin+"\",\"owner\":\""+owner+"\",\"operation\":\""+op+"\",\"lines\":"+lines+",\"circles\":[],\"id\":\""+id+"\""+extra+"}";
    File.WriteAllText(Path.Combine(root,"inbox",id+".json"),data);
    return id;
}
string Id()=>Guid.NewGuid().ToString("N");
string Status(string id)=>JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"receipts",id+".json"))).RootElement.GetProperty("status").GetString()!;
var a=Send(Id());
var b=Send(Id(),"Waew","inspect","[]");
Parallel.For(0,5,i=>q.Tick(Fake));
Assert(calls==2 && Status(a)==Status(b) && Status(a)=="EXECUTED_REVIEW_REQUIRED","two owners concurrent claim");
Send(a);
Assert(!q.Tick(Fake) && calls==2,"replay blocked");
foreach(var p in new[]{("bad","write","[[0,0,2000,0]]",""),("Codex","shell","[]",""),("Codex","write","[[1,1,1,1]]",""),("Waew","write","[[0,0,10001,0]]",""),("Waew","write","[[1,1,2,2]]",",\"path\":\"other.dwg\""),("Waew","write","[[1,1,2,2]]",",\"owner\":\"Codex\""),("Waew","inspect","[[1,1,2,2]]","")}) {
    var id=Send(Id(),p.Item1,p.Item2,p.Item3,p.Item4);
    q.Tick(Fake);
    Assert(Status(id)=="HOLD" && calls==2,"reject "+p.ToString());
}
var c=Send(Id());
q.Tick((j,d)=>throw new IOException("interrupted"));
Assert(Status(c)=="HOLD" && !q.Tick(Fake),"write failure no replay");
var e=Send(Id());
q.Tick((j,d)=>new Partial(new {saved=true},"missing style"));
Assert(Status(e)=="HOLD_PLOT","plot failure retains readback");
var z=Send(Id());
File.AppendAllText(q.Fixture,"drift");
try {q.Tick(Fake);throw new Exception("missed");}catch(InvalidDataException){Assert(calls==2,"fixture drift");}
Console.WriteLine("QUEUE_TEST_ONLY "+checks);
} catch(Exception ex) { Console.Error.WriteLine(ex.ToString()); Environment.ExitCode=1; }
