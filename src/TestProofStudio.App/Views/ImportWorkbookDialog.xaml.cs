using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;
using TestProofStudio.Core.Services;

namespace TestProofStudio.App.Views;

public partial class ImportWorkbookDialog : Window
{
    private readonly ExcelWorkbookService _excelService;
    private IReadOnlyList<WorkbookSheetPreview> _sheets = [];
    private WorkbookSheetPreview? _activePreview;
    private bool _suppressSelectionEvents;

    public string SelectedWorkbookPath { get; private set; } = string.Empty;
    public string SessionName => SessionNameBox.Text.Trim();
    public string ClientName => ClientNameBox.Text.Trim();
    public string EnvironmentName => EnvNameBox.Text.Trim();
    public string TesterId => TesterIdBox.Text.Trim();
    public ColumnMapping? ResultMapping { get; private set; }

    public ImportWorkbookDialog(ExcelWorkbookService excelService, string defaultTesterId)
    {
        InitializeComponent();
        _excelService = excelService;
        TesterIdBox.Text = defaultTesterId;
        for (var r = 1; r <= 12; r++)
        {
            HeaderRowCombo.Items.Add(r);
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Client Excel Test Case Workbook",
            Filter = "Excel Workbooks (*.xlsx)|*.xlsx|All Files (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) != true) return;
        LoadWorkbook(dlg.FileName);
    }

    public void LoadWorkbook(string filePath)
    {
        try
        {
            SelectedWorkbookPath = filePath;
            FilePathBox.Text = filePath;
            if (string.IsNullOrWhiteSpace(SessionNameBox.Text))
            {
                SessionNameBox.Text = Path.GetFileNameWithoutExtension(filePath).Replace('_', ' ');
            }

            _sheets = _excelService.InspectWorkbook(filePath);
            _suppressSelectionEvents = true;
            SheetCombo.ItemsSource = _sheets.Select(s => s.SheetName).ToList();
            if (_sheets.Count > 0)
            {
                SheetCombo.SelectedIndex = 0;
                ApplySheetPreview(_sheets[0]);
            }
            _suppressSelectionEvents = false;
            ImportButton.IsEnabled = _sheets.Count > 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not read Excel workbook:\n{ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SheetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionEvents || SheetCombo.SelectedItem is not string sheetName) return;
        var match = _sheets.FirstOrDefault(s => s.SheetName == sheetName);
        if (match is not null)
        {
            _suppressSelectionEvents = true;
            ApplySheetPreview(match);
            _suppressSelectionEvents = false;
        }
    }

    private void HeaderRowCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionEvents || HeaderRowCombo.SelectedItem is not int headerRow || _activePreview is null) return;
        var updated = _excelService.InspectSheetWithHeaderRow(SelectedWorkbookPath, _activePreview.SheetName, headerRow);
        _suppressSelectionEvents = true;
        ApplySheetPreview(updated);
        _suppressSelectionEvents = false;
    }

