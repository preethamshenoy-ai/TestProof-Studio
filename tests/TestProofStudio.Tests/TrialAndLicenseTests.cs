using TestProofStudio.Core.Models;
using TestProofStudio.Core.Services;
using Xunit;

namespace TestProofStudio.Tests;

public sealed class TrialAndLicenseTests
{
    [Fact]
    public void OfflineKeys_ValidateCorrectlyAndUnlockUnlimitedCases()
    {
        var svc = new TrialAndLicenseService();

        var foundingKey = TrialAndLicenseService.GenerateKey(LicenseTier.Founding, "ALPHA1");
        var singleKey = TrialAndLicenseService.GenerateKey(LicenseTier.Single, "BETA22");
        var teamKey = TrialAndLicenseService.GenerateKey(LicenseTier.Team5Seat, "CORP99");

        var r1 = svc.ValidateKey(foundingKey);
        Assert.True(r1.IsValid);
        Assert.Equal(LicenseTier.Founding, r1.Tier);
        Assert.Equal(1, r1.Seats);

        var r2 = svc.ValidateKey(singleKey);
        Assert.True(r2.IsValid);
        Assert.Equal(LicenseTier.Single, r2.Tier);

        var r3 = svc.ValidateKey(teamKey);
        Assert.True(r3.IsValid);
        Assert.Equal(LicenseTier.Team5Seat, r3.Tier);
        Assert.Equal(5, r3.Seats);

        var tampered = foundingKey[..^1] + (foundingKey.EndsWith('A') ? 'B' : 'A');
        Assert.False(svc.ValidateKey(tampered).IsValid);

        // Trial limit checks
        var items = Enumerable.Range(1, 15).Select(i => new TestCaseItem { DisplayOrder = i - 1, TestCaseId = $"TC-{i:00}" }).ToList();
        var trialItems = TrialAndLicenseService.ApplyTrialExportCap(new LicenseInfo(), items, out var wasCapped);
        Assert.True(wasCapped);
        Assert.Equal(10, trialItems.Count);

        var paidLicense = new LicenseInfo { Tier = LicenseTier.Single, LicenseKey = singleKey, MaxSeats = 1 };
        var paidItems = TrialAndLicenseService.ApplyTrialExportCap(paidLicense, items, out var paidCapped);
        Assert.False(paidCapped);
        Assert.Equal(15, paidItems.Count);
    }
}
