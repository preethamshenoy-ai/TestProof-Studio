using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.Core.Services;

public sealed class WordReportService
{
    public string ExportReport(
        string destinationPath,
        TestSession session,
        IReadOnlyList<TestCaseItem> testCases,
        IReadOnlyDictionary<string, string> renderedScreenshotPaths,
        bool includeNotRun)
    {
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (File.Exists(destinationPath))
        {
            File.Delete(destinationPath);
        }

        var items = includeNotRun
            ? testCases
            : testCases.Where(t => t.Status != TestStatus.NotRun || t.Captures.Count > 0).ToList();

        var uiCulture = CultureInfo.CurrentUICulture;

        using var doc = WordprocessingDocument.Create(destinationPath, WordprocessingDocumentType.Document);
        var mainPart = doc.AddMainDocumentPart();
        mainPart.Document = new Document(new Body());
        var body = mainPart.Document.Body!;

        // Page margins (0.65 in)
        body.Append(new SectionProperties(new PageMargin
        {
            Top = 936,
            Bottom = 936,
            Left = 936,
            Right = 936
        }));

        // Title & Subtitle
        body.Append(CreateHeadingParagraph(Strings.Get("ReportBannerTitle"), "28", "0F172A", bold: true, spaceAfter: 60));
        body.Append(CreateHeadingParagraph(session.Name, "18", "1E293B", bold: true, spaceAfter: 160));

        // Session Metadata Table
        body.Append(CreateKeyValueTable(
        [
            (Strings.Get("ReportClientOrg"), string.IsNullOrWhiteSpace(session.ClientName) ? "N/A" : session.ClientName),
            (Strings.Get("ImportEnvironment"), session.EnvironmentName),
            (Strings.Get("ImportTesterId"), session.TesterId),
            (Strings.Get("ReportSourceWorkbook"), string.IsNullOrWhiteSpace(session.SourceWorkbookPath) ? Strings.Get("ReportManualSession") : Path.GetFileName(session.SourceWorkbookPath)),
            (Strings.Get("ReportGenerated"), DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture))
        ]));

        body.Append(CreateSpacer(160));

        // KPI Summary
        var passCount = testCases.Count(t => t.Status == TestStatus.Pass);
        var failCount = testCases.Count(t => t.Status == TestStatus.Fail);
        var blockedCount = testCases.Count(t => t.Status == TestStatus.Blocked);
        var notRunCount = testCases.Count(t => t.Status == TestStatus.NotRun);
        var captureCount = testCases.Sum(t => t.Captures.Count);

        body.Append(CreateHeadingParagraph(Strings.Get("ReportExecutionSummary"), "14", "0F172A", bold: true, spaceAfter: 80));
        body.Append(CreateSummaryKpiTable(testCases.Count, passCount, failCount, blockedCount, notRunCount, captureCount, uiCulture));
        body.Append(CreateSpacer(200));

        // Step-by-step Evidence
        body.Append(CreateHeadingParagraph(Strings.Get("ReportDetailedStepEvidence"), "14", "0F172A", bold: true, spaceAfter: 100));

        uint imageCounter = 1;
        foreach (var tc in items)
        {
            var statusLabel = tc.Status.ToDisplayString(uiCulture);
            var statusColor = tc.Status switch
            {
                TestStatus.Pass => "166534",
                TestStatus.Fail => "991B1B",
                TestStatus.Blocked => "92400E",
                _ => "475569"
            };

            body.Append(CreateStepHeaderParagraph($"{tc.TestCaseId} • {Strings.Get("ColStepNo")} {tc.StepNumber} — {tc.Title}", statusLabel, statusColor, uiCulture));
            body.Append(CreateKeyValueTable(
            [
                (Strings.Get("LabelStepAction"), string.IsNullOrWhiteSpace(tc.StepDescription) ? "—" : tc.StepDescription),
                (Strings.Get("LabelExpectedResult"), string.IsNullOrWhiteSpace(tc.ExpectedResult) ? "—" : tc.ExpectedResult),
                (Strings.Get("LabelActualResult"), string.IsNullOrWhiteSpace(tc.ActualResult) ? "—" : tc.ActualResult),
                (Strings.Get("ColNotes"), string.IsNullOrWhiteSpace(tc.Notes) ? "—" : tc.Notes),
                (Strings.Get("ExcelExecutedAtCol"), tc.ExecutedAt.HasValue
                    ? $"{tc.ExecutedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} ({(string.IsNullOrWhiteSpace(tc.TesterId) ? session.TesterId : tc.TesterId)})"
                    : Strings.Get("NotExecuted"))
            ]));

            foreach (var cap in tc.Captures.OrderBy(c => c.SequenceOrder))
            {
                body.Append(CreateParagraph(
                    $"{cap.EvidenceCode}  |  {cap.CapturedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}  |  {Strings.Get("RendererWindowPrefix")}: {cap.WindowTitle}  |  {Strings.Get("RendererTesterPrefix")}: {cap.TesterId}",
                    "9", "475569", italic: true, spaceBefore: 100, spaceAfter: 40));

                if (renderedScreenshotPaths.TryGetValue(cap.Id, out var imgPath) && File.Exists(imgPath))
                {
                    AddEmbeddedImage(mainPart, body, imgPath, cap.EvidenceCode, imageCounter++);
                }
            }

            body.Append(CreateSpacer(140));
        }

