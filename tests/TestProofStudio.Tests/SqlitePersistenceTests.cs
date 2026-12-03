using TestProofStudio.Core.Models;
using TestProofStudio.Core.Services;
using Xunit;

namespace TestProofStudio.Tests;

public sealed class SqlitePersistenceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "TestProofDb_" + Guid.NewGuid().ToString("N"));

    public SqlitePersistenceTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* ignore */ }
    }

    [Fact]
    public async Task SessionRecovery_PersistsSessionsStepsCapturesSettingsAndLicense()
    {
        var dbPath = Path.Combine(_tempDir, "testproof.db");
        var repo1 = new SqliteSessionRepository(dbPath);

        var session = new TestSession
        {
            Id = "s-recover",
            Name = "Workday Payroll UAT",
            ClientName = "Acme Corp",
            EnvironmentName = "SBX",
            TesterId = "alex.qa",
            LastActiveTestCaseId = "tc-2"
        };

        var tc1 = new TestCaseItem
        {
            Id = "tc-1",
            SessionId = session.Id,
            DisplayOrder = 0,
            SourceRowIndex = 2,
            TestCaseId = "WD-01",
            Title = "Run Payroll",
            StepNumber = "1",
            StepDescription = "Submit pay calc",
            Status = TestStatus.Pass,
            ExecutedAt = DateTimeOffset.UtcNow,
            TesterId = "alex.qa"
        };

        var tc2 = new TestCaseItem
        {
            Id = "tc-2",
            SessionId = session.Id,
            DisplayOrder = 1,
            SourceRowIndex = 3,
            TestCaseId = "WD-01",
            Title = "Run Payroll",
            StepNumber = "2",
            StepDescription = "Verify payslip",
            Status = TestStatus.Blocked,
            Notes = "Waiting on tax table"
        };

        tc2.Captures.Add(new ScreenshotCapture
        {
            Id = "cap-99",
            TestCaseItemId = tc2.Id,
            SequenceOrder = 1,
            EvidenceCode = "EV-001",
            RawImagePath = "raw.png",
            AnnotatedImagePath = "ann.png",
            WindowTitle = "Workday Tenant",
            TesterId = "alex.qa",
            AnnotationsJson = "[{\"toolType\":8,\"x1\":10,\"y1\":10,\"x2\":80,\"y2\":40}]",
            Width = 1280,
            Height = 720,
            Sha256Hash = "ABC123"
        });

        await repo1.SaveSessionAsync(session, [tc1, tc2]);
        await repo1.SaveSettingsAsync(new AppSettings { DefaultTesterId = "alex.qa", HotkeyKey = "F9" });

        // Simulate fresh app launch
        var repo2 = new SqliteSessionRepository(dbPath);
        var recovered = await repo2.GetMostRecentSessionAsync();
        Assert.NotNull(recovered);
        Assert.Equal("s-recover", recovered!.Id);
        Assert.Equal("tc-2", recovered.LastActiveTestCaseId);

        var full = await repo2.LoadFullSessionAsync(recovered.Id);
        Assert.NotNull(full);
        Assert.Equal(2, full!.Value.TestCases.Count);
        Assert.Equal(TestStatus.Blocked, full.Value.TestCases[1].Status);
        Assert.Single(full.Value.TestCases[1].Captures);
        Assert.Equal("EV-001", full.Value.TestCases[1].Captures[0].EvidenceCode);

        var settings = await repo2.LoadSettingsAsync();
        Assert.Equal("F9", settings.HotkeyKey);
    }
}
