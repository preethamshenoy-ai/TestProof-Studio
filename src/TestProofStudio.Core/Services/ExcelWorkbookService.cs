using System.Globalization;
using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;

namespace TestProofStudio.Core.Services;

public sealed class ExcelWorkbookService
{
    public IReadOnlyList<WorkbookSheetPreview> InspectWorkbook(string workbookPath, int maxPreviewRows = 15)
    {
        if (!File.Exists(workbookPath))
        {
            throw new FileNotFoundException("Excel workbook not found.", workbookPath);
        }

        using var stream = new FileStream(workbookPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(stream);

        var sheets = new List<WorkbookSheetPreview>();
        foreach (var ws in workbook.Worksheets)
        {
            var rangeUsed = ws.RangeUsed();
            if (rangeUsed is null)
            {
                sheets.Add(new WorkbookSheetPreview
                {
                    SheetName = ws.Name,
                    TotalRows = 0,
                    TotalColumns = 0,
                    DetectedHeaderRow = 1,
                    SuggestedMapping = new ColumnMapping { SheetName = ws.Name }
                });
                continue;
            }

            var lastRow = rangeUsed.LastRow().RowNumber();
            var lastCol = rangeUsed.LastColumn().ColumnNumber();
            var headerRow = DetectHeaderRow(ws, lastRow, lastCol);

            var columns = new List<WorkbookColumnInfo>();
            for (var c = 1; c <= lastCol; c++)
            {
                var headerText = ws.Cell(headerRow, c).GetFormattedString().Trim();
                columns.Add(new WorkbookColumnInfo
                {
                    ColumnIndex = c,
                    ColumnLetter = XLHelper.GetColumnLetterFromNumber(c),
                    HeaderText = headerText
                });
            }

            var previewRows = new List<IReadOnlyList<string>>();
            var limitRow = Math.Min(lastRow, maxPreviewRows);
            for (var r = 1; r <= limitRow; r++)
            {
                var rowValues = new List<string>(lastCol);
                for (var c = 1; c <= lastCol; c++)
                {
                    rowValues.Add(ws.Cell(r, c).GetFormattedString().Trim());
                }
                previewRows.Add(rowValues);
            }

            var suggested = SuggestColumnMapping(ws.Name, headerRow, columns);
            sheets.Add(new WorkbookSheetPreview
            {
                SheetName = ws.Name,
                TotalRows = lastRow,
                TotalColumns = lastCol,
                DetectedHeaderRow = headerRow,
                Columns = columns,
                PreviewRows = previewRows,
                SuggestedMapping = suggested
            });
        }

        return sheets;
    }

    public WorkbookSheetPreview InspectSheetWithHeaderRow(string workbookPath, string sheetName, int headerRow, int maxPreviewRows = 15)
    {
        using var stream = new FileStream(workbookPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(stream);
        var ws = workbook.Worksheet(sheetName);
        var rangeUsed = ws.RangeUsed();
        if (rangeUsed is null)
        {
            return new WorkbookSheetPreview
            {
                SheetName = ws.Name,
                DetectedHeaderRow = headerRow,
                SuggestedMapping = new ColumnMapping { SheetName = ws.Name, HeaderRow = headerRow, DataStartRow = headerRow + 1 }
            };
        }

        var lastRow = rangeUsed.LastRow().RowNumber();
        var lastCol = rangeUsed.LastColumn().ColumnNumber();
        headerRow = Math.Clamp(headerRow, 1, lastRow);

        var columns = new List<WorkbookColumnInfo>();
        for (var c = 1; c <= lastCol; c++)
        {
            columns.Add(new WorkbookColumnInfo
            {
                ColumnIndex = c,
                ColumnLetter = XLHelper.GetColumnLetterFromNumber(c),
                HeaderText = ws.Cell(headerRow, c).GetFormattedString().Trim()
            });
        }

        var previewRows = new List<IReadOnlyList<string>>();
        var limitRow = Math.Min(lastRow, maxPreviewRows);
        for (var r = 1; r <= limitRow; r++)
        {
            var rowValues = new List<string>(lastCol);
            for (var c = 1; c <= lastCol; c++)
            {
                rowValues.Add(ws.Cell(r, c).GetFormattedString().Trim());
            }
            previewRows.Add(rowValues);
        }

        return new WorkbookSheetPreview
        {
            SheetName = ws.Name,
            TotalRows = lastRow,
            TotalColumns = lastCol,
            DetectedHeaderRow = headerRow,
            Columns = columns,
            PreviewRows = previewRows,
            SuggestedMapping = SuggestColumnMapping(ws.Name, headerRow, columns)
        };
    }

    public List<TestCaseItem> ImportTestCases(string workbookPath, ColumnMapping mapping, string sessionId, string defaultTesterId)
    {
        using var stream = new FileStream(workbookPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(stream);
        var ws = workbook.Worksheet(mapping.SheetName);
        var rangeUsed = ws.RangeUsed();
        if (rangeUsed is null)
        {
            return [];
        }

        var lastRow = rangeUsed.LastRow().RowNumber();
        var startRow = Math.Max(mapping.DataStartRow, mapping.HeaderRow + 1);
        var items = new List<TestCaseItem>();
        var lastKnownTcId = string.Empty;
        var lastKnownTitle = string.Empty;
        var displayOrder = 0;

        for (var r = startRow; r <= lastRow; r++)
        {
            var tcId = ReadCell(ws, r, mapping.TestCaseIdColumn);
            var title = ReadCell(ws, r, mapping.TitleColumn);
            var stepNo = ReadCell(ws, r, mapping.StepNumberColumn);
            var stepDesc = ReadCell(ws, r, mapping.StepDescriptionColumn);
            var expected = ReadCell(ws, r, mapping.ExpectedResultColumn);
            var actual = ReadCell(ws, r, mapping.ActualResultColumn);
            var statusRaw = ReadCell(ws, r, mapping.StatusColumn);
            var notes = ReadCell(ws, r, mapping.NotesColumn);
            var tester = ReadCell(ws, r, mapping.TesterIdColumn);

            if (string.IsNullOrWhiteSpace(tcId) &&
                string.IsNullOrWhiteSpace(title) &&
                string.IsNullOrWhiteSpace(stepNo) &&
                string.IsNullOrWhiteSpace(stepDesc) &&
                string.IsNullOrWhiteSpace(expected))
            {
                continue;
            }

            // Skip summary/footer/section-header rows where step details are completely blank
            if ((mapping.StepDescriptionColumn > 0 || mapping.ExpectedResultColumn > 0) &&
                string.IsNullOrWhiteSpace(stepDesc) &&
                string.IsNullOrWhiteSpace(expected) &&
                string.IsNullOrWhiteSpace(stepNo))
            {
                continue;
            }

            // Many SAP/UAT client workbooks only fill TC ID / Title on the first step row of a test case.
            if (!string.IsNullOrWhiteSpace(tcId))
            {
                lastKnownTcId = tcId;
            }
            else if (!string.IsNullOrWhiteSpace(lastKnownTcId))
            {
                tcId = lastKnownTcId;
            }
            else
            {
                tcId = $"TC-{displayOrder + 1:000}";
            }

            if (!string.IsNullOrWhiteSpace(title))
            {
                lastKnownTitle = title;
            }
            else if (!string.IsNullOrWhiteSpace(lastKnownTitle))
            {
                title = lastKnownTitle;
            }

            items.Add(new TestCaseItem
            {
                SessionId = sessionId,
                DisplayOrder = displayOrder++,
                SourceRowIndex = r,
                SheetName = ws.Name,
                TestCaseId = tcId,
                Title = title,
                StepNumber = string.IsNullOrWhiteSpace(stepNo) ? displayOrder.ToString(CultureInfo.InvariantCulture) : stepNo,
                StepDescription = stepDesc,
                ExpectedResult = expected,
                ActualResult = actual,
                Status = TestStatusExtensions.ParseStatus(statusRaw),
                Notes = notes,
                TesterId = string.IsNullOrWhiteSpace(tester) ? defaultTesterId : tester
            });
        }

        return items;
    }

    /// <summary>
    /// Round-trips execution results, timestamps, tester IDs, evidence references, and embedded screenshots
    /// directly back into a copy of the client's original Excel workbook without breaking existing formulas or styles.
    /// </summary>
    public string ExportRoundTripWorkbook(
        string workingOrSourceWorkbookPath,
        string destinationPath,
        TestSession session,
        ColumnMapping mapping,
        IReadOnlyList<TestCaseItem> testCases,
        IReadOnlyDictionary<string, string> renderedScreenshotPaths)
    {
        var destDir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        File.Copy(workingOrSourceWorkbookPath, destinationPath, overwrite: true);

        using var workbook = new XLWorkbook(destinationPath);
        var ws = workbook.Worksheets.FirstOrDefault(w => string.Equals(w.Name, mapping.SheetName, StringComparison.OrdinalIgnoreCase))
                 ?? workbook.Worksheets.First();

        var headerRow = Math.Max(1, mapping.HeaderRow);
        var nextCol = (ws.RangeUsed()?.LastColumn().ColumnNumber() ?? 1) + 1;

        var statusCol = EnsureOutputColumn(ws, headerRow, mapping.StatusColumn, Strings.Get("ColStatus").Split(' ')[0], ref nextCol);
        var actualCol = EnsureOutputColumn(ws, headerRow, mapping.ActualResultColumn, Strings.Get("ColActual"), ref nextCol);
        var notesCol = EnsureOutputColumn(ws, headerRow, mapping.NotesColumn, Strings.Get("ColNotes"), ref nextCol);
        var timestampCol = EnsureOutputColumn(ws, headerRow, mapping.TimestampColumn, Strings.Get("ExcelExecutedAtCol"), ref nextCol);
        var testerCol = EnsureOutputColumn(ws, headerRow, mapping.TesterIdColumn, Strings.Get("ImportTesterId"), ref nextCol);
        var evidenceCol = EnsureOutputColumn(ws, headerRow, mapping.EvidenceRefColumn, Strings.Get("ColEvidenceRef"), ref nextCol);

        const string defaultEvidenceSheetName = "TestProof Evidence";
        var evidenceSheetName = defaultEvidenceSheetName;
        for (var suffix = 2; workbook.Worksheets.Contains(evidenceSheetName); suffix++)
        {
            evidenceSheetName = $"{defaultEvidenceSheetName} {suffix}";
        }

        var evSheet = workbook.Worksheets.Add(evidenceSheetName);
        BuildEvidenceSheetHeader(evSheet, session);
        var evRow = 5;

        foreach (var tc in testCases)
        {
            var r = tc.SourceRowIndex;
            if (r < 1)
            {
                continue;
            }

            // Status
            var statusCell = ws.Cell(r, statusCol);
            statusCell.Value = tc.Status.ToDisplayString();
            ApplyStatusStyle(statusCell, tc.Status);

            // Actual Result & Notes
            if (!string.IsNullOrWhiteSpace(tc.ActualResult))
            {
                ws.Cell(r, actualCol).Value = tc.ActualResult;
            }

            if (!string.IsNullOrWhiteSpace(tc.Notes))
            {
                ws.Cell(r, notesCol).Value = tc.Notes;
            }

            // Timestamp & Tester ID
            if (tc.ExecutedAt.HasValue)
            {
                ws.Cell(r, timestampCol).Value = tc.ExecutedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            }

            var testerVal = string.IsNullOrWhiteSpace(tc.TesterId) ? session.TesterId : tc.TesterId;
            if (tc.Status != TestStatus.NotRun || tc.Captures.Count > 0)
            {
                ws.Cell(r, testerCol).Value = testerVal;
            }

            // Evidence references & embedded screenshots on the TestProof Evidence sheet
            if (tc.Captures.Count > 0)
            {
                var firstEvidenceRow = evRow;
                var codes = string.Join(", ", tc.Captures.Select(c => c.EvidenceCode));
                var evRefCell = ws.Cell(r, evidenceCol);
                evRefCell.Value = codes;
                evRefCell.SetHyperlink(new XLHyperlink($"'{evidenceSheetName}'!A{firstEvidenceRow}"));
                evRefCell.Style.Font.FontColor = XLColor.FromHtml("#1D4ED8");
                evRefCell.Style.Font.Underline = XLFontUnderlineValues.Single;

                foreach (var cap in tc.Captures.OrderBy(c => c.SequenceOrder))
                {
                    evSheet.Cell(evRow, 1).Value = cap.EvidenceCode;
                    evSheet.Cell(evRow, 2).Value = tc.TestCaseId;
                    evSheet.Cell(evRow, 3).Value = tc.StepNumber;
                    evSheet.Cell(evRow, 4).Value = tc.Title;
                    evSheet.Cell(evRow, 5).Value = tc.Status.ToDisplayString();
                    ApplyStatusStyle(evSheet.Cell(evRow, 5), tc.Status);
                    evSheet.Cell(evRow, 6).Value = cap.CapturedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    evSheet.Cell(evRow, 7).Value = cap.WindowTitle;
                    evSheet.Cell(evRow, 8).Value = string.IsNullOrWhiteSpace(cap.TesterId) ? testerVal : cap.TesterId;
                    evSheet.Cell(evRow, 9).Value = string.IsNullOrWhiteSpace(tc.ActualResult) ? tc.Notes : tc.ActualResult;

                    var rowRange = evSheet.Range(evRow, 1, evRow, 10);
                    rowRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
                    rowRange.Style.Alignment.WrapText = true;
                    rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                    rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#E2E8F0");

                    if (renderedScreenshotPaths.TryGetValue(cap.Id, out var imgPath) && File.Exists(imgPath))
                    {
                        try
                        {
                            evSheet.Row(evRow).Height = 165;
                            var pic = evSheet.AddPicture(imgPath)
                                .MoveTo(evSheet.Cell(evRow, 10), 4, 4);

                            var maxW = 360.0;
                            var maxH = 205.0;
                            var scale = Math.Min(maxW / Math.Max(1, pic.OriginalWidth), maxH / Math.Max(1, pic.OriginalHeight));
                            scale = Math.Min(1.0, scale);
                            pic.Scale(scale, true);
                        }
                        catch
                        {
                            evSheet.Cell(evRow, 10).Value = Path.GetFileName(imgPath);
                        }
                    }

                    evRow++;
                }
            }
            else if (tc.Status != TestStatus.NotRun)
            {
                ws.Cell(r, evidenceCol).Value = Strings.Get("ExcelNoScreenshot");
            }
        }

        evSheet.Columns(1, 9).AdjustToContents(4, Math.Max(4, evRow - 1));
        evSheet.Column(4).Width = Math.Min(36, Math.Max(20, evSheet.Column(4).Width));
        evSheet.Column(7).Width = Math.Min(38, Math.Max(22, evSheet.Column(7).Width));
        evSheet.Column(9).Width = Math.Min(38, Math.Max(22, evSheet.Column(9).Width));
        evSheet.Column(10).Width = 54;

        workbook.Save();
        return destinationPath;
    }

    private static void BuildEvidenceSheetHeader(IXLWorksheet evSheet, TestSession session)
    {
        evSheet.Cell(1, 1).Value = Strings.Format("ExcelEvidenceAuditTitleFmt", session.Name);
        evSheet.Range(1, 1, 1, 10).Merge();
        evSheet.Cell(1, 1).Style.Font.Bold = true;
        evSheet.Cell(1, 1).Style.Font.FontSize = 14;
        evSheet.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#0F172A");

        var generatedText = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        evSheet.Cell(2, 1).Value = $"{Strings.Get("ImportClientName")}: {session.ClientName} | {Strings.Get("ImportEnvironment")}: {session.EnvironmentName} | {Strings.Get("ImportTesterId")}: {session.TesterId} | {Strings.Get("ReportGenerated")}: {generatedText}";
        evSheet.Range(2, 1, 2, 10).Merge();
        evSheet.Cell(2, 1).Style.Font.FontSize = 10;
        evSheet.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#475569");

        string[] headers =
        [
            Strings.Get("ExcelEvidenceCodeCol"),
            Strings.Get("ColTestCaseId"),
            Strings.Get("ColStepNo"),
            Strings.Get("ColTitle"),
            Strings.Get("StatusAll") == "All" ? "Status" : Strings.Get("ColStatus").Split(' ')[0],
            Strings.Get("ExcelCapturedAtCol"),
            Strings.Get("ExcelWindowTitleCol"),
            Strings.Get("ImportTesterId"),
            $"{Strings.Get("ColActual")} / {Strings.Get("ColNotes")}",
            Strings.Get("ReportScreenshots")
        ];

        for (var i = 0; i < headers.Length; i++)
        {
            var cell = evSheet.Cell(4, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F172A");
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
        evSheet.Row(4).Height = 24;
        evSheet.SheetView.FreezeRows(4);
    }

    private static int EnsureOutputColumn(IXLWorksheet ws, int headerRow, int mappedColumn, string fallbackHeader, ref int nextCol)
    {
        if (mappedColumn > 0)
        {
            return mappedColumn;
        }

        // Check if a column with the exact fallback header already exists (idempotent re-exports)
        var usedCols = ws.RangeUsed()?.LastColumn().ColumnNumber() ?? 1;
        for (var c = 1; c <= usedCols; c++)
        {
            var existing = ws.Cell(headerRow, c).GetFormattedString().Trim();
            if (string.Equals(existing, fallbackHeader, StringComparison.OrdinalIgnoreCase))
            {
                return c;
            }
        }

        var targetCol = nextCol++;
        var headerCell = ws.Cell(headerRow, targetCol);
        headerCell.Value = fallbackHeader;
        headerCell.Style.Font.Bold = true;
        headerCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
        headerCell.Style.Font.FontColor = XLColor.White;
        ws.Column(targetCol).Width = fallbackHeader.Length + 12;
        return targetCol;
    }

    private static void ApplyStatusStyle(IXLCell cell, TestStatus status)
    {
        cell.Style.Font.Bold = true;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        switch (status)
        {
            case TestStatus.Pass:
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCFCE7");
                cell.Style.Font.FontColor = XLColor.FromHtml("#166534");
                break;
            case TestStatus.Fail:
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FEE2E2");
                cell.Style.Font.FontColor = XLColor.FromHtml("#991B1B");
                break;
            case TestStatus.Blocked:
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FEF3C7");
                cell.Style.Font.FontColor = XLColor.FromHtml("#92400E");
                break;
            default:
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                cell.Style.Font.FontColor = XLColor.FromHtml("#475569");
                break;
        }
    }

    private static string ReadCell(IXLWorksheet ws, int row, int col)
    {
        if (col <= 0)
        {
            return string.Empty;
        }
        return ws.Cell(row, col).GetFormattedString().Trim();
    }

    private static int DetectHeaderRow(IXLWorksheet ws, int lastRow, int lastCol)
    {
        var scanLimit = Math.Min(lastRow, 15);
        var bestRow = 1;
        var bestScore = -1;

        for (var r = 1; r <= scanLimit; r++)
        {
            var score = 0;
            var nonEmpty = 0;
            for (var c = 1; c <= Math.Min(lastCol, 20); c++)
            {
                var txt = ws.Cell(r, c).GetFormattedString().Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(txt))
                {
                    continue;
                }

                nonEmpty++;
                if (txt.Contains("test") || txt.Contains("case") || txt.Contains("step") ||
                    txt.Contains("expected") || txt.Contains("actual") || txt.Contains("status") ||
                    txt.Contains("result") || txt.Contains("id") || txt.Contains("action") ||
                    txt.Contains("description") ||
                    txt.Contains("testfall") || txt.Contains("schritt") || txt.Contains("ergebnis") ||
                    txt.Contains("étape") || txt.Contains("etape") || txt.Contains("résultat") || txt.Contains("statut") ||
                    txt.Contains("caso") || txt.Contains("paso") || txt.Contains("resultado") || txt.Contains("estado") ||
                    txt.Contains("テスト") || txt.Contains("手順") || txt.Contains("期待") || txt.Contains("結果") || txt.Contains("ステータス"))
                {
                    score += 3;
                }
            }

            var totalScore = score + nonEmpty;
            if (totalScore > bestScore)
            {
                bestScore = totalScore;
                bestRow = r;
            }
        }

        return bestRow;
    }

    private static ColumnMapping SuggestColumnMapping(string sheetName, int headerRow, IReadOnlyList<WorkbookColumnInfo> columns)
    {
        var map = new ColumnMapping
        {
            SheetName = sheetName,
            HeaderRow = headerRow,
            DataStartRow = headerRow + 1
        };

        var used = new HashSet<int>();

        int Pick(params string[] keywords)
        {
            foreach (var kw in keywords)
            {
                foreach (var col in columns)
                {
                    if (used.Contains(col.ColumnIndex))
                    {
                        continue;
                    }
                    var h = col.HeaderText.Trim().ToLowerInvariant();
                    if (string.IsNullOrWhiteSpace(h))
                    {
                        continue;
                    }
                    if (h == kw || h.Contains(kw))
                    {
                        used.Add(col.ColumnIndex);
                        return col.ColumnIndex;
                    }
                }
            }
            return 0;
        }

        map.TestCaseIdColumn = Pick(
            "test case id", "tc id", "tc_id", "case id", "test id", "testfall-id", "testfall id",
            "id cas de test", "cas de test", "id caso", "caso de prueba", "テストケースid", "テストid", "id");
        map.StepNumberColumn = Pick(
            "step #", "step no", "step number", "step num", "schritt-nr", "schritt nr", "n° étape", "no étape",
            "n.º paso", "numero paso", "手順番号", "seq");
        map.TitleColumn = Pick(
            "test case title", "test title", "scenario", "title", "test name", "summary", "module",
            "szenario", "titel", "scénario", "titre", "escenario", "título", "タイトル", "シナリオ");
        map.StepDescriptionColumn = Pick(
            "step description", "test step", "action", "steps", "description", "instruction", "step",
            "schrittbeschreibung", "aktion", "schritt", "description de l'étape", "étape",
            "descripción", "acción", "paso", "手順内容", "手順", "操作");
        map.ExpectedResultColumn = Pick(
            "expected result", "expected outcome", "expected",
            "erwartetes ergebnis", "erwartet", "résultat attendu", "attendu",
            "resultado esperado", "esperado", "期待される結果", "期待結果");
        map.ActualResultColumn = Pick(
            "actual result", "actual outcome", "actual",
            "ist-ergebnis", "ist ergebnis", "résultat obtenu", "obtenu",
            "resultado real", "real", "実際の結果", "実績");
        map.StatusColumn = Pick(
            "status", "pass/fail", "execution status", "outcome", "result",
            "statut", "estado", "ergebnis", "ステータス", "判定");
        map.NotesColumn = Pick(
            "notes", "comments", "comment", "remarks", "defect", "observations",
            "notizen", "bemerkung", "kommentar", "remarques", "notas", "observaciones", "備考", "メモ");
        map.TimestampColumn = Pick(
            "executed at", "timestamp", "execution date", "date", "time",
            "ausgeführt am", "zeitstempel", "exécuté le", "ejecutado el", "実行日時", "日時");
        map.TesterIdColumn = Pick(
            "tester id", "tester", "executed by", "owner",
            "tester-id", "testeur", "probador", "テスターid", "テスター");
        map.EvidenceRefColumn = Pick(
            "evidence ref", "evidence", "screenshot", "attachment",
            "nachweis", "beleg", "preuve", "evidencia", "証跡");

        return map;
    }
}
