using System.Windows;
using System.Windows.Media;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Services;

namespace TestProofStudio.App.Views;

public partial class LicenseDialog : Window
{
    private readonly TrialAndLicenseService _service = new();
    public LicenseInfo? ActivatedLicense { get; private set; }

    public LicenseDialog(LicenseInfo current)
    {
        InitializeComponent();
        NameBox.Text = current.LicenseeName;
        KeyBox.Text = current.LicenseKey;

        if (current.IsLicensed)
        {
            CurrentStatusTitle.Text = $"{current.Tier} Active ({current.MaxSeats} seat{(current.MaxSeats == 1 ? "" : "s")})";
            CurrentStatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            CurrentStatusSub.Text = $"Licensed to {(string.IsNullOrWhiteSpace(current.LicenseeName) ? "Authorized User" : current.LicenseeName)} • Unlimited test cases enabled.";
        }
    }

    private void Activate_Click(object sender, RoutedEventArgs e)
    {
        var result = _service.ValidateKey(KeyBox.Text);
        if (!result.IsValid)
        {
            ValidationMessage.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            ValidationMessage.Text = result.Message;
            return;
        }

        ActivatedLicense = new LicenseInfo
        {
            Tier = result.Tier,
            LicenseKey = KeyBox.Text.Trim().ToUpperInvariant(),
            LicenseeName = string.IsNullOrWhiteSpace(NameBox.Text) ? Environment.UserName : NameBox.Text.Trim(),
            MaxSeats = result.Seats,
            ActivatedAt = DateTimeOffset.UtcNow
        };

        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
