namespace TestProofStudio.Core.Models;

public enum LicenseTier
{
    FreeTrial = 0,
    Founding = 1,
    Single = 2,
    Team5Seat = 3
}

public sealed class LicenseInfo
{
    public LicenseTier Tier { get; set; } = LicenseTier.FreeTrial;
    public string LicenseKey { get; set; } = string.Empty;
    public string LicenseeName { get; set; } = string.Empty;
    public string LicenseeEmail { get; set; } = string.Empty;
    public int MaxSeats { get; set; } = 1;
    public DateTimeOffset? ActivatedAt { get; set; }

    public bool IsLicensed => Tier != LicenseTier.FreeTrial && !string.IsNullOrWhiteSpace(LicenseKey);
    public int TrialTestCaseLimit => 10;
}

public sealed class LicenseValidationResult
{
    public bool IsValid { get; init; }
    public LicenseTier Tier { get; init; }
    public int Seats { get; init; }
    public string Message { get; init; } = string.Empty;
}
