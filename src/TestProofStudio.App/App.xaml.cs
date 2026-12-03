using System.Windows;
using TestProofStudio.App.Services;
using TestProofStudio.App.ViewModels;
using TestProofStudio.App.Views;
using TestProofStudio.Core.Services;

namespace TestProofStudio.App;

public partial class App : Application
{
    private GlobalHotkeyManager? _hotkeyManager;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var paths = new AppPaths();
        var repository = new SqliteSessionRepository(paths);
        var captureService = new ScreenCaptureService(paths);
        _hotkeyManager = new GlobalHotkeyManager();

        var viewModel = new MainViewModel(paths, repository, captureService, _hotkeyManager);
        var mainWindow = new MainWindow(viewModel, _hotkeyManager);
        MainWindow = mainWindow;
        mainWindow.Show();

        await viewModel.InitializeAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeyManager?.Dispose();
        base.OnExit(e);
    }
}