        // Formal Sign-Off Block
        body.Append(CreateHeadingParagraph(Strings.Get("ReportSignOffTitle"), "14", "0F172A", bold: true, spaceAfter: 80));
        body.Append(CreateKeyValueTable(
        [
            (Strings.Get("ReportReviewedBy"), "__________________________________________"),
            (Strings.Get("ReportRoleTitle"), "__________________________________________"),
            (Strings.Get("ReportSignOffDate"), "__________________________________________"),
            (Strings.Get("ReportHashAudit"), Strings.Get("ReportHashAuditNote"))
        ]));

        mainPart.Document.Save();
        return destinationPath;
    }

    private static RunFonts CreateRunFonts() => new()
    {
        Ascii = "Segoe UI",
        HighAnsi = "Segoe UI",
        ComplexScript = "Segoe UI",
        EastAsia = "Yu Gothic UI"
    };

    private static Paragraph CreateHeadingParagraph(string text, string halfPoints, string hexColor, bool bold, int spaceAfter)
        => CreateParagraph(text, halfPoints, hexColor, bold: bold, spaceAfter: spaceAfter);

    private static Paragraph CreateParagraph(
        string text,
        string fontSizeHalfPoints,
        string hexColor,
        bool bold = false,
        bool italic = false,
        int spaceBefore = 0,
        int spaceAfter = 60)
    {
        var runProps = new RunProperties(
            CreateRunFonts(),
            new FontSize { Val = fontSizeHalfPoints },
            new Color { Val = hexColor });
        if (bold) runProps.Append(new Bold());
        if (italic) runProps.Append(new Italic());

        return new Paragraph(
            new ParagraphProperties(new SpacingBetweenLines
            {
                Before = spaceBefore.ToString(CultureInfo.InvariantCulture),
                After = spaceAfter.ToString(CultureInfo.InvariantCulture)
            }),
            new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static Paragraph CreateStepHeaderParagraph(string title, string statusLabel, string statusHex, CultureInfo uiCulture)
    {
        var pProps = new ParagraphProperties(
            new SpacingBetweenLines { Before = "140", After = "60" },
            new Shading { Val = ShadingPatternValues.Clear, Fill = "F1F5F9" });

        var titleRun = new Run(
            new RunProperties(
                CreateRunFonts(),
                new FontSize { Val = "22" },
                new Bold(),
                new Color { Val = "0F172A" }),
            new Text($" {title}   ") { Space = SpaceProcessingModeValues.Preserve });

        var statusRun = new Run(
            new RunProperties(
                CreateRunFonts(),
                new FontSize { Val = "20" },
                new Bold(),
                new Color { Val = statusHex }),
            new Text($"[{statusLabel.ToUpper(uiCulture)}]") { Space = SpaceProcessingModeValues.Preserve });

        return new Paragraph(pProps, titleRun, statusRun);
    }

    private static Paragraph CreateSpacer(int after) =>
        new(new ParagraphProperties(new SpacingBetweenLines
        {
            Before = "0",
            After = after.ToString(CultureInfo.InvariantCulture)
        }));

    private static Table CreateKeyValueTable(IReadOnlyList<(string Key, string Value)> rows)
    {
        var table = new Table(new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new RightBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" })));

        foreach (var (key, value) in rows)
        {
            var tr = new TableRow();
            tr.Append(CreateCell(key, "1600", "F8FAFC", bold: true, textHex: "334155"));
            tr.Append(CreateCell(value, "3400", "FFFFFF", bold: false, textHex: "0F172A"));
            table.Append(tr);
        }

        return table;
    }

    private static Table CreateSummaryKpiTable(int total, int pass, int fail, int blocked, int notRun, int screenshots, CultureInfo uiCulture)
    {
        var table = new Table(new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new RightBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" })));

        var headerRow = new TableRow();
        foreach (var h in new[]
        {
            Strings.Get("ReportTotalSteps"),
            Strings.Get("StatusPass"),
            Strings.Get("StatusFail"),
            Strings.Get("StatusBlocked"),
            Strings.Get("StatusNotRun"),
            Strings.Get("ReportScreenshots")
        })
        {
            headerRow.Append(CreateCell(h, "833", "0F172A", bold: true, textHex: "FFFFFF", center: true));
        }

        var valRow = new TableRow();
        valRow.Append(CreateCell(total.ToString("N0", uiCulture), "833", "FFFFFF", bold: true, textHex: "0F172A", center: true));
        valRow.Append(CreateCell(pass.ToString("N0", uiCulture), "833", "DCFCE7", bold: true, textHex: "166534", center: true));
        valRow.Append(CreateCell(fail.ToString("N0", uiCulture), "833", "FEE2E2", bold: true, textHex: "991B1B", center: true));
        valRow.Append(CreateCell(blocked.ToString("N0", uiCulture), "833", "FEF3C7", bold: true, textHex: "92400E", center: true));
        valRow.Append(CreateCell(notRun.ToString("N0", uiCulture), "833", "F1F5F9", bold: true, textHex: "475569", center: true));
        valRow.Append(CreateCell(screenshots.ToString("N0", uiCulture), "833", "E0F2FE", bold: true, textHex: "0369A1", center: true));

        table.Append(headerRow);
        table.Append(valRow);
        return table;
    }

    private static TableCell CreateCell(string text, string pctWidth, string fillHex, bool bold, string textHex, bool center = false)
    {
        var pProps = new ParagraphProperties(new SpacingBetweenLines { Before = "40", After = "40" });
        if (center)
        {
            pProps.Append(new Justification { Val = JustificationValues.Center });
        }

        var runProps = new RunProperties(
            CreateRunFonts(),
            new FontSize { Val = "19" },
            new Color { Val = textHex });
        if (bold) runProps.Append(new Bold());

        return new TableCell(
            new TableCellProperties(
                new TableCellWidth { Width = pctWidth, Type = TableWidthUnitValues.Pct },
                new Shading { Val = ShadingPatternValues.Clear, Fill = fillHex },
                new TableCellMargin
                {
                    TopMargin = new TopMargin { Width = "70", Type = TableWidthUnitValues.Dxa },
                    BottomMargin = new BottomMargin { Width = "70", Type = TableWidthUnitValues.Dxa },
                    LeftMargin = new LeftMargin { Width = "110", Type = TableWidthUnitValues.Dxa },
                    RightMargin = new RightMargin { Width = "110", Type = TableWidthUnitValues.Dxa }
                }),
            new Paragraph(pProps, new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve })));
    }

    private static void AddEmbeddedImage(MainDocumentPart mainPart, Body body, string imagePath, string name, uint imageId)
    {
        var imagePart = mainPart.AddImagePart(ImagePartType.Png);
        using (var fs = File.OpenRead(imagePath))
        {
            imagePart.FeedData(fs);
        }

        int pxW, pxH;
        using (var bmp = new System.Drawing.Bitmap(imagePath))
        {
            pxW = Math.Max(1, bmp.Width);
            pxH = Math.Max(1, bmp.Height);
        }

        const long maxEmuW = 6_126_480L;
        const long maxEmuH = 4_200_000L;
        long emuW = pxW * 9525L;
        long emuH = pxH * 9525L;
        var scale = Math.Min(1.0, Math.Min((double)maxEmuW / emuW, (double)maxEmuH / emuH));
        emuW = (long)(emuW * scale);
        emuH = (long)(emuH * scale);

        var relId = mainPart.GetIdOfPart(imagePart);

        var drawing = new Drawing(
            new DW.Inline(
                new DW.Extent { Cx = emuW, Cy = emuH },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = imageId, Name = name },
                new DW.NonVisualGraphicFrameDrawingProperties(
                    new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = imageId, Name = Path.GetFileName(imagePath) },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relId, CompressionState = A.BlipCompressionValues.Print },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(
                                    new A.Offset { X = 0L, Y = 0L },
                                    new A.Extents { Cx = emuW, Cy = emuH }),
                                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
            {
                DistanceFromTop = 0U,
                DistanceFromBottom = 0U,
                DistanceFromLeft = 0U,
                DistanceFromRight = 0U
            });

        body.Append(new Paragraph(
            new ParagraphProperties(new SpacingBetweenLines { Before = "20", After = "100" }),
            new Run(drawing)));
    }
}
