using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CadCompanion.DotNet
{
    public static class PdfCatalog
    {
        // Only for the private, freshly rendered DWG To PDF scratch file.
        // Preserve the layer sidebar, outline tree, stream bytes and all xref offsets.
        public static bool NormalizeScratch(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            if (file.Length > 64 * 1024 * 1024) return false;
            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            var text = Encoding.Latin1.GetString(bytes);
            if (text.Split("/PageMode").Length != 3) return false;
            var trailer = Regex.Match(text, @"\ntrailer\n<< +/Size (\d+) /Root (\d+) 0 R /Info \d+ 0 R\n>>\nstartxref\n(\d+)\n%%EOF\s*\z");
            if (!trailer.Success || !int.TryParse(trailer.Groups[3].Value, out var offset)
                || !int.TryParse(trailer.Groups[2].Value, out var root)
                || offset >= trailer.Index || root < 1) return false;
            var table = text.Substring(offset, trailer.Index - offset).Split('\n');
            if (table.Length < 3 || table[0] != "xref" || table[1] != "0 " + trailer.Groups[1].Value
                || root >= table.Length - 2 || !Regex.IsMatch(table[root+2], @"^[0-9]{10} 00000 n $")
                || !int.TryParse(table[root+2].Substring(0,10), out var pos) || pos >= offset) return false;
            var end = text.IndexOf("\nendobj", pos, StringComparison.Ordinal);
            if (end < pos || end >= offset || end-pos > 65536) return false;
            var catalog = text.Substring(pos,end-pos);
            if (!catalog.StartsWith(root + " 0 obj\n<< /Type /Catalog ", StringComparison.Ordinal)
                || !catalog.Contains(">> /PageMode /UseOC /PageLayout /SinglePage /PageLabels\n")
                || catalog.Contains("stream") || catalog.Contains('(') || catalog.Contains('%')) return false;
            var duplicate = Regex.Match(catalog, @">> (/PageMode /UseOutlines) /Outlines [0-9]+ 0 R\n>>\z");
            if (!duplicate.Success) return false;
            file.Position = pos + duplicate.Groups[1].Index;
            file.Write(Encoding.ASCII.GetBytes(new string(' ',duplicate.Groups[1].Length)));
            file.Flush(true);
            return true;
        }
    }
}
