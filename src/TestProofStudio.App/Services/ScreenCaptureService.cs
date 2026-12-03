using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Services;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace TestProofStudio.App.Services;

public sealed class ScreenCaptureService
{
    private readonly AppPaths _paths;
    private readonly AnnotationRenderer _renderer = new();
    private IntPtr _lastExternalWindow = IntPtr.Zero;

    public ScreenCaptureService(AppPaths paths)
    {
        _paths = paths;
    }

    public void TrackForegroundWindow()
    {
        var fg = Win32Interop.GetForegroundWindow();
        if (fg == IntPtr.Zero || !Win32Interop.IsWindow(fg))
        {
            return;
        }

        var (_, _, pid) = Win32Interop.GetWindowMetadata(fg);
        if (pid != Environment.ProcessId)
        {
            _lastExternalWindow = fg;
        }
    }

    public async Task<ScreenshotCapture> CaptureAsync(
        CaptureMode mode,
        string sessionId,
        string testCaseItemId,
        string evidenceCode,
        int sequenceOrder,
        string testerId,
        bool stampWatermark,
        Rectangle? explicitRegion = null)
    {
        TrackForegroundWindow();

        var fg = Win32Interop.GetForegroundWindow();
        var (_, _, fgPid) = Win32Interop.GetWindowMetadata(fg);
        var targetWindow = (fgPid != Environment.ProcessId && fg != IntPtr.Zero)
            ? fg
            : _lastExternalWindow;

        var (windowTitle, processName, _) = targetWindow != IntPtr.Zero
            ? Win32Interop.GetWindowMetadata(targetWindow)
            : ("Full Desktop", "explorer", 0);

        Bitmap? bitmap = null;

        if (mode == CaptureMode.Region && explicitRegion is { Width: > 4, Height: > 4 } reg)
        {
            bitmap = CaptureRegionGdi(reg);
            if (string.IsNullOrWhiteSpace(windowTitle))
            {
                windowTitle = $"Region ({reg.Width}x{reg.Height})";
            }
        }
        else if (mode == CaptureMode.ActiveWindow && targetWindow != IntPtr.Zero && Win32Interop.IsWindow(targetWindow) && !Win32Interop.IsIconic(targetWindow))
        {
            bitmap = await TryCaptureWithWgcAsync(() => Win32Interop.CreateCaptureItemForWindow(targetWindow));
            bitmap ??= CaptureWindowBoundsGdi(targetWindow);
        }
        else
        {
            var anchor = targetWindow != IntPtr.Zero ? targetWindow : Win32Interop.GetForegroundWindow();
            var hMon = Win32Interop.MonitorFromWindow(anchor, Win32Interop.MONITOR_DEFAULTTONEAREST);
            bitmap = await TryCaptureWithWgcAsync(() => Win32Interop.CreateCaptureItemForMonitor(hMon));
            bitmap ??= CaptureFullVirtualScreenGdi();
        }

        using (bitmap)
        {
            var sessionDir = _paths.GetSessionCapturesDirectory(sessionId);
            var captureId = Guid.NewGuid().ToString("N");
            var rawPath = Path.Combine(sessionDir, $"{captureId}_raw.png");
            var annotatedPath = Path.Combine(sessionDir, $"{captureId}_annotated.png");

            bitmap.Save(rawPath, ImageFormat.Png);
            var rawBytes = await File.ReadAllBytesAsync(rawPath);
            var sha = Convert.ToHexString(SHA256.HashData(rawBytes));

            var capture = new ScreenshotCapture
            {
                Id = captureId,
                TestCaseItemId = testCaseItemId,
                SequenceOrder = sequenceOrder,
                EvidenceCode = evidenceCode,
                RawImagePath = rawPath,
                AnnotatedImagePath = annotatedPath,
                CapturedAt = DateTimeOffset.UtcNow,
                WindowTitle = string.IsNullOrWhiteSpace(windowTitle) ? "Screen Capture" : windowTitle,
                ProcessName = processName,
                TesterId = testerId,
                CaptureMode = mode,
                AnnotationsJson = "[]",
                Width = bitmap.Width,
                Height = bitmap.Height,
                Sha256Hash = sha
            };

            _renderer.RenderToFile(capture, stampWatermark, annotatedPath);
            return capture;
        }
    }

    private static async Task<Bitmap?> TryCaptureWithWgcAsync(Func<GraphicsCaptureItem?> itemFactory)
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            return null;
        }

        IntPtr d3dDevicePtr = IntPtr.Zero;
        try
        {
            var d3dDevice = Win32Interop.CreateDirect3DDevice(out d3dDevicePtr);
            if (d3dDevice is null)
            {
                return null;
            }

            var item = itemFactory();
            if (item is null || item.Size.Width <= 0 || item.Size.Height <= 0)
            {
                return null;
            }

            var tcs = new TaskCompletionSource<SoftwareBitmap?>();
            using var framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
                d3dDevice,
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                1,
                item.Size);

            framePool.FrameArrived += async (sender, _) =>
            {
                try
                {
                    using var frame = sender.TryGetNextFrame();
                    if (frame is null) return;
                    var swBmp = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface, BitmapAlphaMode.Premultiplied);
                    tcs.TrySetResult(swBmp);
                }
                catch
                {
                    tcs.TrySetResult(null);
                }
            };

            using var session = framePool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled = true;
            session.StartCapture();

            var completed = await Task.WhenAny(tcs.Task, Task.Delay(1200));
            if (completed != tcs.Task)
            {
                return null;
            }

            var softwareBitmap = await tcs.Task;
            if (softwareBitmap is null)
            {
                return null;
            }

            using (softwareBitmap)
            {
                using var ms = new InMemoryRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ms);
                encoder.SetSoftwareBitmap(softwareBitmap);
                await encoder.FlushAsync();

                ms.Seek(0);
                using var stream = ms.AsStreamForRead();
                return new Bitmap(stream);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"WGC fallback triggered: {ex.Message}");
            return null;
        }
        finally
        {
            if (d3dDevicePtr != IntPtr.Zero)
            {
                Marshal.Release(d3dDevicePtr);
            }
        }
    }

    private static Bitmap CaptureWindowBoundsGdi(IntPtr hWnd)
    {
        var rect = Win32Interop.GetAccurateWindowRect(hWnd);
        if (rect.Width < 10 || rect.Height < 10)
        {
            return CaptureFullVirtualScreenGdi();
        }
        return CaptureRegionGdi(new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height));
    }

    public static Bitmap CaptureFullVirtualScreenGdi()
    {
        var x = Win32Interop.GetSystemMetrics(Win32Interop.SM_XVIRTUALSCREEN);
        var y = Win32Interop.GetSystemMetrics(Win32Interop.SM_YVIRTUALSCREEN);
        var w = Math.Max(1, Win32Interop.GetSystemMetrics(Win32Interop.SM_CXVIRTUALSCREEN));
        var h = Math.Max(1, Win32Interop.GetSystemMetrics(Win32Interop.SM_CYVIRTUALSCREEN));
        return CaptureRegionGdi(new Rectangle(x, y, w, h));
    }

    private static Bitmap CaptureRegionGdi(Rectangle bounds)
    {
        var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
        return bmp;
    }
}
