namespace TestProofStudio.Core.Models;

public sealed class TestSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Untitled UAT Session";
    public string ClientName { get; set; } = string.Empty;
    public string EnvironmentName { get; set; } = "UAT";
    public string TesterId { get; set; } = Environment.UserName;
    public string SourceWorkbookPath { get; set; } = string.Empty;
    public string WorkingWorkbookPath { get; set; } = string.Empty;
    public string ColumnMappingJson { get; set; } = "{}";
    public string? LastActiveTestCaseId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsArchived { get; set; }
}
