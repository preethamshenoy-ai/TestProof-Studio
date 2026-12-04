using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using TestProofStudio.App.Services;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;
using TestProofStudio.Core.Services;

namespace TestProofStudio.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AppPaths _paths;
    private readonly SqliteSessionRepository _repository;
    private readonly ScreenCaptureService _captureService;
    private readonly GlobalHotkeyManager _hotkeyManager;
    private readonly ExcelWorkbookService _excelService = new();
    private readonly EvidencePackageService _exportService = new();

    public MainViewModel(
        AppPaths paths,
        SqliteSessionRepository repository,
        ScreenCaptureService captureService,
        GlobalHotkeyManager hotkeyManager)
    {
        _paths = paths;
        _repository = repository;
        _captureService = captureService;
        _hotkeyManager = hotkeyManager;

        LocalizationManager.Instance.CultureChanged += RefreshAllLocalizedText;
    }

    public AppPaths Paths => _paths;
    public SqliteSessionRepository Repository => _repository;
    public ExcelWorkbookService ExcelService => _excelService;
    public EvidencePackageService ExportService => _exportService;
    public ScreenCaptureService CaptureService => _captureService;

    public ObservableCollection<TestCaseRowViewModel> AllTestCases { get; } = [];
    public ObservableCollection<TestCaseRowViewModel> FilteredTestCases { get; } = [];
    public ObservableCollection<TestSession> RecentSessions { get; } = [];

    [ObservableProperty] private TestSession? _currentSession;
    [ObservableProperty] private ColumnMapping _currentMapping = new();
    [ObservableProperty] private TestCaseRowViewModel? _selectedTestCase;
    [ObservableProperty] private ScreenshotCapture? _selectedCapture;
    [ObservableProperty] private AppSettings _settings = new();
    [ObservableProperty] private LicenseInfo _license = new();

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _statusFilter = "All";
    [ObservableProperty] private string _statusBarMessage = Strings.Get("StatusBarReady");
    [ObservableProperty] private bool _isBusy;

    public bool IsIdle => !IsBusy;

    public event Action? TrialLimitReachedRequested;
    public event Action<ScreenshotCapture?>? SelectedCaptureChangedForCanvas;

    public bool HasActiveSession => CurrentSession is not null;
    public int TotalCount => AllTestCases.Count;
    public int PassCount => AllTestCases.Count(t => t.Status == TestStatus.Pass);
    public int FailCount => AllTestCases.Count(t => t.Status == TestStatus.Fail);
    public int BlockedCount => AllTestCases.Count(t => t.Status == TestStatus.Blocked);
    public int NotRunCount => AllTestCases.Count(t => t.Status == TestStatus.NotRun);
    public int CompletedCount => PassCount + FailCount + BlockedCount;
    public double ProgressPercent => TotalCount == 0 ? 0 : Math.Round(CompletedCount * 100.0 / TotalCount, 1);

    public string SessionTitle => CurrentSession?.Name ?? Strings.Get("NoWorkbookLoaded");
    public string SessionSubtitle => CurrentSession is null
        ? Strings.Get("NoWorkbookSubtitle")
        : $"{(string.IsNullOrWhiteSpace(CurrentSession.ClientName) ? "Client UAT" : CurrentSession.ClientName)} • {CurrentSession.EnvironmentName} • {Strings.Get("RendererTesterPrefix")}: {CurrentSession.TesterId}";

    public string HotkeyLabel => $"{Settings.HotkeyModifiers}+{Settings.HotkeyKey}";
    public string CaptureActiveWindowButtonText => Strings.Format("BtnCaptureActiveWindowFmt", HotkeyLabel);
    public string StatusBarFooterText => Strings.Format("StatusBarFooterFmt", HotkeyLabel);

    public string LicenseBadgeText => License.Tier switch
    {
        LicenseTier.Founding => Strings.Get("LicenseBadgeFounding"),
        LicenseTier.Single => Strings.Get("LicenseBadgeSingle"),
        LicenseTier.Team5Seat => Strings.Get("LicenseBadgeTeam5"),
        _ => Strings.Format("LicenseBadgeTrialFmt", Math.Min(TotalCount, TrialAndLicenseService.TrialLimit), TrialAndLicenseService.TrialLimit)
    };

    public string LicenseBadgeBg => License.IsLicensed ? "#064E3B" : "#1E3A5F";
    public string LicenseBadgeFg => License.IsLicensed ? "#34D399" : "#38BDF8";

    partial void OnSearchQueryChanged(string value) => ApplyFilter();
    partial void OnStatusFilterChanged(string value) => ApplyFilter();
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsIdle));

    partial void OnSelectedTestCaseChanged(TestCaseRowViewModel? value)
    {
        if (value is not null && CurrentSession is not null)
        {
            CurrentSession.LastActiveTestCaseId = value.Id;
            _ = _repository.UpsertSessionAsync(CurrentSession);
        }

        SelectedCapture = value?.Captures.FirstOrDefault();
    }

    partial void OnSelectedCaptureChanged(ScreenshotCapture? value)
    {
        SelectedCaptureChangedForCanvas?.Invoke(value);
    }

    public async Task InitializeAsync()
    {
        Settings = await _repository.LoadSettingsAsync();
        License = await _repository.LoadLicenseAsync();

        await RefreshRecentSessionsAsync();

        // Automatic SQLite session recovery on startup
        var recent = await _repository.GetMostRecentSessionAsync();
        if (recent is not null)
        {
            await LoadSessionByIdAsync(recent.Id);
            StatusBarMessage = Strings.Format("StatusRecoveredFmt", recent.Name, TotalCount);
        }
        else
        {
            StatusBarMessage = Strings.Get("StatusBarReady");
            NotifyDashboardMetrics();
        }
    }

    public async Task RefreshRecentSessionsAsync()
    {
        var list = await _repository.GetAllSessionsAsync();
        RecentSessions.Clear();
        foreach (var s in list)
        {
            RecentSessions.Add(s);
        }
    }

    public async Task LoadSessionByIdAsync(string sessionId)
    {
        var loaded = await _repository.LoadFullSessionAsync(sessionId);
        if (loaded is null) return;

        var (session, items) = loaded.Value;
        CurrentSession = session;
        CurrentMapping = DeserializeMapping(session.ColumnMappingJson);

        AllTestCases.Clear();
        foreach (var item in items)
        {
            AllTestCases.Add(new TestCaseRowViewModel(item));
        }

        ApplyFilter();

        var restoreTarget = AllTestCases.FirstOrDefault(t => t.Id == session.LastActiveTestCaseId)
                            ?? AllTestCases.FirstOrDefault(t => t.Status == TestStatus.NotRun)
                            ?? AllTestCases.FirstOrDefault();
        SelectedTestCase = restoreTarget;

        NotifyDashboardMetrics();
    }

    public async Task ImportNewSessionAsync(string sourceWorkbookPath, string sessionName, string clientName, string envName, string testerId, ColumnMapping mapping)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        var workingCopyPath = Path.Combine(_paths.WorkbooksDirectory, $"{sessionId}_{Path.GetFileName(sourceWorkbookPath)}");
        File.Copy(sourceWorkbookPath, workingCopyPath, overwrite: true);

        var session = new TestSession
        {
            Id = sessionId,
            Name = string.IsNullOrWhiteSpace(sessionName) ? Path.GetFileNameWithoutExtension(sourceWorkbookPath) : sessionName.Trim(),
            ClientName = clientName.Trim(),
            EnvironmentName = string.IsNullOrWhiteSpace(envName) ? "UAT" : envName.Trim(),
            TesterId = string.IsNullOrWhiteSpace(testerId) ? Settings.DefaultTesterId : testerId.Trim(),
            SourceWorkbookPath = sourceWorkbookPath,
            WorkingWorkbookPath = workingCopyPath,
            ColumnMappingJson = JsonSerializer.Serialize(mapping, JsonOptions),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        var items = _excelService.ImportTestCases(workingCopyPath, mapping, sessionId, session.TesterId);
        await _repository.SaveSessionAsync(session, items);
        await RefreshRecentSessionsAsync();
        await LoadSessionByIdAsync(sessionId);
        StatusBarMessage = Strings.Format("StatusImportedFmt", items.Count, Path.GetFileName(sourceWorkbookPath));
    }

    public async Task LoadSampleWorkbookAsync()
    {
        var samplePath = Path.Combine(_paths.WorkbooksDirectory, "Sample_SAP_OTC_UAT_Workbook.xlsx");
        SampleWorkbookGenerator.CreateSampleWorkbook(samplePath);
        var previews = _excelService.InspectWorkbook(samplePath);
        var firstSheet = previews.First();

        await ImportNewSessionAsync(
            samplePath,
            "SAP S/4HANA Order-to-Cash UAT",
            "Northwind Manufacturing Ltd.",
            "S4H-QAS-200",
            Settings.DefaultTesterId,
            firstSheet.SuggestedMapping);
    }

    public async Task SetVerdictAsync(TestStatus status)
    {
        if (SelectedTestCase is null || CurrentSession is null) return;

        if (!TrialAndLicenseService.CanExecuteOrExportIndex(License, SelectedTestCase.DisplayOrder))
        {
            StatusBarMessage = Strings.Get("StatusTrialVerdictLimit");
            TrialLimitReachedRequested?.Invoke();
            return;
        }

        SelectedTestCase.Status = status;
        SelectedTestCase.ExecutedAt = DateTimeOffset.UtcNow;
        SelectedTestCase.TesterId = CurrentSession.TesterId;

        await _repository.UpsertTestCaseAsync(SelectedTestCase.Model);
        NotifyDashboardMetrics();
        StatusBarMessage = Strings.Format("StatusMarkedFmt", SelectedTestCase.TestCaseId, SelectedTestCase.StepNumber, status.ToDisplayString());

        if (Settings.AutoAdvanceOnPass && status == TestStatus.Pass)
        {
            SelectNextStep();
        }
    }

    public async Task SaveCurrentStepDetailsAsync()
    {
        if (SelectedTestCase is null) return;
        await _repository.UpsertTestCaseAsync(SelectedTestCase.Model);
    }

    public async Task<ScreenshotCapture?> CaptureForSelectedStepAsync(CaptureMode mode, Func<Task<Rectangle?>> prepareCaptureAsync)
    {
        if (IsBusy) return null;

        var testCase = SelectedTestCase;
        var session = CurrentSession;
        if (testCase is null || session is null)
        {
            StatusBarMessage = Strings.Get("StatusSelectStepBeforeCapture");
            return null;
        }

        try
        {
            IsBusy = true;
            if (!TrialAndLicenseService.CanExecuteOrExportIndex(License, testCase.DisplayOrder))
            {
                StatusBarMessage = Strings.Get("StatusTrialCaptureLimit");
                TrialLimitReachedRequested?.Invoke();
                return null;
            }

            var nextSeq = checked(testCase.Captures.Select(c => c.SequenceOrder).DefaultIfEmpty().Max() + 1);
            var lastEvidenceNumber = AllTestCases.SelectMany(t => t.Captures)
                .Select(c => ParseEvidenceNumber(c.EvidenceCode)).DefaultIfEmpty().Max();
            var evidenceCode = FormattableString.Invariant($"EV-{checked(lastEvidenceNumber + 1):000}");
            var testerId = session.TesterId;
            var stampWatermark = Settings.StampMetadataWatermark;

            var explicitRegion = await prepareCaptureAsync();
            if (mode == CaptureMode.Region && explicitRegion is null)
                return null;

            var capture = await _captureService.CaptureAsync(
                mode,
                session.Id,
                testCase.Id,
                evidenceCode,
                nextSeq,
                testerId,
                stampWatermark,
                explicitRegion);

            await _repository.UpsertCaptureAsync(capture, session.Id);

            // The same session can have been reloaded while Windows was capturing.
            var activeTestCase = CurrentSession?.Id == session.Id
                ? AllTestCases.FirstOrDefault(row => row.Id == testCase.Id) ?? testCase
                : testCase;
            activeTestCase.Model.Captures.Add(capture);
            activeTestCase.Captures.Add(capture);
            activeTestCase.NotifyCapturesChanged();

            if (!activeTestCase.ExecutedAt.HasValue)
            {
                activeTestCase.ExecutedAt = capture.CapturedAt;
                activeTestCase.TesterId = testerId;
                await _repository.UpsertTestCaseAsync(activeTestCase.Model);
            }

            if (ReferenceEquals(SelectedTestCase, activeTestCase))
                SelectedCapture = capture;
            NotifyDashboardMetrics();
            StatusBarMessage = Strings.Format("StatusCapturedFmt", capture.EvidenceCode, capture.Width, capture.Height, capture.WindowTitle);
            return capture;
        }
        catch (Exception ex)
        {
            StatusBarMessage = Strings.Format("StatusCaptureFailedFmt", ex.Message);
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static long ParseEvidenceNumber(string evidenceCode)
    {
        return evidenceCode.StartsWith("EV-", StringComparison.OrdinalIgnoreCase)
            && long.TryParse(evidenceCode.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;
    }

    public async Task CommitAnnotationsAsync(string annotationsJson)
    {
        if (SelectedCapture is null || CurrentSession is null) return;
        SelectedCapture.AnnotationsJson = annotationsJson;
        await _repository.UpsertCaptureAsync(SelectedCapture, CurrentSession.Id);
        StatusBarMessage = Strings.Format("StatusSavedAnnotationsFmt", SelectedCapture.EvidenceCode);
    }

    public async Task DeleteSelectedCaptureAsync()
    {
        if (SelectedTestCase is null || SelectedCapture is null) return;

        var cap = SelectedCapture;
        SelectedTestCase.Model.Captures.Remove(cap);
        SelectedTestCase.Captures.Remove(cap);
        SelectedTestCase.NotifyCapturesChanged();
        await _repository.DeleteCaptureAsync(cap.Id);

        TryDeleteFile(cap.RawImagePath);
        TryDeleteFile(cap.AnnotatedImagePath);

        SelectedCapture = SelectedTestCase.Captures.FirstOrDefault();
        StatusBarMessage = Strings.Format("StatusDeletedCaptureFmt", cap.EvidenceCode);
    }

    public void SelectNextStep()
    {
        if (FilteredTestCases.Count == 0) return;
        if (SelectedTestCase is null)
        {
            SelectedTestCase = FilteredTestCases[0];
            return;
        }

        var idx = FilteredTestCases.IndexOf(SelectedTestCase);
        if (idx >= 0 && idx + 1 < FilteredTestCases.Count)
        {
            SelectedTestCase = FilteredTestCases[idx + 1];
        }
    }

    public void SelectPreviousStep()
    {
        if (FilteredTestCases.Count == 0) return;
        if (SelectedTestCase is null)
        {
            SelectedTestCase = FilteredTestCases[0];
            return;
        }

        var idx = FilteredTestCases.IndexOf(SelectedTestCase);
        if (idx > 0)
        {
            SelectedTestCase = FilteredTestCases[idx - 1];
        }
    }

    public async Task UpdateSettingsAsync(AppSettings newSettings)
    {
        Settings = newSettings;
        await _repository.SaveSettingsAsync(newSettings);
        LocalizationManager.Instance.ApplyLanguage(newSettings.LanguageCode);
        _hotkeyManager.RebindCaptureHotkey(newSettings.HotkeyModifiers, newSettings.HotkeyKey);

        if (CurrentSession is not null)
        {
            CurrentSession.TesterId = newSettings.DefaultTesterId;
            await _repository.UpsertSessionAsync(CurrentSession);
        }

        SelectedCaptureChangedForCanvas?.Invoke(SelectedCapture);
        OnPropertyChanged(nameof(HotkeyLabel));
        OnPropertyChanged(nameof(CaptureActiveWindowButtonText));
        OnPropertyChanged(nameof(StatusBarFooterText));
        OnPropertyChanged(nameof(SessionSubtitle));
        StatusBarMessage = Strings.Format("StatusSettingsSavedFmt", HotkeyLabel);
    }

    public async Task ApplyLicenseAsync(LicenseInfo licenseInfo)
    {
        License = licenseInfo;
        await _repository.SaveLicenseAsync(licenseInfo);
        NotifyDashboardMetrics();
        StatusBarMessage = Strings.Format("StatusLicenseUpdatedFmt", LicenseBadgeText);
    }

    public void RefreshAllLocalizedText()
    {
        foreach (var item in AllTestCases)
        {
            item.RefreshLocalization();
        }
        OnPropertyChanged(nameof(HotkeyLabel));
        OnPropertyChanged(nameof(CaptureActiveWindowButtonText));
        OnPropertyChanged(nameof(StatusBarFooterText));
        NotifyDashboardMetrics();
    }

    public void ApplyFilter()
    {
        var query = SearchQuery.Trim();
        FilteredTestCases.Clear();

        foreach (var item in AllTestCases)
        {
            var matchesStatus = StatusFilter switch
            {
                "Pass" => item.Status == TestStatus.Pass,
                "Fail" => item.Status == TestStatus.Fail,
                "Blocked" => item.Status == TestStatus.Blocked,
                "NotRun" or "Not Run" => item.Status == TestStatus.NotRun,
                _ => true
            };

            if (!matchesStatus) continue;

            if (!string.IsNullOrEmpty(query))
            {
                var hit = item.TestCaseId.Contains(query, StringComparison.OrdinalIgnoreCase)
                          || item.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                          || item.StepDescription.Contains(query, StringComparison.OrdinalIgnoreCase)
                          || item.ExpectedResult.Contains(query, StringComparison.OrdinalIgnoreCase);
                if (!hit) continue;
            }

            FilteredTestCases.Add(item);
        }
    }

    public void NotifyDashboardMetrics()
    {
        OnPropertyChanged(nameof(HasActiveSession));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(PassCount));
        OnPropertyChanged(nameof(FailCount));
        OnPropertyChanged(nameof(BlockedCount));
        OnPropertyChanged(nameof(NotRunCount));
        OnPropertyChanged(nameof(CompletedCount));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(SessionTitle));
        OnPropertyChanged(nameof(SessionSubtitle));
        OnPropertyChanged(nameof(LicenseBadgeText));
        OnPropertyChanged(nameof(LicenseBadgeBg));
        OnPropertyChanged(nameof(LicenseBadgeFg));
    }

    private static ColumnMapping DeserializeMapping(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ColumnMapping>(json, JsonOptions) ?? new ColumnMapping();
        }
        catch
        {
            return new ColumnMapping();
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }
}
