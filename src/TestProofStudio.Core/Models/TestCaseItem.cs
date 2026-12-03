namespace TestProofStudio.Core.Models;

public sealed class TestCaseItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string SessionId { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public int SourceRowIndex { get; set; }
    public string SheetName { get; set; } = string.Empty;
    public string TestCaseId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string StepNumber { get; set; } = string.Empty;
    public string StepDescription { get; set; } = string.Empty;
    public string ExpectedResult { get; set; } = string.Empty;
    public string ActualResult { get; set; } = string.Empty;
    public TestStatus Status { get; set; } = TestStatus.NotRun;
    public string Notes { get; set; } = string.Empty;
    public string TesterId { get; set; } = string.Empty;
    public DateTimeOffset? ExecutedAt { get; set; }
    public List<ScreenshotCapture> Captures { get; set; } = [];
}
