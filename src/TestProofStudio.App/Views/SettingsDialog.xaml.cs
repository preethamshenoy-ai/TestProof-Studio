using System.Windows;
using System.Windows.Controls;
using TestProofStudio.Core.Models;

namespace TestProofStudio.App.Views;

public partial class SettingsDialog : Window
{
    public AppSettings ResultSettings { get; private set; }

    public SettingsDialog(AppSettings current)
    {
        InitializeComponent();
        ResultSettings = new AppSettings
        {
            DefaultTesterId = current.DefaultTesterId,
            LanguageCode = current.LanguageCode,
            HotkeyModifiers = current.HotkeyModifiers,
            HotkeyKey = current.HotkeyKey,
            DefaultCaptureMode = current.DefaultCaptureMode,
            StampMetadataWatermark = current.StampMetadataWatermark,
            AutoAdvanceOnPass = current.AutoAdvanceOnPass,
            MinimizeStudioOnCapture = current.MinimizeStudioOnCapture,
            CaptureDelayMs = current.CaptureDelayMs,
            LastExportDirectory = current.LastExportDirectory
        };

        SelectComboByTag(LanguageCombo, current.LanguageCode ?? string.Empty);
        TesterIdBox.Text = current.DefaultTesterId;
        SelectComboByContent(ModifiersCombo, current.HotkeyModifiers);
        SelectComboByContent(KeyCombo, current.HotkeyKey);
        SelectComboByTag(CaptureModeCombo, current.DefaultCaptureMode.ToString());
        WatermarkCheck.IsChecked = current.StampMetadataWatermark;
        AutoAdvanceCheck.IsChecked = current.AutoAdvanceOnPass;
        MinimizeCheck.IsChecked = current.MinimizeStudioOnCapture;
    }

    private static void SelectComboByContent(ComboBox combo, string text)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Content?.ToString(), text, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        combo.SelectedIndex = 0;
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString() ?? string.Empty, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        combo.SelectedIndex = 0;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ResultSettings.LanguageCode = (LanguageCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? string.Empty;
        ResultSettings.DefaultTesterId = string.IsNullOrWhiteSpace(TesterIdBox.Text)
            ? Environment.UserName
            : TesterIdBox.Text.Trim();
        ResultSettings.HotkeyModifiers = (ModifiersCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Ctrl+Shift";
        ResultSettings.HotkeyKey = (KeyCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "S";

        var modeTag = (CaptureModeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ActiveWindow";
        ResultSettings.DefaultCaptureMode = Enum.TryParse<CaptureMode>(modeTag, out var mode) ? mode : CaptureMode.ActiveWindow;
        ResultSettings.StampMetadataWatermark = WatermarkCheck.IsChecked == true;
        ResultSettings.AutoAdvanceOnPass = AutoAdvanceCheck.IsChecked == true;
        ResultSettings.MinimizeStudioOnCapture = MinimizeCheck.IsChecked == true;

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
