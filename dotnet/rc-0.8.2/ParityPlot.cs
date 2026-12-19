using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.PlottingServices;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace CadCompanion.DotNet;

public sealed record ParityPlotRequest(
    string StagingDirectory, string SourceDwg, string SourceSha256, string Layout,
    string OutputFileName, string Device, string Media, string StyleSheet, bool Landscape = true);

public sealed record ParityPlotReceipt(
    string State, string Backend, string AutoCadVersion, string SourcePath,
    string SourceSha256, string Layout, string Device, string CanonicalMedia,
    string StyleSheet, string Rotation, double ConfiguredPaperWidthMm,
    double ConfiguredPaperHeightMm, string PdfPath, long PdfBytes, string PdfSha256,
    string PdfByteCheck, DateTimeOffset CompletedUtc, string IndependentVisualQa,
    string ReleaseApproval);

/// <summary>Native A3 plot of a saved active paper layout, without changing the drawing or page setup.</summary>
/// <remarks>
/// Caller must authenticate and authorize the exact staged drawing, expected hash and setup,
/// invoke in document command context (never Application.Idle directly), and serialize the
/// returned receipt atomically. On any exception reconcile destination bytes/state before retry.
/// No CAD launch, background/default media fallback, commit to the drawing, or release approval.
/// </remarks>
public static class ParityPlot
{
    private const double A3ToleranceMm = 0.65;
    private static readonly Regex PdfName = new(@"^[\p{L}\p{N}][\p{L}\p{N} _().-]{0,110}\.pdf$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex HexSha = new(@"^[A-Fa-f0-9]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex ReservedName = new(@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(?:[. ]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NativePdfDevice = new(
        @"^(DWG To PDF|AutoCAD PDF \((General Documentation|High Quality Print|Smallest File|Web and Mobile)\))\.pc3$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex PdfEnd = new(
        @"startxref[\t\r\n ]+(?<offset>[0-9]+)[\t\r\n ]+%%EOF[\x00\t\n\f\r ]*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromMilliseconds(250));

    public static ParityPlotReceipt RenderA3(Document document, ParityPlotRequest request)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(request);
        var dm = AcadApp.DocumentManager;
        Need(!dm.IsApplicationContext, "DOCUMENT_COMMAND_CONTEXT_REQUIRED");
        Need(ReferenceEquals(document, dm.MdiActiveDocument), "ACTIVE_DOCUMENT_MISMATCH");

        var stage = LocalAbsolute(request.StagingDirectory);
        EnsurePlainChain(stage, false, true);
        Need(!string.Equals(stage, Path.GetPathRoot(stage), StringComparison.OrdinalIgnoreCase),
            "VOLUME_ROOT_NOT_STAGING_DIRECTORY");
        var source = LocalAbsolute(request.SourceDwg);
        Need(IsBelow(stage, source), "SOURCE_OUTSIDE_STAGING");
        EnsurePlainChain(source, false, false);
        Need(string.Equals(Path.GetExtension(source), ".dwg", StringComparison.OrdinalIgnoreCase), "STAGED_DWG_REQUIRED");
        Need(string.Equals(source, LocalAbsolute(document.Name), StringComparison.OrdinalIgnoreCase),
            "ACTIVE_DWG_MISMATCH");
        Need(HexSha.IsMatch(request.SourceSha256 ?? ""), "EXPECTED_SOURCE_SHA256_REQUIRED");
        var expectedSha = request.SourceSha256!.ToUpperInvariant();
        Need(!string.IsNullOrWhiteSpace(request.Layout), "EXPECTED_LAYOUT_REQUIRED");
        Need(!string.IsNullOrWhiteSpace(request.Media), "EXPECTED_CANONICAL_MEDIA_REQUIRED");
        Need(request.StyleSheet is not null && (request.StyleSheet.Length == 0 ||
            IsLeaf(request.StyleSheet) && (request.StyleSheet.EndsWith(".ctb", StringComparison.OrdinalIgnoreCase) ||
            request.StyleSheet.EndsWith(".stb", StringComparison.OrdinalIgnoreCase))), "EXPECTED_STYLE_SHEET_NAME_INVALID");
        Need(NativePdfDevice.IsMatch(request.Device ?? ""), "APPROVED_AUTOCAD_PDF_PC3_REQUIRED");
        var pdfName = request.OutputFileName ?? "";
        Need(IsLeaf(pdfName) && PdfName.IsMatch(pdfName) && !ReservedName.IsMatch(pdfName), "INVALID_DESTINATION_PDF_LEAF");
        var output = Path.Combine(stage, pdfName);
        EnsurePlainChain(output, true, false);
        Need(!EntryExists(output), "OUTPUT_EXISTS_NO_OVERWRITE");

        Need(GetSysInt("BLOCKEDITOR") == 0, "BLOCK_EDITOR_ACTIVE");
        Need(GetSysInt("DBMOD") == 0, "UNSAVED_DWG");
        Need(GetSysInt("TILEMODE") == 0 && GetSysInt("CVPORT") == 1, "ACTIVE_PAPER_VIEWPORT_REQUIRED");
        Need((GetSysInt("BACKGROUNDPLOT") & 1) == 0, "FOREGROUND_PLOTTING_REQUIRED");
        Need(PlotFactory.ProcessPlotState == ProcessPlotState.NotPlotting, "PLOT_ALREADY_IN_PROGRESS");
        var before = HashFile(source);
        Need(Equal(before, expectedSha), "SOURCE_SHA256_MISMATCH");

        var manager = LayoutManager.Current;
        var current = manager.CurrentLayout;
        Need(Equal(current, request.Layout), "ACTIVE_LAYOUT_MISMATCH");
        var layoutId = manager.GetLayoutId(current);
        var db = document.Database;
        using var tx = db.TransactionManager.StartOpenCloseTransaction();
        var law = (Layout)tx.GetObject(layoutId, OpenMode.ForRead);
        Need(!law.ModelType && Equal(law.LayoutName, request.Layout), "EXPECTED_PAPER_LAYOUT_REQUIRED");
        var original = GateSettings(law, request, "CONFIGURED");
        if (original.Style.Length != 0)
            Need(PlotSettingsValidator.Current.GetPlotStyleSheetList().Cast<string>().Any(x => Equal(x, original.Style)),
                "REQUESTED_PLOT_STYLE_NOT_INSTALLED");

        using var plotInfo = new PlotInfo { Layout = layoutId };
        // Let the PC3 driver resolve its media list. Reject substitutions below before starting the engine.
        using var validator = new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled };
        validator.Validate(plotInfo);
        var settings = plotInfo.ValidatedSettings;
        Need(settings is not null, "NO_VALIDATED_PLOT_SETTINGS");
        var validated = GateSettings(settings!, request, "VALIDATED");
        Need(Equal(original.Device, validated.Device) && Equal(original.Media, validated.Media)
            && Equal(original.Style, validated.Style) && original.Width == validated.Width
            && original.Height == validated.Height && original.Rotation == validated.Rotation,
            "VALIDATION_SUBSTITUTED_PLOT_SETUP");
        var scale = settings!.CustomPrintScale;
        Need(scale.Denominator > 0 && Math.Abs(scale.Numerator / scale.Denominator - 1.0) < 1e-8,
            "A3_LAYOUT_SCALE_MUST_BE_ONE_TO_ONE");

        var scratch = Path.Combine(stage, "CCPlot-" + Guid.NewGuid().ToString("N"));
        Need(!EntryExists(scratch), "PRIVATE_PLOT_PATH_COLLISION");
        Directory.CreateDirectory(scratch);
        try
        {
            EnsurePlainChain(scratch, false, true);
            Need(PlotFactory.ProcessPlotState == ProcessPlotState.NotPlotting, "PLOT_ALREADY_IN_PROGRESS");
            // Explicitly target one private file. Some plot drivers append the format suffix.
            var privateBase = Path.Combine(scratch, "sheet.pdf");
            NativePlot(plotInfo, source, privateBase);
            var file = FindSingleNativeResult(scratch);
            if (Equal(request.Device, "DWG To PDF.pc3"))
                PdfCatalog.NormalizeScratch(file);
            var inspected = InspectPdfBytes(file);
            Need(ReferenceEquals(document, dm.MdiActiveDocument) && Equal(manager.CurrentLayout, current),
                "ACTIVE_DOCUMENT_OR_LAYOUT_CHANGED");
            Need(GetSysInt("DBMOD") == 0, "DRAWING_STATE_CHANGED_DURING_PLOT");
            EnsurePlainChain(source, false, false);
            Need(Equal(HashFile(source), before), "SOURCE_CHANGED_DURING_PLOT");
            EnsurePlainChain(scratch, false, true);
            EnsurePlainChain(output, true, false);
            Need(!EntryExists(output), "OUTPUT_EXISTS_NO_OVERWRITE");
            File.Move(file, output, overwrite: false);
            EnsurePlainChain(output, false, false);
            var final = InspectPdfBytes(output);
            Need(final == inspected, "PUBLISHED_PDF_MISMATCH_MANUAL_RECONCILIATION_REQUIRED");
            return new ParityPlotReceipt("PLOTTED_A3_PENDING_VISUAL_QA", "AutoCAD .NET PlotEngine",
                Convert.ToString(AcadApp.GetSystemVariable("ACADVER"), CultureInfo.InvariantCulture) ?? "",
                source, before, current, validated.Device, validated.Media, validated.Style, validated.Rotation.ToString(),
                validated.Width, validated.Height, output, final.Bytes, final.Sha256,
                "PDF_HEADER_EOF_STARTXREF_CHECKED_NOT_FULL_PARSE", DateTimeOffset.UtcNow,
                "HOLD_PENDING_PDF_PAGE_SIZE_TITLEBOX_VIEWPORT_XREF_SCALE_READBACK",
                "HOLD_NOT_AN_ISSUE_APPROVAL");
        }
        finally { TryCleanKnownScratch(scratch); }
    }

    private static void NativePlot(PlotInfo plotInfo, string source, string privateOutput)
    {
        using var engine = PlotFactory.CreatePublishEngine();
        using var pageInfo = new PlotPageInfo();
        // Dispose native engine on failure; do not publish any partial graphics.
        engine.BeginPlot(null!, null);
        engine.BeginDocument(plotInfo, source, null, 1, true, privateOutput);
        engine.BeginPage(pageInfo, plotInfo, true, null);
        engine.BeginGenerateGraphics(null);
        engine.EndGenerateGraphics(null);
        engine.EndPage(null);
        engine.EndDocument(null);
        engine.EndPlot(null);
    }

    private static (string Device, string Media, string Style, PlotRotation Rotation, double Width, double Height)
        GateSettings(PlotSettings settings, ParityPlotRequest request, string prefix)
    {
        var device = settings.PlotConfigurationName ?? "";
        var media = settings.CanonicalMediaName ?? "";
        var style = settings.CurrentStyleSheet ?? "";
        Need(NativePdfDevice.IsMatch(device) && Equal(device, request.Device), prefix + "_PDF_PC3_MISMATCH");
        Need(Equal(media, request.Media), prefix + "_CANONICAL_MEDIA_MISMATCH");
        Need(Equal(style, request.StyleSheet), prefix + "_STYLE_SHEET_MISMATCH");
        Need(settings.PlotType == Autodesk.AutoCAD.DatabaseServices.PlotType.Layout, prefix + "_PLOT_AREA_NOT_LAYOUT");
        Need(settings.PlotPaperUnits == PlotPaperUnit.Millimeters, prefix + "_METRIC_PLOT_REQUIRED");
        var p = settings.PlotPaperSize;
        var paperNearA3 = Near(Math.Min(p.X, p.Y), 297) && Near(Math.Max(p.X, p.Y), 420);
        Need(paperNearA3, prefix + "_PAPER_NOT_ISO_A3");
        var r = settings.PlotRotation;
        var swap = r == PlotRotation.Degrees090 || r == PlotRotation.Degrees270;
        var width = swap ? p.Y : p.X;
        var height = swap ? p.X : p.Y;
        Need((width > height) == request.Landscape, prefix + "_ORIENTATION_MISMATCH");
        return (device, media, style, r, width, height);
    }

    private static string FindSingleNativeResult(string scratch)
    {
        var entries = Directory.GetFileSystemEntries(scratch);
        Need(entries.Length == 1 && KnownScratchLeaf(Path.GetFileName(entries[0])), "UNEXPECTED_OR_MISSING_NATIVE_OUTPUT");
        EnsurePlainChain(entries[0], false, false);
        return entries[0];
    }

    private static bool KnownScratchLeaf(string leaf) =>
        Equal(leaf, "sheet") || Equal(leaf, "sheet.pdf") || Equal(leaf, "sheet.pdf.pdf");

    private static void TryCleanKnownScratch(string scratch)
    {
        // Do not recursively remove a path, follow a link, or delete unknown spool artifacts.
        try
        {
            EnsurePlainChain(scratch, false, true);
            foreach (var f in Directory.GetFiles(scratch))
                if (KnownScratchLeaf(Path.GetFileName(f)))
                {
                    EnsurePlainChain(f, false, false);
                    File.Delete(f);
                }
            if (!Directory.EnumerateFileSystemEntries(scratch).Any())
                Directory.Delete(scratch, recursive: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { /* Scratch only; retain uncertain files for review, do not mask the actual plot failure. */ }
    }

    internal static (long Bytes, string Sha256) InspectPdfBytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Need(stream.Length >= 128, "SHORT_OR_MISSING_PDF");
        Span<byte> first = stackalloc byte[8];
        stream.ReadExactly(first);
        Need(first[..5].SequenceEqual("%PDF-"u8) && first[5] is >= (byte)'1' and <= (byte)'2' &&
            first[6] == (byte)'.' && first[7] is >= (byte)'0' and <= (byte)'9', "INVALID_PDF_HEADER");
        var tail = new byte[(int)Math.Min(16384, stream.Length)];
        stream.Position = stream.Length - tail.Length;
        stream.ReadExactly(tail);
        var m = PdfEnd.Match(Encoding.ASCII.GetString(tail));
        Need(m.Success && long.TryParse(m.Groups["offset"].Value, NumberStyles.None,
            CultureInfo.InvariantCulture, out var n) && n >= 8 && n < stream.Length, "INVALID_PDF_STARTXREF_OR_EOF");
        var offset = long.Parse(m.Groups["offset"].Value, CultureInfo.InvariantCulture);
        stream.Position = offset;
        // Classic xref table or an indirect object (xref stream) is an allowed candidate.
        var head = new byte[(int)Math.Min(64, stream.Length - offset)];
        stream.ReadExactly(head);
        var marker = Encoding.ASCII.GetString(head);
        Need(marker.StartsWith("xref", StringComparison.Ordinal) || Regex.IsMatch(marker,
            @"^\d+[\t\r\n ]+\d+[\t\r\n ]+obj(?:\s|<)", RegexOptions.CultureInvariant), "INVALID_PDF_XREF_TARGET");
        stream.Position = 0;
        return (stream.Length, Convert.ToHexString(SHA256.HashData(stream)));
    }

    private static string HashFile(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(f));
    }

    private static string LocalAbsolute(string raw)
    {
        Need(raw is { Length: >= 3 } && char.IsAsciiLetter(raw[0]) && raw[1] == ':' &&
            (raw[2] == '\\' || raw[2] == '/') && !raw.AsSpan(2).Contains(':'), "LOCAL_ABSOLUTE_DRIVE_PATH_REQUIRED");
        var parts = raw![3..].Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        Need(parts.All(p => p is not ("." or "..") && !p.EndsWith(' ') && !p.EndsWith('.') &&
            !p.Contains('~') && !ReservedName.IsMatch(p) &&
            p.IndexOfAny(Path.GetInvalidFileNameChars()) < 0), "UNSAFE_STAGING_PATH_COMPONENT");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
    }

    private static void EnsurePlainChain(string path, bool allowMissingLeaf, bool expectDirectory)
    {
        var first = true;
        for (string? p = path; p is not null; p = Path.GetDirectoryName(p))
        {
            FileAttributes attrs;
            try { attrs = File.GetAttributes(p); }
            catch (FileNotFoundException) when (first && allowMissingLeaf) { first = false; continue; }
            Need((attrs & FileAttributes.ReparsePoint) == 0, "SYMLINK_OR_REPARSE_POINT");
            Need(((attrs & FileAttributes.Directory) != 0) == (!first || expectDirectory), "UNEXPECTED_PATH_TYPE");
            first = false;
        }
    }

    private static bool EntryExists(string p)
    {
        try { _ = File.GetAttributes(p); return true; }
        catch (FileNotFoundException) { return false; }
    }

    private static bool IsLeaf(string s) => s.Length > 0 && !s.EndsWith(' ') && !s.EndsWith('.') &&
        s == Path.GetFileName(s) && s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    private static bool IsBelow(string root, string path) => path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    private static bool Near(double a, double b) => double.IsFinite(a) && Math.Abs(a - b) <= A3ToleranceMm;
    private static bool Equal(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static int GetSysInt(string n) => Convert.ToInt32(AcadApp.GetSystemVariable(n), CultureInfo.InvariantCulture);
    private static void Need(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
}


