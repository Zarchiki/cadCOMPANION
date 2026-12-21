using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Security.Cryptography;
namespace CadCompanion.DotNet {
 public static class HF1Host {
  public const string Contract="BTS-PS/G08/MethodB/1";
  public static byte[] ValidateOnly(byte[] header,byte[] payload,string nonce) {
   if(!Guid.TryParseExact(nonce,"N",out _))throw new InvalidOperationException("Invalid nonce");
   using var h=JsonDocument.Parse(header);
   var r=h.RootElement;
   if(r.EnumerateObject().Select(x=>x.Name).Distinct().Count()!=5 ||
      r.EnumerateObject().Count()!=5 || r.GetProperty("operation").GetString()!="VALIDATE_ONLY" ||
      r.GetProperty("execute").GetBoolean()) throw new InvalidOperationException("Invalid G08 request");
   var raw=MethodBG08.Receive(header,payload);
   using var result=JsonDocument.Parse(raw);
   var asm=typeof(HF1Host).Assembly;
   return JsonSerializer.SerializeToUtf8Bytes(new { nonce,receipt=result.RootElement,
    release="G08-HF1",assembly=asm.GetName().Name,mvid=asm.ManifestModule.ModuleVersionId,
    header_sha256=Convert.ToHexString(SHA256.HashData(header)).ToLowerInvariant(),
    dispatch=false,staged=false});
  }
 }
}
