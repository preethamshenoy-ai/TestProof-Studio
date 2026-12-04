using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.Core.Services;

public sealed class AnnotationRenderer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static List<AnnotationElement> ParseAnnotations(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<AnnotationElement>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static string SerializeAnnotations(IEnumerable<AnnotationElement> annotations)
        => JsonSerializer.Serialize(annotations, JsonOptions);

    public string RenderToFile(
        ScreenshotCapture capture,
        bool stampMetadataFooter,
        string? outputPath = null)
    {
        if (!File.Exists(capture.RawImagePath))
        {
            throw new FileNotFoundException("Raw screenshot image not found.", capture.RawImagePath);
        }

        var targetPath = outputPath ?? capture.AnnotatedImagePath;
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var annotations = ParseAnnotations(capture.AnnotationsJson);
        using var srcImage = new Bitmap(capture.RawImagePath);

        const int footerHeight = 34;
        var outHeight = stampMetadataFooter ? srcImage.Height + footerHeight : srcImage.Height;
        using var canvas = new Bitmap(srcImage.Width, outHeight, PixelFormat.Format32bppArgb);
        canvas.SetResolution(srcImage.HorizontalResolution, srcImage.VerticalResolution);

        using (var g = Graphics.FromImage(canvas))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            g.DrawImage(srcImage, 0, 0, srcImage.Width, srcImage.Height);

            // Apply blurs first so vector annotations drawn on top remain sharp
            foreach (var item in annotations.Where(a => a.ToolType == AnnotationToolType.Blur))
            {
                ApplyPixelBlur(canvas, item, srcImage.Width, srcImage.Height);
            }

            foreach (var item in annotations.Where(a => a.ToolType != AnnotationToolType.Blur))
            {
                DrawAnnotation(g, item);
            }

            if (stampMetadataFooter)
            {
                DrawMetadataFooter(g, srcImage.Width, srcImage.Height, footerHeight, capture);
            }
        }

        canvas.Save(targetPath, ImageFormat.Png);
        return targetPath;
    }

    private static void DrawAnnotation(Graphics g, AnnotationElement item)
    {
        var color = ParseColor(item.ColorHex, item.Opacity);
        var rect = NormalizeRect(item.X1, item.Y1, item.X2, item.Y2);
        var thickness = (float)Math.Max(1.0, item.StrokeThickness);

        switch (item.ToolType)
        {
            case AnnotationToolType.Redact:
                using (var brush = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
                {
                    g.FillRectangle(brush, rect);
                }
                if (rect.Width >= 70 && rect.Height >= 22)
                {
                    using var font = new Font("Segoe UI", 9f, FontStyle.Bold);
                    using var textBrush = new SolidBrush(Color.FromArgb(180, 148, 163, 184));
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(Strings.Get("RendererRedacted"), font, textBrush, rect, sf);
                }
                break;

            case AnnotationToolType.Highlight:
                var hlColor = Color.FromArgb(95, color.R, color.G, color.B);
                using (var brush = new SolidBrush(hlColor))
                {
                    g.FillRectangle(brush, rect);
                }
                break;

            case AnnotationToolType.Rectangle:
                using (var pen = new Pen(color, thickness))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                }
                break;

            case AnnotationToolType.Ellipse:
                using (var pen = new Pen(color, thickness))
                {
                    g.DrawEllipse(pen, rect);
                }
                break;

            case AnnotationToolType.Arrow:
                DrawArrow(g, color, thickness, (float)item.X1, (float)item.Y1, (float)item.X2, (float)item.Y2);
                break;

            case AnnotationToolType.Freehand:
                if (item.Points.Count >= 2)
                {
                    var pts = item.Points.Select(p => new PointF((float)p.X, (float)p.Y)).ToArray();
                    using var pen = new Pen(color, thickness)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round
                    };
                    g.DrawLines(pen, pts);
                }
                break;

            case AnnotationToolType.StepBadge:
                var radius = (float)Math.Max(13, item.FontSize * 0.85);
                var cx = (float)item.X1;
                var cy = (float)item.Y1;
                var badgeRect = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
                using (var shadow = new SolidBrush(Color.FromArgb(75, 0, 0, 0)))
                {
                    g.FillEllipse(shadow, badgeRect.X + 1.5f, badgeRect.Y + 2f, badgeRect.Width, badgeRect.Height);
                }
                using (var fill = new SolidBrush(color))
                using (var border = new Pen(Color.White, 2f))
                using (var font = new Font("Segoe UI", (float)Math.Max(10, item.FontSize * 0.72), FontStyle.Bold))
                using (var txtBrush = new SolidBrush(Color.White))
                {
                    g.FillEllipse(fill, badgeRect);
                    g.DrawEllipse(border, badgeRect);
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(item.BadgeNumber.ToString(CultureInfo.InvariantCulture), font, txtBrush, badgeRect, sf);
                }
                break;

            case AnnotationToolType.Text:
                if (!string.IsNullOrWhiteSpace(item.Text))
                {
                    using var font = new Font("Segoe UI", (float)Math.Max(10, item.FontSize), FontStyle.Bold);
                    var measured = g.MeasureString(item.Text, font);
                    var padX = 8f;
                    var padY = 4f;
                    var bgRect = new RectangleF((float)item.X1, (float)item.Y1, measured.Width + padX * 2, measured.Height + padY * 2);
                    using var bg = new SolidBrush(Color.FromArgb(220, 15, 23, 42));
                    using var border = new Pen(color, 1.5f);
                    using var txtBrush = new SolidBrush(Color.White);
                    g.FillRectangle(bg, bgRect);
                    g.DrawRectangle(border, bgRect.X, bgRect.Y, bgRect.Width, bgRect.Height);
                    g.DrawString(item.Text, font, txtBrush, bgRect.X + padX, bgRect.Y + padY);
                }
                break;
        }
    }

    private static void DrawArrow(Graphics g, Color color, float thickness, float x1, float y1, float x2, float y2)
    {
        var dx = x2 - x1;
        var dy = y2 - y1;
        var len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 2f)
        {
            return;
        }

        var headLen = Math.Clamp(thickness * 4.2f, 12f, 28f);
        var angle = MathF.Atan2(dy, dx);
        var lineEndX = x2 - MathF.Cos(angle) * (headLen * 0.65f);
        var lineEndY = y2 - MathF.Sin(angle) * (headLen * 0.65f);

        using var pen = new Pen(color, thickness)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Flat
        };
        g.DrawLine(pen, x1, y1, lineEndX, lineEndY);

        var p1 = new PointF(x2, y2);
        var p2 = new PointF(
            x2 - headLen * MathF.Cos(angle - MathF.PI / 6f),
            y2 - headLen * MathF.Sin(angle - MathF.PI / 6f));
        var p3 = new PointF(
            x2 - headLen * MathF.Cos(angle + MathF.PI / 6f),
            y2 - headLen * MathF.Sin(angle + MathF.PI / 6f));

        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, [p1, p2, p3]);
    }

    private static void ApplyPixelBlur(Bitmap bitmap, AnnotationElement item, int imageWidth, int imageHeight)
    {
        var rawRect = NormalizeRect(item.X1, item.Y1, item.X2, item.Y2);
        var x = Math.Clamp((int)Math.Floor(rawRect.X), 0, Math.Max(0, imageWidth - 1));
        var y = Math.Clamp((int)Math.Floor(rawRect.Y), 0, Math.Max(0, imageHeight - 1));
        var right = Math.Clamp((int)Math.Ceiling(rawRect.Right), 0, imageWidth);
        var bottom = Math.Clamp((int)Math.Ceiling(rawRect.Bottom), 0, imageHeight);
        var w = right - x;
        var h = bottom - y;

        if (w < 4 || h < 4)
        {
            return;
        }

        var rect = new Rectangle(x, y, w, h);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var stride = data.Stride;
            var totalBytes = stride * h;
            var buffer = new byte[totalBytes];
            Marshal.Copy(data.Scan0, buffer, 0, totalBytes);

            var blockSize = Math.Clamp(item.BlurRadius, 6, 28);
            for (var by = 0; by < h; by += blockSize)
            {
                var bh = Math.Min(blockSize, h - by);
                for (var bx = 0; bx < w; bx += blockSize)
                {
                    var bw = Math.Min(blockSize, w - bx);
                    long sumB = 0, sumG = 0, sumR = 0, count = 0;

                    for (var py = by; py < by + bh; py++)
                    {
                        var rowOffset = py * stride;
                        for (var px = bx; px < bx + bw; px++)
                        {
                            var idx = rowOffset + px * 4;
                            sumB += buffer[idx];
                            sumG += buffer[idx + 1];
                            sumR += buffer[idx + 2];
                            count++;
                        }
                    }

                    if (count == 0) continue;
                    var avgB = (byte)(sumB / count);
                    var avgG = (byte)(sumG / count);
                    var avgR = (byte)(sumR / count);

                    for (var py = by; py < by + bh; py++)
                    {
                        var rowOffset = py * stride;
                        for (var px = bx; px < bx + bw; px++)
                        {
                            var idx = rowOffset + px * 4;
                            buffer[idx] = avgB;
                            buffer[idx + 1] = avgG;
                            buffer[idx + 2] = avgR;
                            buffer[idx + 3] = 255;
                        }
                    }
                }
            }

            Marshal.Copy(buffer, 0, data.Scan0, totalBytes);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static void DrawMetadataFooter(Graphics g, int width, int imgHeight, int footerHeight, ScreenshotCapture capture)
    {
        var footerRect = new RectangleF(0, imgHeight, width, footerHeight);
        using var bg = new SolidBrush(Color.FromArgb(255, 15, 23, 42));
        using var accent = new Pen(Color.FromArgb(255, 56, 189, 248), 2f);
        g.FillRectangle(bg, footerRect);
        g.DrawLine(accent, 0, imgHeight, width, imgHeight);

        var windowInfo = string.IsNullOrWhiteSpace(capture.WindowTitle) ? Strings.Get("RendererScreenCapture") : capture.WindowTitle;
        if (windowInfo.Length > 75)
        {
            windowInfo = windowInfo[..72] + "...";
        }

        var timestampText = capture.CapturedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        var leftText = $"  {capture.EvidenceCode}  |  {timestampText}  |  {Strings.Get("RendererTesterPrefix")}: {capture.TesterId}";
        var rightText = $"{Strings.Get("RendererWindowPrefix")}: {windowInfo}  ";

        using var font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        using var boldFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        using var textBrush = new SolidBrush(Color.FromArgb(241, 245, 249));
        using var mutedBrush = new SolidBrush(Color.FromArgb(148, 163, 184));

        var leftSf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        var rightSf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

        g.DrawString(leftText, boldFont, textBrush, footerRect, leftSf);
        if (width >= 680)
        {
            g.DrawString(rightText, font, mutedBrush, footerRect, rightSf);
        }
    }

    private static RectangleF NormalizeRect(double x1, double y1, double x2, double y2)
    {
        var left = (float)Math.Min(x1, x2);
        var top = (float)Math.Min(y1, y2);
        var w = (float)Math.Abs(x2 - x1);
        var h = (float)Math.Abs(y2 - y1);
        return new RectangleF(left, top, Math.Max(1f, w), Math.Max(1f, h));
    }

    private static Color ParseColor(string hex, double opacity)
    {
        var alpha = (int)Math.Clamp(opacity * 255, 10, 255);
        try
        {
            var c = ColorTranslator.FromHtml(hex);
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }
        catch
        {
            return Color.FromArgb(alpha, 239, 68, 68);
        }
    }
}
