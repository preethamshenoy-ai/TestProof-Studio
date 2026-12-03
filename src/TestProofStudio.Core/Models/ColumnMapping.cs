namespace TestProofStudio.Core.Models;

/// <summary>
/// Maps columns from a client's Excel worksheet (1-based column indexes, 0 = unmapped)
/// so TestProof Studio can import test cases and round-trip results into the exact original workbook.
/// </summary>
public sealed class ColumnMapping
{
    public string SheetName { get; set; } = string.Empty;
    public int HeaderRow { get; set; } = 1;
    public int DataStartRow { get; set; } = 2;

    // Input columns
    public int TestCaseIdColumn { get; set; }
    public int TitleColumn { get; set; }
    public int StepNumberColumn { get; set; }
    public int StepDescriptionColumn { get; set; }
    public int ExpectedResultColumn { get; set; }

    // Output / round-trip columns (if 0 during import, exporter can optionally create new columns at the end)
    public int ActualResultColumn { get; set; }
    public int StatusColumn { get; set; }
    public int NotesColumn { get; set; }
    public int TimestampColumn { get; set; }
    public int TesterIdColumn { get; set; }
    public int EvidenceRefColumn { get; set; }
}

public sealed class WorkbookColumnInfo
{
    public int ColumnIndex { get; init; }
    public string ColumnLetter { get; init; } = string.Empty;
    public string HeaderText { get; init; } = string.Empty;
    public string DisplayLabel => string.IsNullOrWhiteSpace(HeaderText)
        ? $"Column {ColumnLetter}"
        : $"{ColumnLetter}: {HeaderText}";
}

public sealed class WorkbookSheetPreview
{
    public string SheetName { get; init; } = string.Empty;
    public int TotalRows { get; init; }
    public int TotalColumns { get; init; }
    public int DetectedHeaderRow { get; init; } = 1;
    public IReadOnlyList<WorkbookColumnInfo> Columns { get; init; } = [];
    public IReadOnlyList<IReadOnlyList<string>> PreviewRows { get; init; } = [];
    public ColumnMapping SuggestedMapping { get; init; } = new();
}
