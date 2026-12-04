using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using TestProofStudio.Core.Models;

namespace TestProofStudio.Core.Services;

public sealed class EvidencePackageService
{
    private readonly AnnotationRenderer _renderer = new();
    private readonly ExcelWorkbookService _excel = new();
    private readonly WordReportService _word = new();
    private readonly PdfReportService _pdf = new();

    public ExportResult ExportSession(
        TestSession session,
        ColumnMapping mapping,
        IReadOnlyList<TestCaseItem> allTestCases,
        LicenseInfo license,
        ExportOptions options)
    {
        Directory.CreateDirectory(options.OutputDirectory);

        var itemsToExport = TrialAndLicenseService.ApplyTrialExportCap(license, allTestCases, out var wasTrialCapped);
        var baseName = SanitizeFileName(string.IsNullOrWhiteSpace(options.BaseFileName) ? session.Name : options.BaseFileName);

        var renderedDir = Path.Combine(Path.GetTempPath(), "TestProofStudio_Export", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(renderedDir);

        try
        {
            var renderedPaths = new Dictionary<string, string>(StringComparer.Ordinal);
            var renderedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var screenshotCount = 0;

            foreach (var tc in itemsToExport)
            {
                foreach (var cap in tc.Captures)
                {
                    if (!File.Exists(cap.RawImagePath))
                    {
                        throw new FileNotFoundException(
                            $"Source image for screenshot {cap.EvidenceCode} on {tc.TestCaseId}, step {tc.StepNumber}, is missing. Restore the image or remove the capture before exporting.",
                            cap.RawImagePath);
                    }

                    var fileStem = $"{SanitizeFileName(cap.EvidenceCode)}_{SanitizeFileName(tc.TestCaseId)}_Step{SanitizeFileName(tc.StepNumber)}";
                    var fileName = $"{fileStem}.png";
                    for (var suffix = 2; !renderedFileNames.Add(fileName); suffix++)
                    {
                        fileName = $"{fileStem}_{suffix}.png";
                    }

                    var outImg = Path.Combine(renderedDir, fileName);
                    _renderer.RenderToFile(cap, options.StampMetadataFooter, outImg);
                    renderedPaths[cap.Id] = outImg;
                    screenshotCount++;
                }
            }

            string? excelPath = null;
            if (options.ExportExcelWorkbook)
            {
                var workbookSource = !string.IsNullOrWhiteSpace(session.WorkingWorkbookPath) && File.Exists(session.WorkingWorkbookPath)
                    ? session.WorkingWorkbookPath
                    : session.SourceWorkbookPath;

                if (!string.IsNullOrWhiteSpace(workbookSource) && File.Exists(workbookSource))
                {
                    excelPath = Path.Combine(options.OutputDirectory, $"{baseName}_Filled.xlsx");
                    _excel.ExportRoundTripWorkbook(workbookSource, excelPath, session, mapping, itemsToExport, renderedPaths);
                }
            }

            string? pdfPath = null;
            if (options.ExportPdfReport)
            {
                pdfPath = Path.Combine(options.OutputDirectory, $"{baseName}_EvidencePack.pdf");
                _pdf.ExportReport(pdfPath, session, itemsToExport, renderedPaths, options.IncludeNotRunStepsInReport);
            }

            string? wordPath = null;
            if (options.ExportWordReport)
            {
                wordPath = Path.Combine(options.OutputDirectory, $"{baseName}_EvidencePack.docx");
                _word.ExportReport(wordPath, session, itemsToExport, renderedPaths, options.IncludeNotRunStepsInReport);
            }

            string? zipPath = null;
            if (options.ExportEvidenceZip)
            {
                zipPath = Path.Combine(options.OutputDirectory, $"{baseName}_EvidenceBundle.zip");
                CreateEvidenceZip(zipPath, session, itemsToExport, renderedPaths, excelPath, pdfPath, wordPath);
            }

            return new ExportResult
            {
                ExcelWorkbookPath = excelPath,
                PdfReportPath = pdfPath,
                WordReportPath = wordPath,
                EvidenceZipPath = zipPath,
                ExportedTestCaseCount = itemsToExport.Count,
                ExportedScreenshotCount = screenshotCount,
                WasTrialCapped = wasTrialCapped
            };
        }
        finally
        {
            try { Directory.Delete(renderedDir, recursive: true); } catch { /* ignore temp cleanup */ }
        }
    }

    private static void CreateEvidenceZip(
        string zipPath,
        TestSession session,
        IReadOnlyList<TestCaseItem> items,
        IReadOnlyDictionary<string, string> renderedPaths,
        string? excelPath,
        string? pdfPath,
        string? wordPath)
    {
        if (File.Exists(zipPath))
        {
            File.Delete(zipPath);
        }

        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);

        if (!string.IsNullOrWhiteSpace(excelPath) && File.Exists(excelPath))
        {
            archive.CreateEntryFromFile(excelPath, Path.GetFileName(excelPath));
        }

        if (!string.IsNullOrWhiteSpace(pdfPath) && File.Exists(pdfPath))
        {
            archive.CreateEntryFromFile(pdfPath, Path.GetFileName(pdfPath));
        }

        if (!string.IsNullOrWhiteSpace(wordPath) && File.Exists(wordPath))
        {
            archive.CreateEntryFromFile(wordPath, Path.GetFileName(wordPath));
        }

        var manifestCaptures = new List<object>();
        foreach (var tc in items)
        {
            foreach (var cap in tc.Captures)
            {
                if (!renderedPaths.TryGetValue(cap.Id, out var imgPath) || !File.Exists(imgPath))
                {
                    continue;
                }

                var folder = SanitizeFileName(tc.TestCaseId);
                var entryName = $"screenshots/{folder}/{Path.GetFileName(imgPath)}";
                archive.CreateEntryFromFile(imgPath, entryName);

                var bytes = File.ReadAllBytes(imgPath);
                var renderedSha = Convert.ToHexString(SHA256.HashData(bytes));
                manifestCaptures.Add(new
                {
                    cap.EvidenceCode,
                    tc.TestCaseId,
                    tc.StepNumber,
                    StatusCode = tc.Status.ToInvariantString(),
                    Status = tc.Status.ToDisplayString(),
                    cap.CapturedAt,
                    cap.WindowTitle,
                    cap.ProcessName,
                    cap.TesterId,
                    RawSha256 = cap.Sha256Hash,
                    RenderedSha256 = renderedSha,
                    ArchivePath = entryName
                });
            }
        }

        var manifest = new
        {
            GeneratedBy = "TestProof Studio 1.0",
            OfflineMode = true,
            SessionId = session.Id,
            session.Name,
            session.ClientName,
            session.EnvironmentName,
            session.TesterId,
            ExportedAt = DateTimeOffset.UtcNow,
            TotalTestCases = items.Count,
            Pass = items.Count(t => t.Status == TestStatus.Pass),
            Fail = items.Count(t => t.Status == TestStatus.Fail),
            Blocked = items.Count(t => t.Status == TestStatus.Blocked),
            NotRun = items.Count(t => t.Status == TestStatus.NotRun),
            Captures = manifestCaptures
        };

        var manifestEntry = archive.CreateEntry("manifest.json");
        using var entryStream = manifestEntry.Open();
        JsonSerializer.Serialize(entryStream, manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "Item" : cleaned;
    }
}
