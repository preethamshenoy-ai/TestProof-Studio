using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using TestProofStudio.Core.Models;

namespace TestProofStudio.Core.Services;

public sealed class PdfReportService
{
    private static readonly object FontLock = new();
    private static bool _fontResolverInitialized;

    public PdfReportService()
    {
        EnsureFontResolver();
    }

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

        var items = includeNotRun
            ? testCases
            : testCases.Where(t => t.Status != TestStatus.NotRun || t.Captures.Count > 0).ToList();

        using var document = new PdfDocument();
        document.Info.Title = $"TestProof Studio — {session.Name}";
        document.Info.Author = session.TesterId;
        document.Info.Subject = "UAT Evidence Sign-Off Pack";

        var titleFont = new XFont("Segoe UI", 18, XFontStyleEx.Bold);
        var subtitleFont = new XFont("Segoe UI", 12, XFontStyleEx.Bold);
        var sectionFont = new XFont("Segoe UI", 11, XFontStyleEx.Bold);
        var bodyFont = new XFont("Segoe UI", 9.5, XFontStyleEx.Regular);
        var boldBodyFont = new XFont("Segoe UI", 9.5, XFontStyleEx.Bold);
        var smallFont = new XFont("Segoe UI", 8, XFontStyleEx.Regular);

        const double margin = 38;
        PdfPage page = AddPage(document);
        XGraphics gfx = XGraphics.FromPdfPage(page);
        double contentWidth = page.Width.Point - margin * 2;
        double y = margin;

        void NewPage()
        {
            gfx.Dispose();
            page = AddPage(document);
            gfx = XGraphics.FromPdfPage(page);
            y = margin;
        }

        void EnsureSpace(double needed)
        {
            if (y + needed > page.Height.Point - margin - 24)
            {
                NewPage();
            }
        }

        // Cover Header Banner
        gfx.DrawRoundedRectangle(new XSolidBrush(XColor.FromArgb(15, 23, 42)), margin, y, contentWidth, 68, 6, 6);
        gfx.DrawString("TestProof Studio — UAT Evidence Pack", titleFont, XBrushes.White, new XRect(margin + 16, y + 12, contentWidth - 32, 24), XStringFormats.TopLeft);
        gfx.DrawString($"{session.Name}  •  {session.ClientName} ({session.EnvironmentName})", subtitleFont, new XSolidBrush(XColor.FromArgb(56, 189, 248)), new XRect(margin + 16, y + 38, contentWidth - 32, 20), XStringFormats.TopLeft);
        y += 82;

        // Metadata line
        gfx.DrawString(
            $"Tester: {session.TesterId}   |   Source: {(string.IsNullOrWhiteSpace(session.SourceWorkbookPath) ? "Manual" : Path.GetFileName(session.SourceWorkbookPath))}   |   Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm}",
            smallFont, new XSolidBrush(XColor.FromArgb(71, 85, 105)), margin, y);
        y += 20;

        // Summary KPI Cards
        var passCount = testCases.Count(t => t.Status == TestStatus.Pass);
        var failCount = testCases.Count(t => t.Status == TestStatus.Fail);
        var blockedCount = testCases.Count(t => t.Status == TestStatus.Blocked);
        var notRunCount = testCases.Count(t => t.Status == TestStatus.NotRun);
        var captureCount = testCases.Sum(t => t.Captures.Count);

        var cards = new (string Label, int Count, XColor Bg, XColor Fg)[]
        {
            ("Total", testCases.Count, XColor.FromArgb(241, 245, 249), XColor.FromArgb(15, 23, 42)),
            ("Pass", passCount, XColor.FromArgb(220, 252, 231), XColor.FromArgb(22, 101, 52)),
            ("Fail", failCount, XColor.FromArgb(254, 226, 226), XColor.FromArgb(153, 27, 27)),
            ("Blocked", blockedCount, XColor.FromArgb(254, 243, 199), XColor.FromArgb(146, 64, 14)),
            ("Not Run", notRunCount, XColor.FromArgb(241, 245, 249), XColor.FromArgb(71, 85, 105)),
            ("Captures", captureCount, XColor.FromArgb(224, 242, 254), XColor.FromArgb(3, 105, 161))
        };

