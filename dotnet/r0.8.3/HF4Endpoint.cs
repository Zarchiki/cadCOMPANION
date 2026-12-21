#nullable enable
using System;
using System.Reflection;
using System.Text.Json;
using CadCompanion.DotNet;

// Kept separate from RevisionQueueR06B to avoid all AutoCAD static initializers.
namespace CadCompanion.DotNet {
 public static class HF4Endpoint {
  public const string Protocol="BTS-PS/G08/MethodB/1";
  public static byte[] Identify(string protocol,string nonce){
   if(protocol!=Protocol||!Guid.TryParseExact(nonce,"N",out _))throw new InvalidOperationException("Negotiation rejected");
   var asm=typeof(HF4Endpoint).Assembly;
   return JsonSerializer.SerializeToUtf8Bytes(new {nonce,protocol,release="G08-HF4",
    assembly=asm.GetName().Name,version=asm.GetName().Version?.ToString()??throw new InvalidOperationException("No version"),
    mvid=asm.ManifestModule.ModuleVersionId,operation="VALIDATE_ONLY",replayScope="LOAD_CONTEXT",capacity=4096,dispatch=false});
  }
  static readonly System.Collections.Generic.HashSet<string> Seen=new(StringComparer.OrdinalIgnoreCase);
  public static byte[] ValidateOnly(byte[] header,byte[] payload,string nonce){
   using var ident=JsonDocument.Parse(Identify(Protocol,nonce));
   if(header is null || payload is null || header.Length>16384 || payload.Length>16777216)
    throw new InvalidOperationException("Invalid input");
   byte[] validated;
   try {validated=HF1Host.ValidateOnly(header,payload,nonce);}
   catch(Exception e) when(e is JsonException or System.Collections.Generic.KeyNotFoundException or FormatException or IndexOutOfRangeException or InvalidOperationException){
    throw new InvalidOperationException("Invalid input",e);
   }
   using var answer=JsonDocument.Parse(validated);
   string key="request:"+answer.RootElement.GetProperty("receipt").GetProperty("request").GetString();
   lock(Seen){
    if(Seen.Contains(key)||Seen.Contains(nonce))throw new InvalidOperationException("Replay");
    if(Seen.Count>=8192)throw new InvalidOperationException("Capacity");
    Seen.Add(key);Seen.Add(nonce);
   }
   return JsonSerializer.SerializeToUtf8Bytes(new {identity=ident.RootElement,validation=answer.RootElement});
  }
 }
}
