#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
[assembly:AssemblyInformationalVersion("0.8.3-dev.1+g08.validate1")]

namespace CadCompanion.DotNet {
 public static class G08QueueValidation {
  public const string Operation="g08_validate_only";
  static void Require(bool ok) { if(!ok) throw new InvalidOperationException("G08_ENVELOPE_INVALID"); }
  public static object Receive(JsonElement job,string id,int expectedPid,string expectedSession,string hostSha,string claimSha,DateTimeOffset now) {
   try {
    var fields=new HashSet<string>(StringComparer.Ordinal){"operation","host_pid","session","expires","nonce","header_b64","payload_b64"};
    foreach(var key in job.EnumerateObject()) Require(fields.Remove(key.Name));
    Require(fields.Count==0 && job.GetProperty("operation").GetString()==Operation);
    Require(job.GetProperty("host_pid").GetInt32()==expectedPid && expectedPid==Environment.ProcessId);
    Require(job.GetProperty("session").GetString()==expectedSession);
    var expires=job.GetProperty("expires").GetDateTimeOffset();
    Require(expires>now && expires<=now.AddMinutes(2));
    var header=job.GetProperty("header_b64").GetBytesFromBase64();
    var payload=job.GetProperty("payload_b64").GetBytesFromBase64();
    var nonce=job.GetProperty("nonce").GetString() ?? throw new InvalidOperationException("G08_ENVELOPE_INVALID");
    using var answer=JsonDocument.Parse(HF4Endpoint.ValidateOnly(header,payload,nonce));
    var a=typeof(G08QueueValidation).Assembly;
    return new {id,status="G08_VALIDATED",operation=Operation,pid=expectedPid,session=expectedSession,
      host_sha256=hostSha,claim_sha256=claimSha,mvid=a.ManifestModule.ModuleVersionId,info=a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
      reply=answer.RootElement.Clone(),write_performed=false,cad_dispatch=false};
   }catch(Exception e) when(e is JsonException or FormatException or KeyNotFoundException or ArgumentException) {
    throw new InvalidOperationException("G08_ENVELOPE_INVALID");
   }
  }
 }
}
