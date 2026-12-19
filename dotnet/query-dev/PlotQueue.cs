using System;
using System.IO;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using CadCompanion.DotNet;
using App=Autodesk.AutoCAD.ApplicationServices.Application;

public sealed partial class RevisionQueueR06B {
    sealed record PendingPlot(string Id,string ClaimHash,Document Document,DateTime Deadline);
    static PendingPlot? pendingPlot;
    static void QueuePlot(string id,JsonElement j,string hash) {
        Need(System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-f0-9]{32}\z"),"BAD_PLOT_ID");
        var doc=App.DocumentManager.MdiActiveDocument;
        Need(doc!=null && pendingPlot==null,"NO_ACTIVE_DOCUMENT_OR_PENDING_PLOT");
        CheckPlot(id,doc!,j);
        pendingPlot=new PendingPlot(id,hash,doc!,DateTime.UtcNow.AddSeconds(30));
        try {
            State("PLOT_PENDING");
            doc!.SendStringToExecute("CCDEVQUEUEPLOT ",false,false,false);
        } catch {pendingPlot=null;throw;}
    }
    static string PlotHash(string file){
        using var s=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s));
    }
    static JsonElement CheckPlot(string id,Document doc,JsonElement j){
        var dir=Path.Combine(Root,"plots",id);
        var copy=Path.Combine(dir,"sheet.dwg");
        var plan=Path.Combine(dir,"plan.json");
        Plain(copy);Plain(plan);
        Need(File.Exists(plan) && new FileInfo(plan).Length<=16384 &&
            Hash(plan)==j.GetProperty("plan_sha256").GetString(),"PLOT_PLAN_DRIFT");
        using var data=JsonDocument.Parse(File.ReadAllBytes(plan));
        var p=data.RootElement;
        Need(p.GetProperty("id").GetString()==id && p.GetProperty("stage").GetString()==dir &&
             p.GetProperty("copy").GetString()==copy && j.GetProperty("source").GetString()==copy &&
             string.Equals(doc.Name,copy,StringComparison.OrdinalIgnoreCase),"STAGED_DOCUMENT_REQUIRED");
        var intent=Path.Combine(dir,"intent.json");
        Plain(intent);
        Need(new FileInfo(intent).Length<=4096,"PLOT_INTENT_TOO_LARGE");
        using var reservation=JsonDocument.Parse(File.ReadAllBytes(intent));
        var fields=reservation.RootElement;
        Need(fields.GetProperty("id").GetString()==id &&
            fields.GetProperty("plan_sha256").GetString()==Hash(plan) &&
            fields.GetProperty("claim_sha256").GetString()==Hash(Path.Combine(Claims,id+".json")),"PLOT_INTENT_MISMATCH");
        var original=Full(p.GetProperty("original").GetString()!);
        Plain(original);
        var sha=j.GetProperty("source_sha256").GetString();
        Need(sha==p.GetProperty("source_sha256").GetString() && PlotHash(copy)==sha && PlotHash(original)==sha,"PLOT_SOURCE_DRIFT");
        Need(!File.Exists(Path.Combine(dir,"sheet.pdf")) && !File.Exists(Path.Combine(dir,"render.pdf")),"OUTPUT_EXISTS_NO_OVERWRITE");
        return p.Clone();
    }
    [CommandMethod("CCDEVQUEUEPLOT",CommandFlags.Modal)]
    public static void PlotFromQueue(){
        var work=pendingPlot;
        if(work==null || busy)return;
        pendingPlot=null;
        busy=true;
        var id=work.Id;
        var done=Path.Combine(Receipts,id+".json");
        var claim=Path.Combine(Claims,id+".json");
        string? output=null;
        bool published=false;
        try {
            ConfirmExclusiveHost();
            Need(started && DateTime.UtcNow<work.Deadline && ReferenceEquals(work.Document,App.DocumentManager.MdiActiveDocument),"PLOT_CONTEXT_CHANGED");
            Plain(claim);
            Need(Hash(claim)==work.ClaimHash,"CLAIM_CHANGED");
            using var job=JsonDocument.Parse(File.ReadAllBytes(claim));
            var j=job.RootElement;
            Need(j.GetProperty("session").GetString()==Session && j.GetProperty("host_pid").GetInt32()==Environment.ProcessId &&
                j.GetProperty("expires").GetDateTimeOffset()>DateTimeOffset.UtcNow,"EXPIRED_PLOT");
            var p=CheckPlot(id,work.Document,j);
            string Get(string k)=>p.GetProperty(k).GetString()!;
            var req=new ParityPlotRequest(Get("stage"),Get("copy"),Get("source_sha256"),Get("layout"),
                "render.pdf",Get("device"),Get("media"),Get("style"),p.GetProperty("landscape").GetBoolean());
            var result=ParityPlot.RenderA3(work.Document,req);
            output=Path.Combine(req.StagingDirectory,"sheet.pdf");
            Need(PlotHash(Get("original"))==req.SourceSha256 &&
                Hash(Path.Combine(req.StagingDirectory,"plan.json"))==j.GetProperty("plan_sha256").GetString(),"PLOT_INPUT_CHANGED");
            RevisionPublication.Publish(Root,id,req.SourceDwg,req.SourceSha256,result.PdfPath,output,result.PdfSha256,work.ClaimHash);
            published=true;
            Write(done,new{status="PDF_PUBLISHED_PENDING_QA",id,pid=Environment.ProcessId,
                pdf=output,sha256=result.PdfSha256,source=req.SourceDwg,source_sha256=req.SourceSha256,
                plot=result with {PdfPath=output},release=false});
        } catch(System.Exception e){
            try {Write(done,new{status=published?"PDF_PUBLISHED_RECEIPT_ERROR":"HOLD",id,reason=e.Message,release=false});}
            catch(System.Exception fail){System.Diagnostics.Trace.WriteLine(fail);}
        } finally {busy=false;}
    }
}
