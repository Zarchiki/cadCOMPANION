using System;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;

public static class RevisionPublication {
    public static string Record(string root,string id) =>
        Path.Combine(root,"publication",id+".json");

    public static bool Claim(string root,string id,string p,string claim,string done){
        if(File.Exists(done)||File.Exists(claim)||File.Exists(Record(root,id))){
            File.Move(p,Path.Combine(root,id+"."+Guid.NewGuid().ToString("N")+".duplicate"),false);
            return false;
        }
        File.Move(p,claim,false);
        return true;
    }

    public static void Publish(string root,string id,string source,string pin,string tmp,string output,string hash,string requestHash) {
        var record=Record(root,id);
        var dir=Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        if((dir.Attributes & FileAttributes.ReparsePoint)!=0 || File.Exists(output))
            throw new IOException("PUBLICATION_PATH_UNAVAILABLE");
        var claim=Path.Combine(root,"claimed",id+".json");
        if(requestHash!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(claim))))
            throw new IOException("CLAIM_CHANGED");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new {
            id,source,source_sha256=pin,revision=output,revision_sha256=hash,
            claim_sha256=requestHash,utc=DateTime.UtcNow
        });
        // Even a torn reservation blocks this ID. Never replace or replay it.
        using(var stream=new FileStream(record,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            stream.Write(bytes);
            stream.Flush(true);
        }
        using var staged=File.Open(tmp,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(Convert.ToHexString(SHA256.HashData(staged))!=hash)
            throw new IOException("STAGED_REVISION_DRIFT");
        File.Move(tmp,output,false);
        // A crash before this flush leaves an ambiguous result, never a success.
        using var marker=new FileStream(Path.ChangeExtension(record,".moved"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        marker.Write(System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(bytes))));
        marker.Flush(true);
    }
}
