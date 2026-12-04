using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.App.ViewModels;

public sealed partial class TestCaseRowViewModel : ObservableObject
{
    public TestCaseItem Model { get; }

    public TestCaseRowViewModel(TestCaseItem model)
    {
        Model = model;
        Captures = new ObservableCollection<ScreenshotCapture>(model.Captures);
    }

    public string Id => Model.Id;
    public int DisplayOrder => Model.DisplayOrder;
    public string TestCaseId => Model.TestCaseId;
    public string Title => Model.Title;
    public string StepNumber => Model.StepNumber;
    public string StepDescription => Model.StepDescription;
    public string ExpectedResult => Model.ExpectedResult;

    public ObservableCollection<ScreenshotCapture> Captures { get; }

    public TestStatus Status
    {
        get => Model.Status;
        set
        {
            if (Model.Status != value)
            {
                Model.Status = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(StatusColorHex));
                OnPropertyChanged(nameof(StatusBgHex));
            }
        }
    }

    public string ActualResult
    {
        get => Model.ActualResult;
        set
        {
            if (Model.ActualResult != value)
            {
                Model.ActualResult = value;
                OnPropertyChanged();
            }
        }
    }

    public string Notes
    {
        get => Model.Notes;
        set
        {
            if (Model.Notes != value)
            {
                Model.Notes = value;
                OnPropertyChanged();
            }
        }
    }

    public DateTimeOffset? ExecutedAt
    {
        get => Model.ExecutedAt;
        set
        {
            Model.ExecutedAt = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExecutedAtDisplay));
        }
    }

    public string TesterId
    {
        get => Model.TesterId;
        set
        {
            Model.TesterId = value;
            OnPropertyChanged();
        }
    }

    public int CaptureCount => Captures.Count;
    public string CaptureBadge => Captures.Count == 0 ? string.Empty : Strings.Format("CaptureCountFmt", Captures.Count);

    public string StatusLabel => Status.ToDisplayString();

    public string StatusColorHex => Status switch
    {
        TestStatus.Pass => "#34D399",
        TestStatus.Fail => "#F87171",
        TestStatus.Blocked => "#FBBF24",
        _ => "#94A3B8"
    };

    public string StatusBgHex => Status switch
    {
        TestStatus.Pass => "#064E3B",
        TestStatus.Fail => "#7F1D1D",
        TestStatus.Blocked => "#78350F",
        _ => "#1E293B"
    };

    public string ExecutedAtDisplay => ExecutedAt.HasValue
        ? ExecutedAt.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
        : Strings.Get("NotExecuted");

    public void NotifyCapturesChanged()
    {
        OnPropertyChanged(nameof(CaptureCount));
        OnPropertyChanged(nameof(CaptureBadge));
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(CaptureBadge));
        OnPropertyChanged(nameof(ExecutedAtDisplay));
    }
}
