namespace TestProofStudio.Core.Models;

public enum CaptureMode
{
    ActiveWindow = 0,
    Region = 1,
    FullScreen = 2
}

public sealed class ScreenshotCapture
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string TestCaseItemId { get; set; } = string.Empty;
    public int SequenceOrder { get; set; }
    public string EvidenceCode { get; set; } = string.Empty;
    public string RawImagePath { get; set; } = string.Empty;
    public string AnnotatedImagePath { get; set; } = string.Empty;
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
    public string WindowTitle { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public string TesterId { get; set; } = string.Empty;
    public CaptureMode CaptureMode { get; set; } = CaptureMode.ActiveWindow;
    public string AnnotationsJson { get; set; } = "[]";
    public int Width { get; set; }
    public int Height { get; set; }
    public string Sha256Hash { get; set; } = string.Empty;
}
