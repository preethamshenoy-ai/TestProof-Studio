namespace TestProofStudio.Core.Models;

public sealed class ExportOptions
{
    public string OutputDirectory { get; set; } = string.Empty;
    public string BaseFileName { get; set; } = string.Empty;
    public bool ExportExcelWorkbook { get; set; } = true;
    public bool ExportPdfReport { get; set; } = true;
    public bool ExportWordReport { get; set; } = true;
    public bool ExportEvidenceZip { get; set; } = true;
    public bool StampMetadataFooter { get; set; } = true;
    public bool IncludeNotRunStepsInReport { get; set; } = true;
    public bool OpenOutputFolderWhenDone { get; set; } = true;
}

public sealed class ExportResult
{
    public string? ExcelWorkbookPath { get; init; }
    public string? PdfReportPath { get; init; }
    public string? WordReportPath { get; init; }
    public string? EvidenceZipPath { get; init; }
    public int ExportedTestCaseCount { get; init; }
    public int ExportedScreenshotCount { get; init; }
    public bool WasTrialCapped { get; init; }
}
