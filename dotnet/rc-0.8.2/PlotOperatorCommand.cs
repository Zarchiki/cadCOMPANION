using System;
using System.IO;
using System.Text.Json;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.EditorInput;
using AcadApp=Autodesk.AutoCAD.ApplicationServices.Core.Application;
using CadCompanion.DotNet;

public sealed partial class RevisionQueueR06B {
  // Deliberately run by a local operator in an active staged paper layout, not submitted as an Idle write job.
  [CommandMethod("CCREV06BDEVPLOT",CommandFlags.Modal)]
  public static void PlotA3Operator(){
    var doc=AcadApp.DocumentManager.MdiActiveDocument;
    if(doc==null)return;
    var input=doc.Editor.GetString(new PromptStringOptions("\nFull path to approved staging JSON: "){AllowSpaces=true});
    if(input.Status!=PromptStatus.OK)return;
    try{
      var stage=Path.GetDirectoryName(Full(doc.Name))!;Plain(stage);
      Need(!Protected(stage),"PROTECTED_DRAWING_FOLDER");
      var config=Path.GetFullPath(input.StringResult.Trim('"'));
      Need(string.Equals(Path.GetDirectoryName(config),stage,StringComparison.OrdinalIgnoreCase)&&Path.GetExtension(config).Equals(".json",StringComparison.OrdinalIgnoreCase),"PLOT_REQUEST_MUST_BE_STAGED_JSON");
      Plain(config);Need(new FileInfo(config).Length<=16384,"PLOT_REQUEST_TOO_LARGE");
      var req=JsonSerializer.Deserialize<ParityPlotRequest>(File.ReadAllBytes(config))??throw new InvalidOperationException("INVALID_PLOT_REQUEST");
      Need(string.Equals(Path.GetFullPath(req.StagingDirectory),stage,StringComparison.OrdinalIgnoreCase),"STAGING_DIRECTORY_MISMATCH");
      var receipt=config+".receipt.json";Need(!File.Exists(receipt),"PLOT_RECEIPT_EXISTS");
      var result=ParityPlot.RenderA3(doc,req);Write(receipt,result);
      doc.Editor.WriteMessage("\nPDF staged; independent QA and release still HOLD.\n");
    }catch(System.Exception e){doc.Editor.WriteMessage("\nHOLD: "+e.Message+"; check output and receipt before retrying.\n");}
  }
}

