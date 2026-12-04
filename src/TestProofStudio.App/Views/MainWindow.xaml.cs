using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TestProofStudio.App.Services;
using TestProofStudio.App.ViewModels;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;
using CaptureMode = TestProofStudio.Core.Models.CaptureMode;
using Rectangle = System.Drawing.Rectangle;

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
        Loaded += (_, _) => SyncRecentSessionsCombo();
        Closing += MainWindow_Closing;
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!_hotkeyManager.Initialize(hwnd, _vm.Settings.HotkeyModifiers, _vm.Settings.HotkeyKey))
            _vm.StatusBarMessage = Strings.Format("StatusShortcutUnavailableFmt", _vm.HotkeyLabel);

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
            CaptureMetadataLine.Text = Strings.Get("NoScreenshotSelected");
            return;
        }

        var shaShort = capture.Sha256Hash.Length >= 12 ? capture.Sha256Hash[..12] : capture.Sha256Hash;
        CaptureMetadataLine.Text = Strings.Format(
            "MetadataLineFmt",
            capture.EvidenceCode,
            capture.CapturedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
            capture.WindowTitle,
            capture.TesterId,
            shaShort);
    }

    public Task TriggerCaptureFromHudAsync() => TriggerCaptureAsync(_vm.Settings.DefaultCaptureMode);

    private async Task TriggerCaptureAsync(CaptureMode mode)
    {
        var previousState = WindowState;
        var hud = _floatingHud;
        var hidHud = false;
        var minimizedStudio = false;

        try
        {
            await _vm.CaptureForSelectedStepAsync(mode, PrepareCaptureAsync);
        }
        finally
        {
            if (minimizedStudio && IsLoaded && WindowState == WindowState.Minimized)
                WindowState = previousState;
            if (hidHud && hud?.IsLoaded == true)
                hud.Show();
        }

        async Task<Rectangle?> PrepareCaptureAsync()
        {
            minimizedStudio = _vm.Settings.MinimizeStudioOnCapture
                && previousState != WindowState.Minimized
                && (IsActive || mode == CaptureMode.Region);
            if (minimizedStudio)
                WindowState = WindowState.Minimized;

            if (hud?.IsVisible == true)
            {
                hud.Hide();
                hidHud = true;
            }

            if (minimizedStudio || hidHud || mode == CaptureMode.Region)
                await Task.Delay(Math.Max(0, _vm.Settings.CaptureDelayMs));

            if (mode != CaptureMode.Region)
                return null;

            var snip = new RegionSelectorWindow();
            return snip.ShowDialog() == true ? snip.SelectedRegion : null;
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
            MessageBox.Show(this, Strings.Get("NoActiveSessionBody"), Strings.Get("NoActiveSessionTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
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
        if (sender is RadioButton rb && rb.Tag is string filterKey && _vm is not null)
        {
            _vm.StatusFilter = filterKey;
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
