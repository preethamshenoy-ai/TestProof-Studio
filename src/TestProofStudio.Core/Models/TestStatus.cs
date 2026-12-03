namespace TestProofStudio.Core.Models;

public enum TestStatus
{
    NotRun = 0,
    Pass = 1,
    Fail = 2,
    Blocked = 3
}

public static class TestStatusExtensions
{
    public static string ToDisplayString(this TestStatus status) => status switch
    {
        TestStatus.Pass => "Pass",
        TestStatus.Fail => "Fail",
        TestStatus.Blocked => "Blocked",
        _ => "Not Run"
    };

    public static TestStatus ParseStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return TestStatus.NotRun;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "pass" or "passed" or "ok" or "success" => TestStatus.Pass,
            "fail" or "failed" or "error" or "defect" => TestStatus.Fail,
            "block" or "blocked" or "on hold" => TestStatus.Blocked,
            _ => TestStatus.NotRun
        };
    }
}
