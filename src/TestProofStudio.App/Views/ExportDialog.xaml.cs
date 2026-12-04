using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using TestProofStudio.App.ViewModels;
using TestProofStudio.Core.Models;

namespace TestProofStudio.App.Views;

public partial class ExportDialog : Window
{
    private readonly MainViewModel _vm;
    private bool _isExporting;

    public ExportDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;

        var session = vm.CurrentSession!;
        var defaultDir = !string.IsNullOrWhiteSpace(vm.Settings.LastExportDirectory) && Directory.Exists(vm.Settings.LastExportDirectory)
            ? vm.Settings.LastExportDirectory
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TestProof Exports");

        OutputDirBox.Text = defaultDir;
        BaseNameBox.Text = session.Name.Replace(' ', '_');
        WatermarkCheck.IsChecked = vm.Settings.StampMetadataWatermark;

        var hasWorkbook = !string.IsNullOrWhiteSpace(session.SourceWorkbookPath);
        ExcelCheck.IsEnabled = hasWorkbook;
        ExcelCheck.IsChecked = hasWorkbook;

        SessionSummaryText.Text = $"{session.Name} • {vm.TotalCount} steps ({vm.PassCount} Pass, {vm.FailCount} Fail, {vm.BlockedCount} Blocked) • {vm.AllTestCases.Sum(t => t.Captures.Count)} screenshots";
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Select Export Destination Folder",
            InitialDirectory = Directory.Exists(OutputDirBox.Text) ? OutputDirBox.Text : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dlg.ShowDialog(this) == true)
        {
            OutputDirBox.Text = dlg.FolderName;
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (ExcelCheck.IsChecked != true &&
            PdfCheck.IsChecked != true &&
            WordCheck.IsChecked != true &&
            ZipCheck.IsChecked != true)
        {
            MessageBox.Show(this, "Select at least one export format.", "Export Format Required",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var baseFileName = BaseNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(baseFileName))
        {
            MessageBox.Show(this, "Enter a base file name.", "File Name Required",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            BaseNameBox.Focus();
            return;
        }

        var invalidFileNameChars = Path.GetInvalidFileNameChars();
        if (baseFileName.IndexOfAny(invalidFileNameChars) >= 0)
        {
            MessageBox.Show(this, "The base file name contains characters that Windows does not allow.",
                "Invalid File Name", MessageBoxButton.OK, MessageBoxImage.Warning);
            BaseNameBox.Focus();
            BaseNameBox.SelectAll();
            return;
        }

        var options = new ExportOptions
        {
            OutputDirectory = OutputDirBox.Text.Trim(),
            BaseFileName = baseFileName,
            ExportExcelWorkbook = ExcelCheck.IsChecked == true,
            ExportPdfReport = PdfCheck.IsChecked == true,
            ExportWordReport = WordCheck.IsChecked == true,
            ExportEvidenceZip = ZipCheck.IsChecked == true,
            StampMetadataFooter = WatermarkCheck.IsChecked == true,
            IncludeNotRunStepsInReport = IncludeNotRunCheck.IsChecked == true,
            OpenOutputFolderWhenDone = OpenFolderCheck.IsChecked == true
        };

        if (string.IsNullOrWhiteSpace(options.OutputDirectory))
        {
            MessageBox.Show(this, "Please specify an output folder.", "Output Folder Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _isExporting = true;
        ExportButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        StatusText.Text = "Generating workbook, reports, and SHA-256 evidence bundle...";

        try
        {
            var items = _vm.AllTestCases.Select(r => r.Model).ToList();
            var session = _vm.CurrentSession!;
            var mapping = _vm.CurrentMapping;
            var license = _vm.License;

            var result = await Task.Run(() => _vm.ExportService.ExportSession(session, mapping, items, license, options));

            _vm.Settings.LastExportDirectory = options.OutputDirectory;
            await _vm.Repository.SaveSettingsAsync(_vm.Settings);
            _isExporting = false;

            var msg = $"Exported {result.ExportedTestCaseCount} test cases and {result.ExportedScreenshotCount} screenshots.";
            if (result.WasTrialCapped)
            {
                msg += " (Trial limit: capped at first 10 test cases. Activate a license key for unlimited exports.)";
            }

            _vm.StatusBarMessage = msg;

            if (options.OpenOutputFolderWhenDone && Directory.Exists(options.OutputDirectory))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = options.OutputDirectory,
                    UseShellExecute = true
                });
            }

            MessageBox.Show(this, msg + $"\n\nSaved to:\n{options.OutputDirectory}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _isExporting = false;
            StatusText.Text = $"Export failed: {ex.Message}";
            ExportButton.IsEnabled = true;
            CancelButton.IsEnabled = true;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isExporting)
        {
            e.Cancel = true;
            return;
        }
        base.OnClosing(e);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
