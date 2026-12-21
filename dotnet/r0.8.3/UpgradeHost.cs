using System;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Runtime;
[assembly:System.Reflection.AssemblyVersion("0.8.2.0")]
public sealed partial class RevisionQueueR06B {
  static readonly string HostHash=Hash(typeof(RevisionQueueR06B).Assembly.Location);
  static readonly string Session=Guid.NewGuid().ToString("N");
  static void ConfirmExclusiveHost(){
    Need(!AppDomain.CurrentDomain.GetAssemblies().Any(a=>a!=typeof(RevisionQueueR06B).Assembly &&
      (a.GetName().Name??"").StartsWith("cadCompanion",StringComparison.OrdinalIgnoreCase)),"LEGACY_WRITER_PRESENT");
    foreach(var path in new[]{Inbox,Claims,Receipts})Plain(path);
  }
  static int quietSamples;
  static bool Ready(){
    ConfirmExclusiveHost();
    var cmd=Convert.ToInt32(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CMDACTIVE"));
    var block=Convert.ToInt32(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("BLOCKEDITOR"));
    quietSamples=cmd==0 && block==0 ? Math.Min(quietSamples+1,2):0;
    State(quietSamples==2?"IDLE":"WAITING",cmd,block);
    return quietSamples==2;
  }
  static void State(string state,int? cmd=null,int? block=null){
    Write(Path.Combine(Root,"host.json"),new{state,pid=Environment.ProcessId,utc=DateTime.UtcNow,root=Root,sha=HostHash,session=Session,cmdactive=cmd,blockeditor=block,quietSamples,capabilities=new[]{"g08_validate_only"},mvid=typeof(RevisionQueueR06B).Assembly.ManifestModule.ModuleVersionId,build="0.8.2+g08.validate1"},true);
  }
  [CommandMethod("CCREVSTART")] public static void StartCompat()=>Start();
  [CommandMethod("CCREVSTOP")] public static void StopCompat()=>Stop();
  [CommandMethod("CCREVPLOT")] public static void PlotCompat()=>PlotA3Operator();
}
