using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Services;
using Xunit;

namespace TestProofStudio.Tests;

public sealed class AnnotationAndExportTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "TestProofExport_" + Guid.NewGuid().ToString("N"));

    public AnnotationAndExportTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* ignore */ }
    }

    [Fact]
    public void AnnotationRenderer_AppliesRedactBlurAndMetadataFooter()
    {
        var rawPath = Path.Combine(_tempDir, "raw.png");
        using (var bmp = new Bitmap(800, 450))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            using var brush = new SolidBrush(Color.Crimson);
            g.FillRectangle(brush, 50, 50, 120, 60);
            bmp.Save(rawPath, ImageFormat.Png);
        }

        var elements = new List<AnnotationElement>
        {
            new() { ToolType = AnnotationToolType.Blur, X1 = 40, Y1 = 40, X2 = 180, Y2 = 120, BlurRadius = 12 },
            new() { ToolType = AnnotationToolType.Redact, X1 = 220, Y1 = 50, X2 = 400, Y2 = 110 },
            new() { ToolType = AnnotationToolType.Arrow, X1 = 100, Y1 = 200, X2 = 300, Y2 = 250, ColorHex = "#EF4444", StrokeThickness = 4 },
            new() { ToolType = AnnotationToolType.StepBadge, X1 = 420, Y1 = 220, BadgeNumber = 1, ColorHex = "#38BDF8" },
            new() { ToolType = AnnotationToolType.Text, X1 = 460, Y1 = 210, Text = "Check Net Total", ColorHex = "#10B981" }
        };

        var capture = new ScreenshotCapture
        {
            Id = "cap-render",
            EvidenceCode = "EV-001",
            RawImagePath = rawPath,
            AnnotatedImagePath = Path.Combine(_tempDir, "annotated.png"),
            WindowTitle = "SAP S/4HANA",
            TesterId = "qa.consultant",
            AnnotationsJson = AnnotationRenderer.SerializeAnnotations(elements)
        };

        var renderer = new AnnotationRenderer();
        renderer.RenderToFile(capture, stampMetadataFooter: true);

        Assert.True(File.Exists(capture.AnnotatedImagePath));
        using var resultBmp = new Bitmap(capture.AnnotatedImagePath);
        Assert.Equal(800, resultBmp.Width);
        Assert.Equal(450 + 34, resultBmp.Height);

        // Redact box center should be dark #0F172A
        var redactedPixel = resultBmp.GetPixel(230, 60);
        Assert.Equal(15, redactedPixel.R);
        Assert.Equal(23, redactedPixel.G);
        Assert.Equal(42, redactedPixel.B);
    }

    [Fact]
    public void EvidencePackageService_GeneratesExcelPdfWordAndZipBundle()
    {
        var wbPath = Path.Combine(_tempDir, "Sample.xlsx");
        SampleWorkbookGenerator.CreateSampleWorkbook(wbPath);
        var excelSvc = new ExcelWorkbookService();
        var preview = excelSvc.InspectWorkbook(wbPath)[0];

        var session = new TestSession
        {
            Id = "s-exp",
            Name = "SAP Export Verification",
            ClientName = "Contoso",
            EnvironmentName = "QAS",
            TesterId = "pshenoy",
            SourceWorkbookPath = wbPath,
            WorkingWorkbookPath = wbPath
        };

        var items = excelSvc.ImportTestCases(wbPath, preview.SuggestedMapping, session.Id, session.TesterId);
        var rawPath = Path.Combine(_tempDir, "shot.png");
        using (var bmp = new Bitmap(640, 360))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.SlateBlue);
            bmp.Save(rawPath, ImageFormat.Png);
        }

        items[0].Status = TestStatus.Pass;
        items[0].ActualResult = "Order 4000192 saved";
        items[0].ExecutedAt = DateTimeOffset.UtcNow;
        items[0].Captures.Add(new ScreenshotCapture
        {
            Id = "c1",
            TestCaseItemId = items[0].Id,
            SequenceOrder = 1,
            EvidenceCode = "EV-001",
            RawImagePath = rawPath,
            AnnotatedImagePath = Path.Combine(_tempDir, "shot_ann.png"),
            WindowTitle = "VA01 - Create Sales Order",
            TesterId = "pshenoy",
            Sha256Hash = "DEAD"
        });

        var outDir = Path.Combine(_tempDir, "output");
        var pkg = new EvidencePackageService();
        var result = pkg.ExportSession(
            session,
            preview.SuggestedMapping,
            items,
            new LicenseInfo(),
            new ExportOptions
            {
                OutputDirectory = outDir,
                BaseFileName = "Contoso_UAT",
                ExportExcelWorkbook = true,
                ExportPdfReport = true,
                ExportWordReport = true,
                ExportEvidenceZip = true,
                StampMetadataFooter = true,
                IncludeNotRunStepsInReport = true,
                OpenOutputFolderWhenDone = false
            });

        Assert.False(result.WasTrialCapped);
        Assert.Equal(7, result.ExportedTestCaseCount);
        Assert.Equal(1, result.ExportedScreenshotCount);
        Assert.True(File.Exists(result.ExcelWorkbookPath));
        Assert.True(File.Exists(result.PdfReportPath));
        Assert.True(File.Exists(result.WordReportPath));
        Assert.True(File.Exists(result.EvidenceZipPath));

        // Verify PDF header
        var pdfBytes = File.ReadAllBytes(result.PdfReportPath!);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 8));

        // Verify ZIP contains manifest.json + reports + screenshot
        using var zip = ZipFile.OpenRead(result.EvidenceZipPath!);
        Assert.NotNull(zip.GetEntry("manifest.json"));
        Assert.NotNull(zip.GetEntry("Contoso_UAT_Filled.xlsx"));
        Assert.NotNull(zip.GetEntry("Contoso_UAT_EvidencePack.pdf"));
        Assert.NotNull(zip.GetEntry("Contoso_UAT_EvidencePack.docx"));

        using var ms = zip.GetEntry("manifest.json")!.Open();
        using var doc = JsonDocument.Parse(ms);
        Assert.True(doc.RootElement.GetProperty("offlineMode").GetBoolean());
        Assert.Equal(1, doc.RootElement.GetProperty("captures").GetArrayLength());
    }

    [Fact]
    public void EvidencePackageService_PreservesDistinctImagesWithDuplicateEvidenceCodes()
    {
        var colors = new[] { Color.Navy, Color.Crimson };
        var item = new TestCaseItem { TestCaseId = "TC-001", StepNumber = "1" };
        for (var index = 0; index < colors.Length; index++)
        {
            var rawPath = Path.Combine(_tempDir, $"capture{index}.png");
            using var image = new Bitmap(32, 16);
            using var graphics = Graphics.FromImage(image);
            graphics.Clear(colors[index]);
            image.Save(rawPath, ImageFormat.Png);

            item.Captures.Add(new ScreenshotCapture
            {
                SequenceOrder = index + 1,
                EvidenceCode = "EV-002",
                RawImagePath = rawPath
            });
        }

        var result = new EvidencePackageService().ExportSession(
            new TestSession { Name = "Duplicate evidence" },
            new ColumnMapping(),
            [item],
            new LicenseInfo(),
            new ExportOptions
            {
                OutputDirectory = _tempDir,
                ExportExcelWorkbook = false,
                ExportPdfReport = false,
                ExportWordReport = false,
                StampMetadataFooter = false
            });

        Assert.Equal(2, result.ExportedScreenshotCount);
        using var archive = ZipFile.OpenRead(result.EvidenceZipPath!);
        using var manifest = JsonDocument.Parse(archive.GetEntry("manifest.json")!.Open());
        var captures = manifest.RootElement.GetProperty("captures");
        Assert.Equal(2, captures.GetArrayLength());

        var paths = captures.EnumerateArray().Select(capture => capture.GetProperty("archivePath").GetString()).ToArray();
        Assert.Equal("screenshots/TC-001/EV-002_TC-001_Step1.png", paths[0]);
        Assert.NotEqual(paths[0], paths[1]);

        for (var index = 0; index < colors.Length; index++)
        {
            using var entry = archive.GetEntry(paths[index]!)!.Open();
            using var imageStream = new MemoryStream();
            entry.CopyTo(imageStream);
            Assert.Equal(captures[index].GetProperty("renderedSha256").GetString(),
                Convert.ToHexString(SHA256.HashData(imageStream.ToArray())));

            imageStream.Position = 0;
            using var image = new Bitmap(imageStream);
            Assert.Equal(colors[index].ToArgb(), image.GetPixel(10, 8).ToArgb());
        }
    }

    [Fact]
    public void EvidencePackageService_RejectsMissingScreenshotsBeforeWritingExports()
    {
        var item = new TestCaseItem { TestCaseId = "TC-001", StepNumber = "1" };
        var missingPath = Path.Combine(_tempDir, "missing.png");
        item.Captures.Add(new ScreenshotCapture { EvidenceCode = "EV-001", RawImagePath = missingPath });
        var session = new TestSession { Name = "Missing evidence" };
        var bundlePath = Path.Combine(_tempDir, $"{session.Name}_EvidenceBundle.zip");
        File.WriteAllText(bundlePath, "previous export");

        var exception = Assert.Throws<FileNotFoundException>(() => new EvidencePackageService().ExportSession(
            session,
            new ColumnMapping(),
            [item],
            new LicenseInfo(),
            new ExportOptions
            {
                OutputDirectory = _tempDir,
                ExportExcelWorkbook = false,
                ExportPdfReport = false,
                ExportWordReport = false
            }));

        Assert.Equal(missingPath, exception.FileName);
        Assert.Contains("EV-001", exception.Message);
        Assert.Equal("previous export", File.ReadAllText(bundlePath));
    }
}
