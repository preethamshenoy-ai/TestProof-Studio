using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using TestProofStudio.App.Services;
using TestProofStudio.App.ViewModels;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.App.Views;

public partial class FloatingPanelWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly MainWindow _studioWindow;

    public FloatingPanelWindow(MainViewModel vm, MainWindow studioWindow)
    {
        InitializeComponent();
        _vm = vm;
        _studioWindow = studioWindow;
        DataContext = vm;

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 24;
        Top = workArea.Bottom - 235;

        _vm.PropertyChanged += ViewModel_PropertyChanged;
        LocalizationManager.Instance.CultureChanged += OnCultureChanged;
        RefreshDisplay();
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.PropertyChanged -= ViewModel_PropertyChanged;
        LocalizationManager.Instance.CultureChanged -= OnCultureChanged;
        base.OnClosed(e);
    }

    private void OnCultureChanged() => Dispatcher.Invoke(RefreshDisplay);

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SelectedTestCase) or nameof(MainViewModel.Settings))
        {
            Dispatcher.Invoke(RefreshDisplay);
        }
    }

    public void RefreshDisplay()
    {
        CaptureButton.Content = Strings.Format("HudCaptureFmt", _vm.HotkeyLabel);
        var tc = _vm.SelectedTestCase;
        if (tc is null)
        {
            StepHeaderText.Text = Strings.Get("HudNoActiveStep");
            StepDescriptionText.Text = Strings.Get("HudEmptyDesc");
            StepStatusText.Text = "—";
            return;
        }

        StepHeaderText.Text = $"{tc.TestCaseId} • {Strings.Get("ColStepNo")} {tc.StepNumber} ({Strings.Format("CaptureCountFmt", tc.Captures.Count)})";
        StepDescriptionText.Text = string.IsNullOrWhiteSpace(tc.StepDescription) ? tc.Title : tc.StepDescription;
        StepStatusText.Text = tc.StatusLabel;
        StepStatusText.Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(tc.StatusColorHex)!;
    }

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private async void Capture_Click(object sender, RoutedEventArgs e)
    {
        await _studioWindow.TriggerCaptureFromHudAsync();
        RefreshDisplay();
    }

    private async void Pass_Click(object sender, RoutedEventArgs e)
    {
        await _vm.SetVerdictAsync(TestStatus.Pass);
        RefreshDisplay();
    }

    private async void Fail_Click(object sender, RoutedEventArgs e)
    {
        await _vm.SetVerdictAsync(TestStatus.Fail);
        RefreshDisplay();
    }

    private async void Blocked_Click(object sender, RoutedEventArgs e)
    {
        await _vm.SetVerdictAsync(TestStatus.Blocked);
        RefreshDisplay();
    }

    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        _vm.SelectPreviousStep();
        RefreshDisplay();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        _vm.SelectNextStep();
        RefreshDisplay();
    }

    private void OpenStudio_Click(object sender, RoutedEventArgs e)
    {
        if (_studioWindow.WindowState == WindowState.Minimized)
        {
            _studioWindow.WindowState = WindowState.Normal;
        }
        _studioWindow.Activate();
    }

    private void CloseHud_Click(object sender, RoutedEventArgs e) => Hide();
}
