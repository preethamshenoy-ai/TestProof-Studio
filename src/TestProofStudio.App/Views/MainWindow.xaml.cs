using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TestProofStudio.App.Services;
using TestProofStudio.App.ViewModels;
using TestProofStudio.Core.Models;
using CaptureMode = TestProofStudio.Core.Models.CaptureMode;

namespace TestProofStudio.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly GlobalHotkeyManager _hotkeyManager;
    private readonly DispatcherTimer _foregroundTracker;
    private FloatingPanelWindow? _floatingHud;
    private bool _suppressSessionCombo;

    public MainWindow(MainViewModel vm, GlobalHotkeyManager hotkeyManager)
    {
        InitializeComponent();
        _vm = vm;
        _hotkeyManager = hotkeyManager;
        DataContext = _vm;

        AnnotationCanvas.AnnotationsCommitted += async json => await _vm.CommitAnnotationsAsync(json);
        _vm.SelectedCaptureChangedForCanvas += OnSelectedCaptureChangedForCanvas;
        _vm.TrialLimitReachedRequested += () => Dispatcher.Invoke(() => OpenLicenseDialog());

        _foregroundTracker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _foregroundTracker.Tick += (_, _) => _vm.CaptureService.TrackForegroundWindow();
        _foregroundTracker.Start();

        SourceInitialized += MainWindow_SourceInitialized;
        Closing += MainWindow_Closing;
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _hotkeyManager.Initialize(hwnd, _vm.Settings.HotkeyModifiers, _vm.Settings.HotkeyKey);

        _hotkeyManager.CaptureTriggered += () => Dispatcher.InvokeAsync(() => TriggerCaptureAsync(_vm.Settings.DefaultCaptureMode));
        _hotkeyManager.PassTriggered += () => Dispatcher.InvokeAsync(() => _vm.SetVerdictAsync(TestStatus.Pass));
        _hotkeyManager.FailTriggered += () => Dispatcher.InvokeAsync(() => _vm.SetVerdictAsync(TestStatus.Fail));
        _hotkeyManager.BlockedTriggered += () => Dispatcher.InvokeAsync(() => _vm.SetVerdictAsync(TestStatus.Blocked));
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _foregroundTracker.Stop();
        _floatingHud?.Close();
        _hotkeyManager.Dispose();
    }

    private void OnSelectedCaptureChangedForCanvas(ScreenshotCapture? capture)
    {
        AnnotationCanvas.LoadCapture(capture, _vm.Settings.StampMetadataWatermark);
        if (capture is null)
        {
            CaptureMetadataLine.Text = "No screenshot selected";
            return;
        }

        var shaShort = capture.Sha256Hash.Length >= 12 ? capture.Sha256Hash[..12] : capture.Sha256Hash;
        CaptureMetadataLine.Text = $"{capture.EvidenceCode}  •  {capture.CapturedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}  •  Window: {capture.WindowTitle}  •  Tester: {capture.TesterId}  •  SHA256: {shaShort}...";
    }

    public Task TriggerCaptureFromHudAsync() => TriggerCaptureAsync(_vm.Settings.DefaultCaptureMode);

    private async Task TriggerCaptureAsync(CaptureMode mode)
    {
        if (!_vm.HasActiveSession || _vm.SelectedTestCase is null)
        {
            _vm.StatusBarMessage = "Import a client Excel workbook or load the Sample SAP UAT workbook first.";
            return;
        }

        if (mode == CaptureMode.Region)
        {
            var wasVisible = _floatingHud?.IsVisible == true;
            _floatingHud?.Hide();
            if (_vm.Settings.MinimizeStudioOnCapture) WindowState = WindowState.Minimized;
            await Task.Delay(120);

            var snip = new RegionSelectorWindow();
            var picked = snip.ShowDialog() == true ? snip.SelectedRegion : null;

            if (_vm.Settings.MinimizeStudioOnCapture) WindowState = WindowState.Normal;
            if (wasVisible) _floatingHud?.Show();

            if (picked is null) return;
            await _vm.CaptureForSelectedStepAsync(CaptureMode.Region, picked);
            return;
        }

        if (_vm.Settings.MinimizeStudioOnCapture && IsActive)
        {
            WindowState = WindowState.Minimized;
            await Task.Delay(_vm.Settings.CaptureDelayMs);
        }

        await _vm.CaptureForSelectedStepAsync(mode);

        if (_vm.Settings.MinimizeStudioOnCapture && WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
    }

    private async void ImportExcel_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ImportWorkbookDialog(_vm.ExcelService, _vm.Settings.DefaultTesterId) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.ResultMapping is not null)
        {
            await _vm.ImportNewSessionAsync(
                dlg.SelectedWorkbookPath,
                dlg.SessionName,
                dlg.ClientName,
                dlg.EnvironmentName,
                dlg.TesterId,
                dlg.ResultMapping);

            SyncRecentSessionsCombo();
        }
    }

    private async void LoadSample_Click(object sender, RoutedEventArgs e)
    {
        await _vm.LoadSampleWorkbookAsync();
        SyncRecentSessionsCombo();
    }

    private void SyncRecentSessionsCombo()
    {
        _suppressSessionCombo = true;
        RecentSessionsCombo.SelectedItem = _vm.RecentSessions.FirstOrDefault(s => s.Id == _vm.CurrentSession?.Id);
        _suppressSessionCombo = false;
    }

    private async void RecentSessionsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSessionCombo || RecentSessionsCombo.SelectedItem is not TestSession session) return;
        if (session.Id == _vm.CurrentSession?.Id) return;
        await _vm.LoadSessionByIdAsync(session.Id);
    }

    private void ToggleFloatingHud_Click(object sender, RoutedEventArgs e)
    {
        if (_floatingHud is null || !_floatingHud.IsLoaded)
        {
            _floatingHud = new FloatingPanelWindow(_vm, this);
            _floatingHud.Show();
        }
        else if (_floatingHud.IsVisible)
        {
            _floatingHud.Hide();
        }
        else
        {
            _floatingHud.Show();
            _floatingHud.RefreshDisplay();
        }
    }

    private void ExportPack_Click(object sender, RoutedEventArgs e)
    {
        if (!_vm.HasActiveSession)
        {
            MessageBox.Show(this, "Please import a workbook or load the Sample SAP UAT session before exporting.", "No Active Session", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new ExportDialog(_vm) { Owner = this };
        dlg.ShowDialog();
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsDialog(_vm.Settings) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            await _vm.UpdateSettingsAsync(dlg.ResultSettings);
        }
    }

    private void License_Click(object sender, RoutedEventArgs e) => OpenLicenseDialog();

    private async void OpenLicenseDialog()
    {
        var dlg = new LicenseDialog(_vm.License) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.ActivatedLicense is not null)
        {
            await _vm.ApplyLicenseAsync(dlg.ActivatedLicense);
        }
    }

    private void FilterChip_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Content is string label && _vm is not null)
        {
            _vm.StatusFilter = label;
        }
    }

    private void Tool_Checked(object sender, RoutedEventArgs e)
    {
        if (AnnotationCanvas is null || sender is not RadioButton rb || rb.Tag is not string tag) return;
        if (Enum.TryParse<AnnotationToolType>(tag, out var tool))
        {
            AnnotationCanvas.SetActiveTool(tool);
        }
    }

    private void ColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            AnnotationCanvas.ActiveColorHex = hex;
        }
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => AnnotationCanvas.Undo();
    private void Redo_Click(object sender, RoutedEventArgs e) => AnnotationCanvas.Redo();
    private void DeleteSelectedAnnotation_Click(object sender, RoutedEventArgs e) => AnnotationCanvas.DeleteSelected();
    private void ClearAnnotations_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Clear every annotation from this screenshot?", "Clear Annotations",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            AnnotationCanvas.ClearAll();
        }
    }

    private void ZoomFit_Click(object sender, RoutedEventArgs e) => AnnotationCanvas.FitToViewport();
    private void Zoom100_Click(object sender, RoutedEventArgs e) => AnnotationCanvas.SetZoom(1.0);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => AnnotationCanvas.SetZoom(AnnotationCanvas.CurrentZoom - 0.15);
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => AnnotationCanvas.SetZoom(AnnotationCanvas.CurrentZoom + 0.15);

    private async void DeleteCapture_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedCapture is null) return;
        if (MessageBox.Show(this,
                $"Delete screenshot {_vm.SelectedCapture.EvidenceCode}? This cannot be undone.",
                "Delete Screenshot", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            await _vm.DeleteSelectedCaptureAsync();
        }
    }

    private async void CaptureActiveWindow_Click(object sender, RoutedEventArgs e) => await TriggerCaptureAsync(CaptureMode.ActiveWindow);
    private async void CaptureRegion_Click(object sender, RoutedEventArgs e) => await TriggerCaptureAsync(CaptureMode.Region);
    private async void CaptureFullScreen_Click(object sender, RoutedEventArgs e) => await TriggerCaptureAsync(CaptureMode.FullScreen);

    private async void MarkPass_Click(object sender, RoutedEventArgs e) => await _vm.SetVerdictAsync(TestStatus.Pass);
    private async void MarkFail_Click(object sender, RoutedEventArgs e) => await _vm.SetVerdictAsync(TestStatus.Fail);
    private async void MarkBlocked_Click(object sender, RoutedEventArgs e) => await _vm.SetVerdictAsync(TestStatus.Blocked);
    private async void MarkNotRun_Click(object sender, RoutedEventArgs e) => await _vm.SetVerdictAsync(TestStatus.NotRun);

    private async void StepField_LostFocus(object sender, RoutedEventArgs e) => await _vm.SaveCurrentStepDetailsAsync();

    private void PrevStep_Click(object sender, RoutedEventArgs e) => _vm.SelectPreviousStep();
    private void NextStep_Click(object sender, RoutedEventArgs e) => _vm.SelectNextStep();
}
