using System.Drawing;
using System.Drawing.Imaging;
using ClosedXML.Excel;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Services;
using Xunit;

namespace TestProofStudio.Tests;

public sealed class ExcelRoundTripTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "TestProofTests_" + Guid.NewGuid().ToString("N"));

    public ExcelRoundTripTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* ignore */ }
    }

    [Fact]
    public void ImportAndRoundTripExport_PreservesClientFormulasAndEmbedsEvidence()
    {
        var sourcePath = Path.Combine(_tempDir, "Client_UAT.xlsx");
        SampleWorkbookGenerator.CreateSampleWorkbook(sourcePath);

        var excel = new ExcelWorkbookService();
        var sheets = excel.InspectWorkbook(sourcePath);
        Assert.Single(sheets);
        var preview = sheets[0];
        Assert.Equal(3, preview.DetectedHeaderRow);
        Assert.True(preview.SuggestedMapping.TestCaseIdColumn > 0);
        Assert.True(preview.SuggestedMapping.StepDescriptionColumn > 0);
        Assert.True(preview.SuggestedMapping.StatusColumn > 0);

        var session = new TestSession
        {
            Id = "sess-01",
            Name = "SAP OTC UAT",
            ClientName = "Northwind",
            EnvironmentName = "QAS-200",
            TesterId = "qa.lead",
            SourceWorkbookPath = sourcePath
        };

        var items = excel.ImportTestCases(sourcePath, preview.SuggestedMapping, session.Id, session.TesterId);
        Assert.Equal(7, items.Count);
        Assert.Equal("OTC-001", items[0].TestCaseId);

        // Create sample screenshot
        var rawImg = Path.Combine(_tempDir, "shot1.png");
        using (var bmp = new Bitmap(320, 200))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Navy);
            bmp.Save(rawImg, ImageFormat.Png);
        }

        items[0].Status = TestStatus.Pass;
        items[0].ActualResult = "VA01 opened cleanly";
        items[0].ExecutedAt = DateTimeOffset.UtcNow;
        items[0].Captures.Add(new ScreenshotCapture
        {
            Id = "cap-1",
            TestCaseItemId = items[0].Id,
            SequenceOrder = 1,
            EvidenceCode = "EV-001",
            RawImagePath = rawImg,
            AnnotatedImagePath = rawImg,
            WindowTitle = "SAP Fiori - VA01",
            TesterId = "qa.lead"
        });

        items[1].Status = TestStatus.Fail;
        items[1].ActualResult = "Pricing condition PR00 missing";
        items[1].Notes = "Defect #402";
        items[1].ExecutedAt = DateTimeOffset.UtcNow;

        var exportedPath = Path.Combine(_tempDir, "Client_UAT_Filled.xlsx");
        excel.ExportRoundTripWorkbook(
            sourcePath,
            exportedPath,
            session,
            preview.SuggestedMapping,
            items,
            new Dictionary<string, string> { ["cap-1"] = rawImg });

        Assert.True(File.Exists(exportedPath));

        using var outWb = new XLWorkbook(exportedPath);
        var mainWs = outWb.Worksheet("SAP_OTC_UAT");
        Assert.Equal("Pass", mainWs.Cell(4, preview.SuggestedMapping.StatusColumn).GetString());
        Assert.Equal("Fail", mainWs.Cell(5, preview.SuggestedMapping.StatusColumn).GetString());
        Assert.Equal("Defect #402", mainWs.Cell(5, preview.SuggestedMapping.NotesColumn).GetString());
        Assert.Equal("EV-001", mainWs.Cell(4, preview.SuggestedMapping.EvidenceRefColumn).GetString());
        Assert.True(mainWs.Cell(4, preview.SuggestedMapping.EvidenceRefColumn).HasHyperlink);

        // Original formula preserved
        Assert.Contains("COUNTIF", mainWs.Cell(12, 7).FormulaA1, StringComparison.OrdinalIgnoreCase);

        // Evidence sheet created with embedded picture
        Assert.True(outWb.Worksheets.Contains("TestProof Evidence"));
        var evSheet = outWb.Worksheet("TestProof Evidence");
        Assert.Single(evSheet.Pictures);
        Assert.Equal("EV-001", evSheet.Cell(5, 1).GetString());
    }

    [Fact]
    public void ExportRoundTripWorkbook_PreservesInputSheetsWithEvidenceSheetNames()
    {
        var sourcePath = Path.Combine(_tempDir, "Client_UAT.xlsx");
        using (var workbook = new XLWorkbook())
        {
            var sourceSheet = workbook.Worksheets.Add("TestProof Evidence");
            sourceSheet.Cell("A1").Value = "Test Case ID";
            sourceSheet.Cell("B1").Value = "Status";
            sourceSheet.Cell("C1").Value = "Evidence Ref";
            sourceSheet.Cell("A2").Value = "TC-001";
            var summarySheet = workbook.Worksheets.Add("TestProof Evidence 2");
            summarySheet.Cell("A1").FormulaA1 = "'TestProof Evidence'!A2";
            workbook.SaveAs(sourcePath);
        }

        var excel = new ExcelWorkbookService();
        var session = new TestSession { Name = "Client UAT" };
        var mapping = excel.InspectWorkbook(sourcePath)[0].SuggestedMapping;
        var items = excel.ImportTestCases(sourcePath, mapping, session.Id, session.TesterId);
        var item = Assert.Single(items);
        item.Status = TestStatus.Pass;
        item.Captures.Add(new ScreenshotCapture { EvidenceCode = "EV-001" });

        var exportedPath = Path.Combine(_tempDir, "Client_UAT_Filled.xlsx");
        excel.ExportRoundTripWorkbook(sourcePath, exportedPath, session, mapping, items,
            new Dictionary<string, string>());

        using var exported = new XLWorkbook(exportedPath);
        var outputSheet = exported.Worksheet("TestProof Evidence");
        Assert.Equal("TC-001", outputSheet.Cell("A2").GetString());
        Assert.Equal("Pass", outputSheet.Cell("B2").GetString());
        Assert.Equal("'TestProof Evidence 3'!A5", outputSheet.Cell("C2").GetHyperlink().InternalAddress);
        Assert.Equal("'TestProof Evidence'!A2", exported.Worksheet("TestProof Evidence 2").Cell("A1").FormulaA1);
        Assert.Equal("EV-001", exported.Worksheet("TestProof Evidence 3").Cell("A5").GetString());
    }
}