        var cardGap = 6.0;
        var cardW = (contentWidth - cardGap * (cards.Length - 1)) / cards.Length;
        for (var i = 0; i < cards.Length; i++)
        {
            var cx = margin + i * (cardW + cardGap);
            var card = cards[i];
            gfx.DrawRoundedRectangle(new XSolidBrush(card.Bg), cx, y, cardW, 44, 4, 4);
            gfx.DrawString(card.Count.ToString(), new XFont("Segoe UI", 14, XFontStyleEx.Bold), new XSolidBrush(card.Fg), new XRect(cx, y + 6, cardW, 20), XStringFormats.TopCenter);
            gfx.DrawString(card.Label, smallFont, new XSolidBrush(card.Fg), new XRect(cx, y + 26, cardW, 14), XStringFormats.TopCenter);
        }
        y += 62;

        // Steps
        foreach (var tc in items)
        {
            EnsureSpace(96);

            var (pillBg, pillFg) = tc.Status switch
            {
                TestStatus.Pass => (XColor.FromArgb(220, 252, 231), XColor.FromArgb(22, 101, 52)),
                TestStatus.Fail => (XColor.FromArgb(254, 226, 226), XColor.FromArgb(153, 27, 27)),
                TestStatus.Blocked => (XColor.FromArgb(254, 243, 199), XColor.FromArgb(146, 64, 14)),
                _ => (XColor.FromArgb(241, 245, 249), XColor.FromArgb(71, 85, 105))
            };

            gfx.DrawRoundedRectangle(new XSolidBrush(XColor.FromArgb(248, 250, 252)), margin, y, contentWidth, 24, 4, 4);
            gfx.DrawString($"{tc.TestCaseId} • Step {tc.StepNumber}: {Truncate(tc.Title, 64)}", sectionFont, new XSolidBrush(XColor.FromArgb(15, 23, 42)), new XRect(margin + 8, y + 4, contentWidth - 95, 18), XStringFormats.TopLeft);
            gfx.DrawRoundedRectangle(new XSolidBrush(pillBg), margin + contentWidth - 78, y + 3, 72, 18, 3, 3);
            gfx.DrawString(tc.Status.ToDisplayString().ToUpperInvariant(), new XFont("Segoe UI", 8, XFontStyleEx.Bold), new XSolidBrush(pillFg), new XRect(margin + contentWidth - 78, y + 5, 72, 14), XStringFormats.TopCenter);
            y += 30;

            y = DrawLabeledText(gfx, "Action:", tc.StepDescription, boldBodyFont, bodyFont, margin, y, contentWidth);
            y = DrawLabeledText(gfx, "Expected:", tc.ExpectedResult, boldBodyFont, bodyFont, margin, y, contentWidth);
            if (!string.IsNullOrWhiteSpace(tc.ActualResult))
            {
                y = DrawLabeledText(gfx, "Actual:", tc.ActualResult, boldBodyFont, bodyFont, margin, y, contentWidth);
            }
            if (!string.IsNullOrWhiteSpace(tc.Notes))
            {
                y = DrawLabeledText(gfx, "Notes:", tc.Notes, boldBodyFont, bodyFont, margin, y, contentWidth);
            }

            foreach (var cap in tc.Captures.OrderBy(c => c.SequenceOrder))
            {
                if (!renderedScreenshotPaths.TryGetValue(cap.Id, out var imgPath) || !File.Exists(imgPath))
                {
                    continue;
                }

                using var ximg = XImage.FromFile(imgPath);
                var maxImgW = contentWidth;
                var maxImgH = 260.0;
                var scale = Math.Min(maxImgW / Math.Max(1, ximg.PointWidth), maxImgH / Math.Max(1, ximg.PointHeight));
                scale = Math.Min(1.0, scale);
                var drawW = ximg.PointWidth * scale;
                var drawH = ximg.PointHeight * scale;

                EnsureSpace(drawH + 26);

                gfx.DrawString(
                    $"{cap.EvidenceCode} • {cap.CapturedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss} • {Truncate(cap.WindowTitle, 55)} • Tester: {cap.TesterId}",
                    smallFont, new XSolidBrush(XColor.FromArgb(100, 116, 139)), margin, y);
                y += 14;
                gfx.DrawImage(ximg, margin, y, drawW, drawH);
                gfx.DrawRectangle(new XPen(XColor.FromArgb(203, 213, 225), 0.75), margin, y, drawW, drawH);
                y += drawH + 10;
            }

            y += 8;
        }

