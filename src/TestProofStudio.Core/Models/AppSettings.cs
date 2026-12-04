namespace TestProofStudio.Core.Models;

public sealed class AppSettings
{
    public string DefaultTesterId { get; set; } = Environment.UserName;
    public string LanguageCode { get; set; } = string.Empty; // "" = Auto (Windows System), or "en", "de", "fr", "es", "ja"
    public string HotkeyModifiers { get; set; } = "Ctrl+Shift";
    public string HotkeyKey { get; set; } = "S";
    public CaptureMode DefaultCaptureMode { get; set; } = CaptureMode.ActiveWindow;
    public bool StampMetadataWatermark { get; set; } = true;
    public bool AutoAdvanceOnPass { get; set; } = true;
    public bool MinimizeStudioOnCapture { get; set; } = false;
    public int CaptureDelayMs { get; set; } = 150;
    public string LastExportDirectory { get; set; } = string.Empty;
}
