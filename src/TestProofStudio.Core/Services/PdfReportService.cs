using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;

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

        var uiCulture = CultureInfo.CurrentUICulture;
        var useCjkFont = uiCulture.TwoLetterISOLanguageName.Equals("ja", StringComparison.OrdinalIgnoreCase)
            || ContainsEastAsianChars(session.Name)
            || ContainsEastAsianChars(session.ClientName)
            || ContainsEastAsianChars(session.TesterId)
            || items.Any(t => ContainsEastAsianChars(t.Title) || ContainsEastAsianChars(t.StepDescription) || ContainsEastAsianChars(t.ExpectedResult) || ContainsEastAsianChars(t.ActualResult) || ContainsEastAsianChars(t.Notes));

        var fontFamily = useCjkFont ? "TestProofCJK" : "Segoe UI";

        using var document = new PdfDocument();
        document.Info.Title = $"TestProof Studio — {session.Name}";
        document.Info.Author = session.TesterId;
        document.Info.Subject = Strings.Get("ReportBannerTitle", uiCulture);

        var titleFont = new XFont(fontFamily, 17, XFontStyleEx.Bold);
        var subtitleFont = new XFont(fontFamily, 11.5, XFontStyleEx.Bold);
        var sectionFont = new XFont(fontFamily, 10.5, XFontStyleEx.Bold);
        var bodyFont = new XFont(fontFamily, 9.5, XFontStyleEx.Regular);
        var boldBodyFont = new XFont(fontFamily, 9.5, XFontStyleEx.Bold);
        var smallFont = new XFont(fontFamily, 8, XFontStyleEx.Regular);
        var pillFont = new XFont(fontFamily, 8, XFontStyleEx.Bold);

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
        gfx.DrawString(Strings.Get("ReportBannerTitle", uiCulture), titleFont, XBrushes.White, new XRect(margin + 16, y + 12, contentWidth - 32, 24), XStringFormats.TopLeft);
        gfx.DrawString($"{session.Name}  •  {session.ClientName} ({session.EnvironmentName})", subtitleFont, new XSolidBrush(XColor.FromArgb(56, 189, 248)), new XRect(margin + 16, y + 38, contentWidth - 32, 20), XStringFormats.TopLeft);
        y += 82;

        // Metadata line
        var sourceLabel = string.IsNullOrWhiteSpace(session.SourceWorkbookPath) ? Strings.Get("ReportManualSession", uiCulture) : Path.GetFileName(session.SourceWorkbookPath);
        var generatedText = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        gfx.DrawString(
            $"{Strings.Get("RendererTesterPrefix", uiCulture)}: {session.TesterId}   |   {Strings.Get("ReportSourceWorkbook", uiCulture)}: {sourceLabel}   |   {Strings.Get("ReportGenerated", uiCulture)}: {generatedText}",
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
            (Strings.Get("ReportTotal", uiCulture), testCases.Count, XColor.FromArgb(241, 245, 249), XColor.FromArgb(15, 23, 42)),
            (Strings.Get("StatusPass", uiCulture), passCount, XColor.FromArgb(220, 252, 231), XColor.FromArgb(22, 101, 52)),
            (Strings.Get("StatusFail", uiCulture), failCount, XColor.FromArgb(254, 226, 226), XColor.FromArgb(153, 27, 27)),
            (Strings.Get("StatusBlocked", uiCulture), blockedCount, XColor.FromArgb(254, 243, 199), XColor.FromArgb(146, 64, 14)),
            (Strings.Get("StatusNotRun", uiCulture), notRunCount, XColor.FromArgb(241, 245, 249), XColor.FromArgb(71, 85, 105)),
            (Strings.Get("ReportScreenshots", uiCulture), captureCount, XColor.FromArgb(224, 242, 254), XColor.FromArgb(3, 105, 161))
        };

        var cardGap = 6.0;
        var cardW = (contentWidth - cardGap * (cards.Length - 1)) / cards.Length;
        for (var i = 0; i < cards.Length; i++)
        {
            var cx = margin + i * (cardW + cardGap);
            var card = cards[i];
            gfx.DrawRoundedRectangle(new XSolidBrush(card.Bg), cx, y, cardW, 44, 4, 4);
            gfx.DrawString(card.Count.ToString("N0", uiCulture), new XFont(fontFamily, 14, XFontStyleEx.Bold), new XSolidBrush(card.Fg), new XRect(cx, y + 6, cardW, 20), XStringFormats.TopCenter);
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

            var statusText = tc.Status.ToDisplayString(uiCulture).ToUpper(uiCulture);
            var pillWidth = Math.Max(78.0, gfx.MeasureString(statusText, pillFont).Width + 16.0);
            var headerTitle = FitTextToWidth(gfx, $"{tc.TestCaseId} • {Strings.Get("ColStepNo", uiCulture)} {tc.StepNumber}: {tc.Title}", sectionFont, contentWidth - pillWidth - 20);

            gfx.DrawRoundedRectangle(new XSolidBrush(XColor.FromArgb(248, 250, 252)), margin, y, contentWidth, 24, 4, 4);
            gfx.DrawString(headerTitle, sectionFont, new XSolidBrush(XColor.FromArgb(15, 23, 42)), new XRect(margin + 8, y + 4, contentWidth - pillWidth - 16, 18), XStringFormats.TopLeft);
            gfx.DrawRoundedRectangle(new XSolidBrush(pillBg), margin + contentWidth - pillWidth - 4, y + 3, pillWidth, 18, 3, 3);
            gfx.DrawString(statusText, pillFont, new XSolidBrush(pillFg), new XRect(margin + contentWidth - pillWidth - 4, y + 5, pillWidth, 14), XStringFormats.TopCenter);
            y += 30;

            y = DrawLabeledText(gfx, Strings.Get("ReportActionPrefix", uiCulture), tc.StepDescription, boldBodyFont, bodyFont, margin, y, contentWidth);
            y = DrawLabeledText(gfx, Strings.Get("ReportExpectedPrefix", uiCulture), tc.ExpectedResult, boldBodyFont, bodyFont, margin, y, contentWidth);
            if (!string.IsNullOrWhiteSpace(tc.ActualResult))
            {
                y = DrawLabeledText(gfx, Strings.Get("ReportActualPrefix", uiCulture), tc.ActualResult, boldBodyFont, bodyFont, margin, y, contentWidth);
            }
            if (!string.IsNullOrWhiteSpace(tc.Notes))
            {
                y = DrawLabeledText(gfx, Strings.Get("ReportNotesPrefix", uiCulture), tc.Notes, boldBodyFont, bodyFont, margin, y, contentWidth);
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

                var capLine = FitTextToWidth(
                    gfx,
                    $"{cap.EvidenceCode} • {cap.CapturedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} • {cap.WindowTitle} • {Strings.Get("RendererTesterPrefix", uiCulture)}: {cap.TesterId}",
                    smallFont,
                    contentWidth);

                gfx.DrawString(capLine, smallFont, new XSolidBrush(XColor.FromArgb(100, 116, 139)), margin, y);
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
        gfx.DrawString(Strings.Get("ReportSignOffTitle", uiCulture), sectionFont, new XSolidBrush(XColor.FromArgb(15, 23, 42)), margin, y);
        y += 20;
        gfx.DrawString(Strings.Get("ReportApprovedByLine", uiCulture), bodyFont, XBrushes.Black, margin, y);

        gfx.Dispose();

        // Stamp page numbers
        for (var i = 0; i < document.PageCount; i++)
        {
            var p = document.Pages[i];
            using var pgfx = XGraphics.FromPdfPage(p, XGraphicsPdfPageOptions.Append);
            pgfx.DrawString(
                Strings.Format(uiCulture, "ReportPageFooterFmt", i + 1, document.PageCount),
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
        var labelWidth = gfx.MeasureString(label, labelFont).Width;
        var valueOffset = Math.Max(68.0, labelWidth + 14.0);
        var availableWidth = Math.Max(120.0, width - valueOffset - 4.0);

        var wrapped = WrapLines(gfx, bodyFont, text, availableWidth);
        var lineY = y;
        foreach (var line in wrapped)
        {
            gfx.DrawString(line, bodyFont, new XSolidBrush(XColor.FromArgb(15, 23, 42)), x + valueOffset, lineY);
            lineY += 13;
        }
        return lineY + 2;
    }

    private static List<string> WrapLines(XGraphics gfx, XFont font, string text, double maxWidth)
    {
        var result = new List<string>();
        foreach (var paragraph in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (string.IsNullOrEmpty(paragraph))
            {
                result.Add(string.Empty);
                continue;
            }

            if (gfx.MeasureString(paragraph, font).Width <= maxWidth)
            {
                result.Add(paragraph);
                continue;
            }

            var words = paragraph.Split(' ');
            var current = new StringBuilder();

            foreach (var word in words)
            {
                var candidate = current.Length == 0 ? word : $"{current} {word}";
                if (gfx.MeasureString(candidate, font).Width <= maxWidth)
                {
                    current.Clear();
                    current.Append(candidate);
                    continue;
                }

                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }

                // Break long unspaced tokens (e.g., CJK sentences or long IDs/URLs) by character width
                if (gfx.MeasureString(word, font).Width <= maxWidth)
                {
                    current.Append(word);
                }
                else
                {
                    foreach (var ch in word)
                    {
                        var charCandidate = current.ToString() + ch;
                        if (current.Length > 0 && gfx.MeasureString(charCandidate, font).Width > maxWidth)
                        {
                            result.Add(current.ToString());
                            current.Clear();
                        }
                        current.Append(ch);
                    }
                }
            }

            if (current.Length > 0)
            {
                result.Add(current.ToString());
            }
        }

        return result.Count == 0 ? ["—"] : result;
    }

    private static string FitTextToWidth(XGraphics gfx, string input, XFont font, double maxWidth)
    {
        if (string.IsNullOrEmpty(input) || gfx.MeasureString(input, font).Width <= maxWidth)
        {
            return input;
        }

        var len = input.Length;
        while (len > 3 && gfx.MeasureString(input[..len] + "...", font).Width > maxWidth)
        {
            len--;
        }
        return len <= 3 ? input[..Math.Min(3, input.Length)] : input[..len] + "...";
    }

    private static bool ContainsEastAsianChars(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var ch in text)
        {
            if ((ch >= '\u3040' && ch <= '\u30FF') || // Hiragana & Katakana
                (ch >= '\u4E00' && ch <= '\u9FFF') || // CJK Unified Ideographs
                (ch >= '\uAC00' && ch <= '\uD7AF') || // Hangul
                (ch >= '\uFF00' && ch <= '\uFFEF'))   // Fullwidth forms
            {
                return true;
            }
        }
        return false;
    }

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
        private static readonly ConcurrentDictionary<string, byte[]> FontCache = new(StringComparer.OrdinalIgnoreCase);

        public byte[]? GetFont(string faceName)
        {
            return FontCache.GetOrAdd(faceName, LoadFontBytes);
        }

        private static byte[] LoadFontBytes(string faceName)
        {
            var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string candidate;

            if (faceName.StartsWith("CJK#", StringComparison.Ordinal))
            {
                var candidates = faceName == "CJK#Bold"
                    ? new[] { "YuGothB.ttc", "YuGothM.ttc", "msgothic.ttc", "malgunbd.ttf", "segoeuib.ttf" }
                    : new[] { "YuGothR.ttc", "YuGothM.ttc", "msgothic.ttc", "malgun.ttf", "segoeui.ttf" };

                candidate = candidates.Select(f => Path.Combine(fontsDir, f)).FirstOrDefault(File.Exists)
                            ?? Path.Combine(fontsDir, "segoeui.ttf");
            }
            else
            {
                candidate = faceName switch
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
            }

            if (!File.Exists(candidate))
            {
                return [];
            }

            var raw = File.ReadAllBytes(candidate);
            return ExtractFirstTtfFromTtcIfNeeded(raw);
        }

        private static byte[] ExtractFirstTtfFromTtcIfNeeded(byte[] data)
        {
            if (data.Length < 16 || data[0] != (byte)'t' || data[1] != (byte)'t' || data[2] != (byte)'c' || data[3] != (byte)'f')
            {
                return data;
            }

            var numFonts = ReadUInt32BE(data, 8);
            if (numFonts == 0)
            {
                return data;
            }

            var tableDirOffset = (int)ReadUInt32BE(data, 12);
            if (tableDirOffset + 12 > data.Length)
            {
                return data;
            }

            var numTables = ReadUInt16BE(data, tableDirOffset + 4);
            var headerSize = 12 + numTables * 16;
            if (tableDirOffset + headerSize > data.Length)
            {
                return data;
            }

            var totalDataSize = 0;
            for (var i = 0; i < numTables; i++)
            {
                var len = (int)ReadUInt32BE(data, tableDirOffset + 12 + i * 16 + 12);
                totalDataSize += (len + 3) & ~3;
            }

            var output = new byte[headerSize + totalDataSize];
            // Copy 12-byte SFNT offset subtable
            Buffer.BlockCopy(data, tableDirOffset, output, 0, 12);

            var writeDataPos = headerSize;
            for (var i = 0; i < numTables; i++)
            {
                var srcEntry = tableDirOffset + 12 + i * 16;
                var dstEntry = 12 + i * 16;

                // Copy tag (4) + checksum (4)
                Buffer.BlockCopy(data, srcEntry, output, dstEntry, 8);
                var oldOffset = (int)ReadUInt32BE(data, srcEntry + 8);
                var length = (int)ReadUInt32BE(data, srcEntry + 12);

                WriteUInt32BE(output, dstEntry + 8, (uint)writeDataPos);
                WriteUInt32BE(output, dstEntry + 12, (uint)length);

                if (oldOffset + length <= data.Length)
                {
                    Buffer.BlockCopy(data, oldOffset, output, writeDataPos, length);
                }

                writeDataPos += (length + 3) & ~3;
            }

            return output;
        }

        private static ushort ReadUInt16BE(byte[] buf, int offset)
            => (ushort)((buf[offset] << 8) | buf[offset + 1]);

        private static uint ReadUInt32BE(byte[] buf, int offset)
            => ((uint)buf[offset] << 24) | ((uint)buf[offset + 1] << 16) | ((uint)buf[offset + 2] << 8) | buf[offset + 3];

        private static void WriteUInt32BE(byte[] buf, int offset, uint val)
        {
            buf[offset] = (byte)(val >> 24);
            buf[offset + 1] = (byte)(val >> 16);
            buf[offset + 2] = (byte)(val >> 8);
            buf[offset + 3] = (byte)val;
        }

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
        {
            if (string.Equals(familyName, "TestProofCJK", StringComparison.OrdinalIgnoreCase))
            {
                return new FontResolverInfo(isBold ? "CJK#Bold" : "CJK#Regular");
            }

            if (isBold) return new FontResolverInfo("SegoeUI#Bold");
            if (isItalic) return new FontResolverInfo("SegoeUI#Italic");
            return new FontResolverInfo("SegoeUI#Regular");
        }
    }
}
