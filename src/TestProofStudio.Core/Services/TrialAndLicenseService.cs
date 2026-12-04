using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.Core.Services;

/// <summary>
/// Completely offline trial &amp; license validator.
/// Free trial allows executing and exporting up to 10 test cases.
/// </summary>
public sealed class TrialAndLicenseService
{
    private const string OfflineKeySalt = "TPS-OFFLINE-2026-V1-SALT";

    public static int TrialLimit => 10;

    public LicenseValidationResult ValidateKey(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            return new LicenseValidationResult
            {
                IsValid = false,
                Tier = LicenseTier.FreeTrial,
                Seats = 1,
                Message = Strings.Get("LicenseEnterKey")
            };
        }

        var parts = rawKey.Trim().ToUpperInvariant().Split('-');
        // Format: TPS1-<TIER>-<SEATS>-<CODE>-<SIG8>
        if (parts.Length != 5 || parts[0] != "TPS1")
        {
            return new LicenseValidationResult
            {
                IsValid = false,
                Tier = LicenseTier.FreeTrial,
                Seats = 1,
                Message = Strings.Get("LicenseInvalidFormat")
            };
        }

        var tier = parts[1] switch
        {
            "FND" => LicenseTier.Founding,
            "SGL" => LicenseTier.Single,
            "TM5" => LicenseTier.Team5Seat,
            _ => LicenseTier.FreeTrial
        };

        if (tier == LicenseTier.FreeTrial ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seats) ||
            seats < 1 ||
            parts[3].Length < 6)
        {
            return new LicenseValidationResult
            {
                IsValid = false,
                Tier = LicenseTier.FreeTrial,
                Seats = 1,
                Message = Strings.Get("LicenseInvalidTier")
            };
        }

        var payload = $"{parts[0]}-{parts[1]}-{parts[2]}-{parts[3]}";
        var expectedSig = ComputeSignature(payload);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(parts[4]), Encoding.ASCII.GetBytes(expectedSig)))
        {
            return new LicenseValidationResult
            {
                IsValid = false,
                Tier = LicenseTier.FreeTrial,
                Seats = 1,
                Message = Strings.Get("LicenseInvalidSignature")
            };
        }

        var tierLabel = tier switch
        {
            LicenseTier.Founding => Strings.Get("LicenseBadgeFounding"),
            LicenseTier.Single => Strings.Get("LicenseBadgeSingle"),
            LicenseTier.Team5Seat => Strings.Get("LicenseBadgeTeam5"),
            _ => "Free Trial"
        };

        return new LicenseValidationResult
        {
            IsValid = true,
            Tier = tier,
            Seats = seats,
            Message = Strings.Format("LicenseActivatedFmt", tierLabel, seats)
        };
    }

    public static string GenerateKey(LicenseTier tier, string seedCode)
    {
        if (tier == LicenseTier.FreeTrial)
        {
            throw new ArgumentException("Cannot generate a paid key for FreeTrial.", nameof(tier));
        }

        var tierCode = tier switch
        {
            LicenseTier.Founding => "FND",
            LicenseTier.Single => "SGL",
            LicenseTier.Team5Seat => "TM5",
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };
        var seats = tier == LicenseTier.Team5Seat ? 5 : 1;
        var cleanSeed = new string(seedCode.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).Take(8).ToArray()).PadRight(6, 'X');
        var payload = $"TPS1-{tierCode}-{seats:00}-{cleanSeed}";
        var sig = ComputeSignature(payload);
        return $"{payload}-{sig}";
    }

    public static bool CanExecuteOrExportIndex(LicenseInfo license, int zeroBasedTestCaseIndex)
    {
        if (license.IsLicensed && ValidateKeyStatic(license.LicenseKey).IsValid)
        {
            return true;
        }

        return zeroBasedTestCaseIndex < TrialLimit;
    }

    public static IReadOnlyList<TestCaseItem> ApplyTrialExportCap(LicenseInfo license, IReadOnlyList<TestCaseItem> items, out bool wasCapped)
    {
        if (license.IsLicensed && ValidateKeyStatic(license.LicenseKey).IsValid)
        {
            wasCapped = false;
            return items;
        }

        if (items.Count <= TrialLimit)
        {
            wasCapped = false;
            return items;
        }

        wasCapped = true;
        return items.Take(TrialLimit).ToList();
    }

    private static LicenseValidationResult ValidateKeyStatic(string? rawKey)
        => new TrialAndLicenseService().ValidateKey(rawKey);

    private static string ComputeSignature(string payload)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{payload}|{OfflineKeySalt}"));
        return Convert.ToHexString(bytes)[..8];
    }
}