    private void ApplySheetPreview(WorkbookSheetPreview preview)
    {
        _activePreview = preview;
        HeaderRowCombo.SelectedItem = preview.DetectedHeaderRow;
        PreviewTitle.Text = $"Preview: {preview.SheetName} ({preview.TotalRows} rows × {preview.TotalColumns} cols)";

        var inputOptions = new List<ColumnOption> { new(0, Strings.Get("ColOptionNone")) };
        var outputOptions = new List<ColumnOption> { new(0, Strings.Get("ColOptionAutoCreate")) };

        foreach (var col in preview.Columns)
        {
            var opt = new ColumnOption(col.ColumnIndex, col.DisplayLabel);
            inputOptions.Add(opt);
            outputOptions.Add(opt);
        }

        BindMappingCombo(TcIdCombo, inputOptions, preview.SuggestedMapping.TestCaseIdColumn);
        BindMappingCombo(TitleCombo, inputOptions, preview.SuggestedMapping.TitleColumn);
        BindMappingCombo(StepNoCombo, inputOptions, preview.SuggestedMapping.StepNumberColumn);
        BindMappingCombo(StepDescCombo, inputOptions, preview.SuggestedMapping.StepDescriptionColumn);
        BindMappingCombo(ExpectedCombo, inputOptions, preview.SuggestedMapping.ExpectedResultColumn);

        BindMappingCombo(StatusCombo, outputOptions, preview.SuggestedMapping.StatusColumn);
        BindMappingCombo(ActualCombo, outputOptions, preview.SuggestedMapping.ActualResultColumn);
        BindMappingCombo(NotesCombo, outputOptions, preview.SuggestedMapping.NotesColumn);
        BindMappingCombo(EvidenceCombo, outputOptions, preview.SuggestedMapping.EvidenceRefColumn);

        // Build DataTable for preview grid
        var dt = new DataTable();
        dt.Columns.Add("Row", typeof(int));
        foreach (var col in preview.Columns)
        {
            var name = string.IsNullOrWhiteSpace(col.HeaderText) ? $"Col {col.ColumnLetter}" : $"{col.ColumnLetter}: {col.HeaderText}";
            if (dt.Columns.Contains(name)) name = $"{name} ({col.ColumnLetter})";
            dt.Columns.Add(name, typeof(string));
        }

        for (var r = 0; r < preview.PreviewRows.Count; r++)
        {
            var values = new object[preview.Columns.Count + 1];
            values[0] = r + 1;
            var rowCells = preview.PreviewRows[r];
            for (var c = 0; c < preview.Columns.Count; c++)
            {
                values[c + 1] = c < rowCells.Count ? rowCells[c] : string.Empty;
            }
            dt.Rows.Add(values);
        }

        PreviewGrid.ItemsSource = dt.DefaultView;
        SummaryText.Text = Strings.Format("ImportSummaryFmt", preview.DetectedHeaderRow, Math.Max(0, preview.TotalRows - preview.DetectedHeaderRow));
    }

    private static void BindMappingCombo(ComboBox combo, List<ColumnOption> options, int selectedIndex)
    {
        combo.ItemsSource = options;
        combo.DisplayMemberPath = nameof(ColumnOption.Label);
        combo.SelectedValuePath = nameof(ColumnOption.Index);
        combo.SelectedValue = selectedIndex;
        if (combo.SelectedIndex < 0) combo.SelectedIndex = 0;
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        if (_activePreview is null || string.IsNullOrWhiteSpace(SelectedWorkbookPath))
        {
            return;
        }

        var headerRow = HeaderRowCombo.SelectedItem is int hr ? hr : _activePreview.DetectedHeaderRow;
        var map = new ColumnMapping
        {
            SheetName = _activePreview.SheetName,
            HeaderRow = headerRow,
            DataStartRow = headerRow + 1,
            TestCaseIdColumn = (int)(TcIdCombo.SelectedValue ?? 0),
            TitleColumn = (int)(TitleCombo.SelectedValue ?? 0),
            StepNumberColumn = (int)(StepNoCombo.SelectedValue ?? 0),
            StepDescriptionColumn = (int)(StepDescCombo.SelectedValue ?? 0),
            ExpectedResultColumn = (int)(ExpectedCombo.SelectedValue ?? 0),
            StatusColumn = (int)(StatusCombo.SelectedValue ?? 0),
            ActualResultColumn = (int)(ActualCombo.SelectedValue ?? 0),
            NotesColumn = (int)(NotesCombo.SelectedValue ?? 0),
            EvidenceRefColumn = (int)(EvidenceCombo.SelectedValue ?? 0),
            TimestampColumn = _activePreview.SuggestedMapping.TimestampColumn,
            TesterIdColumn = _activePreview.SuggestedMapping.TesterIdColumn
        };

        if (map.StepDescriptionColumn == 0 && map.TitleColumn == 0 && map.TestCaseIdColumn == 0)
        {
            MessageBox.Show(this, Strings.Get("ImportMappingRequiredBody"), Strings.Get("ImportMappingRequiredTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultMapping = map;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private sealed record ColumnOption(int Index, string Label);
}