        // Sign-off footer block
        EnsureSpace(80);
        gfx.DrawLine(new XPen(XColor.FromArgb(203, 213, 225), 1), margin, y, margin + contentWidth, y);
        y += 12;
        gfx.DrawString("UAT Sign-Off Approval", sectionFont, new XSolidBrush(XColor.FromArgb(15, 23, 42)), margin, y);
        y += 20;
        gfx.DrawString("Approved By: ____________________________________    Date: ____________________", bodyFont, XBrushes.Black, margin, y);

        gfx.Dispose();

        // Stamp page numbers
        for (var i = 0; i < document.PageCount; i++)
        {
            var p = document.Pages[i];
            using var pgfx = XGraphics.FromPdfPage(p, XGraphicsPdfPageOptions.Append);
            pgfx.DrawString(
                $"TestProof Studio (Offline NDA Mode)   •   Page {i + 1} of {document.PageCount}",
                smallFont,
                new XSolidBrush(XColor.FromArgb(148, 163, 184)),
                new XRect(margin, p.Height.Point - 26, p.Width.Point - margin * 2, 14),
                XStringFormats.TopRight);
        }

        document.Save(destinationPath);
        return destinationPath;
    }

    private static PdfPage AddPage(PdfDocument doc)
    {
        var page = doc.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        return page;
    }

    private static double DrawLabeledText(XGraphics gfx, string label, string value, XFont labelFont, XFont bodyFont, double x, double y, double width)
    {
        var text = string.IsNullOrWhiteSpace(value) ? "—" : value;
        gfx.DrawString(label, labelFont, new XSolidBrush(XColor.FromArgb(51, 65, 85)), x + 4, y);
        var wrapped = WrapLines(text, 92);
        var lineY = y;
        foreach (var line in wrapped)
        {
            gfx.DrawString(line, bodyFont, new XSolidBrush(XColor.FromArgb(15, 23, 42)), x + 64, lineY);
            lineY += 13;
        }
        return lineY + 2;
    }

    private static List<string> WrapLines(string text, int maxChars)
    {
        var result = new List<string>();
        foreach (var paragraph in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (paragraph.Length <= maxChars)
            {
                result.Add(paragraph);
                continue;
            }

            var words = paragraph.Split(' ');
            var current = string.Empty;
            foreach (var word in words)
            {
                if (current.Length + word.Length + 1 > maxChars && current.Length > 0)
                {
                    result.Add(current);
                    current = word;
                }
                else
                {
                    current = current.Length == 0 ? word : $"{current} {word}";
                }
            }
            if (current.Length > 0)
            {
                result.Add(current);
            }
        }
        return result.Count == 0 ? ["—"] : result;
    }

    private static string Truncate(string input, int maxLen)
        => string.IsNullOrEmpty(input) || input.Length <= maxLen ? input : input[..(maxLen - 3)] + "...";

    private static void EnsureFontResolver()
    {
        lock (FontLock)
        {
            if (_fontResolverInitialized) return;
            GlobalFontSettings.FontResolver ??= new WindowsSystemFontResolver();
            _fontResolverInitialized = true;
        }
    }

    private sealed class WindowsSystemFontResolver : IFontResolver
    {
        public byte[]? GetFont(string faceName)
        {
            var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var candidate = faceName switch
            {
                "SegoeUI#Bold" => Path.Combine(fontsDir, "segoeuib.ttf"),
                "SegoeUI#Italic" => Path.Combine(fontsDir, "segoeuii.ttf"),
                _ => Path.Combine(fontsDir, "segoeui.ttf")
            };

            if (!File.Exists(candidate))
            {
                candidate = faceName.Contains("Bold", StringComparison.OrdinalIgnoreCase)
                    ? Path.Combine(fontsDir, "arialbd.ttf")
                    : Path.Combine(fontsDir, "arial.ttf");
            }

            return File.Exists(candidate) ? File.ReadAllBytes(candidate) : null;
        }

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
        {
            if (isBold) return new FontResolverInfo("SegoeUI#Bold");
            if (isItalic) return new FontResolverInfo("SegoeUI#Italic");
            return new FontResolverInfo("SegoeUI#Regular");
        }
    }
}
