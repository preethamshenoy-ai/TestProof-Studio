using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO.Compression;
using System.Resources;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Resources;
using TestProofStudio.Core.Services;
using Xunit;

namespace TestProofStudio.Tests;

public sealed partial class I18nGlobalizationTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "TestProofI18n_" + Guid.NewGuid().ToString("N"));

    public I18nGlobalizationTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* ignore */ }
    }

    [GeneratedRegex(@"\{(\d+)(?:[^}]*)\}")]
    private static partial Regex FormatPlaceholderRegex();

    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("ja")]
    public void AllLocales_HaveEveryBaseKeyAndMatchingFormatPlaceholders(string cultureCode)
    {
        var baseSet = Strings.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(baseSet);

        var targetCulture = CultureInfo.GetCultureInfo(cultureCode);
        var targetSet = Strings.ResourceManager.GetResourceSet(targetCulture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(targetSet);

        foreach (DictionaryEntry entry in baseSet!)
        {
            var key = (string)entry.Key;
            var baseValue = entry.Value as string;
            Assert.False(string.IsNullOrWhiteSpace(baseValue), $"Base key '{key}' is empty.");

            var localizedValue = targetSet!.GetString(key);
            Assert.False(string.IsNullOrWhiteSpace(localizedValue), $"Missing or empty translation for '{key}' in '{cultureCode}'.");

            var basePlaceholders = FormatPlaceholderRegex().Matches(baseValue!).Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x).ToArray();
            var targetPlaceholders = FormatPlaceholderRegex().Matches(localizedValue!).Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x).ToArray();
            Assert.Equal(basePlaceholders, targetPlaceholders);
        }
    }

    [Theory]
    [InlineData("Testfall-ID", "Titel", "Schritt-Nr.", "Schrittbeschreibung", "Erwartetes Ergebnis", "Ist-Ergebnis", "Status", "Notizen", "Nachweis", "Bestanden", "Fehlgeschlagen", "Blockiert")]
    [InlineData("ID cas de test", "Titre", "N° étape", "Description de l'étape", "Résultat attendu", "Résultat obtenu", "Statut", "Remarques", "Preuve", "Réussi", "Échoué", "Bloqué")]
    [InlineData("ID caso", "Título", "N.º paso", "Descripción", "Resultado esperado", "Resultado real", "Estado", "Notas", "Evidencia", "Aprobado", "Fallido", "Bloqueado")]
    [InlineData("テストケースID", "タイトル", "手順番号", "手順内容", "期待される結果", "実際の結果", "ステータス", "備考", "証跡", "合格", "不合格", "ブロック")]
    public void ExcelWorkbookService_AutoMapsAndParsesMultilingualWorkbooks(
        string idHeader, string titleHeader, string stepHeader, string descHeader, string expHeader,
        string actHeader, string statusHeader, string notesHeader, string evHeader,
        string passVal, string failVal, string blockedVal)
    {
        var wbPath = Path.Combine(_tempDir, $"Localized_{Guid.NewGuid():N}.xlsx");
        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("UAT");
            string[] headers = [idHeader, titleHeader, stepHeader, descHeader, expHeader, actHeader, statusHeader, notesHeader, evHeader];
            for (var c = 0; c < headers.Length; c++)
            {
                ws.Cell(2, c + 1).Value = headers[c];
            }

            ws.Cell(3, 1).Value = "TC-101";
            ws.Cell(3, 2).Value = "Invoice Posting";
            ws.Cell(3, 3).Value = "1";
            ws.Cell(3, 4).Value = "Create invoice";
            ws.Cell(3, 5).Value = "Posted";
            ws.Cell(3, 7).Value = passVal;

            ws.Cell(4, 1).Value = "TC-101";
            ws.Cell(4, 2).Value = "Invoice Posting";
            ws.Cell(4, 3).Value = "2";
            ws.Cell(4, 4).Value = "Verify tax";
            ws.Cell(4, 5).Value = "Tax matches";
            ws.Cell(4, 7).Value = failVal;

            ws.Cell(5, 1).Value = "TC-102";
            ws.Cell(5, 2).Value = "Approval";
            ws.Cell(5, 3).Value = "1";
            ws.Cell(5, 4).Value = "Approve PO";
            ws.Cell(5, 5).Value = "Approved";
            ws.Cell(5, 7).Value = blockedVal;

            wb.SaveAs(wbPath);
        }

        var excel = new ExcelWorkbookService();
        var preview = excel.InspectWorkbook(wbPath).Single();
        Assert.Equal(2, preview.DetectedHeaderRow);
        Assert.Equal(1, preview.SuggestedMapping.TestCaseIdColumn);
        Assert.Equal(3, preview.SuggestedMapping.StepNumberColumn);
        Assert.Equal(4, preview.SuggestedMapping.StepDescriptionColumn);
        Assert.Equal(5, preview.SuggestedMapping.ExpectedResultColumn);
        Assert.Equal(7, preview.SuggestedMapping.StatusColumn);
        Assert.Equal(9, preview.SuggestedMapping.EvidenceRefColumn);

        var items = excel.ImportTestCases(wbPath, preview.SuggestedMapping, "s1", "tester");
        Assert.Equal(3, items.Count);
        Assert.Equal(TestStatus.Pass, items[0].Status);
        Assert.Equal(TestStatus.Fail, items[1].Status);
        Assert.Equal(TestStatus.Blocked, items[2].Status);
    }

    [Fact]
    public async Task CultureSafety_NonGregorianCalendarAndNonAsciiSeedsPreserveDataIntegrity()
    {
        var origCulture = CultureInfo.CurrentCulture;
        var origUiCulture = CultureInfo.CurrentUICulture;

        try
        {
            // Thai Buddhist calendar (year +543) + German comma-decimal UI culture
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");

            var dbPath = Path.Combine(_tempDir, "i18n.db");
            var repo = new SqliteSessionRepository(dbPath);
            var now = new DateTimeOffset(2026, 12, 4, 10, 30, 0, TimeSpan.Zero);

            var session = new TestSession
            {
                Id = "thai-test",
                Name = "Prüfung über Zahlungslauf",
                ClientName = "Müller GmbH",
                TesterId = "müller",
                CreatedAt = now,
                UpdatedAt = now
            };
            var tc = new TestCaseItem
            {
                Id = "tc-1",
                SessionId = session.Id,
                TestCaseId = "DE-01",
                Title = "Umsatzsteuer 19,0 %",
                StepNumber = "1",
                StepDescription = "Beleg buchen",
                Status = TestStatus.Pass,
                ExecutedAt = now
            };
            await repo.SaveSessionAsync(session, [tc]);

            var loaded = await new SqliteSessionRepository(dbPath).LoadFullSessionAsync(session.Id);
            Assert.NotNull(loaded);
            Assert.Equal(2026, loaded!.Value.Session.CreatedAt.UtcDateTime.Year);
            Assert.Equal(2026, loaded.Value.TestCases[0].ExecutedAt!.Value.UtcDateTime.Year);

            // Non-ASCII seed must produce pure ASCII license key that validates under any culture
            var key = TrialAndLicenseService.GenerateKey(LicenseTier.Single, "Café-テスト-2026");
            Assert.All(key, ch => Assert.True(char.IsAscii(ch), $"Non-ASCII character '{ch}' leaked into license key."));
            var validation = new TrialAndLicenseService().ValidateKey(key);
            Assert.True(validation.IsValid);
            Assert.Contains("Pro-Einzellizenz", validation.Message);
        }
        finally
        {
            CultureInfo.CurrentCulture = origCulture;
            CultureInfo.CurrentUICulture = origUiCulture;
        }
    }

    [Theory]
    [InlineData("de-DE", "UAT-Prüfung Auftragsabwicklung", "Müller & Söhne AG", "Überprüfung der Mehrwertsteuer-Berechnung mit 19,0 % und Sonderzeichen äöüß €.", "Beleg 4000123 gebucht")]
    [InlineData("fr-FR", "Recette Comptable Européenne", "Société Générale Test", "Vérification de la saisie des écritures à 20,0 % avec caractères accentués éèêàç.", "Écriture validée")]
    [InlineData("es-ES", "Pruebas UAT Facturación", "Industrias España S.A.", "¿Se calcula correctamente el IVA del 21,0 % y el descuento comercial?", "Factura emitida")]
    [InlineData("ja-JP", "SAP受注伝票UATテスト", "東京テスト株式会社", "受注伝票登録画面を開き、得意先コードと品目コードを入力して消費税10%の計算結果と合計金額が仕様通りであることを確認する。", "伝票番号4000192が正常に保存された")]
    public void ExportPipeline_GeneratesValidPdfWordExcelAndZipAcrossAllTargetLocales(
        string cultureName, string sessionName, string clientName, string stepDesc, string actualResult)
    {
        var origCulture = CultureInfo.CurrentCulture;
        var origUiCulture = CultureInfo.CurrentUICulture;

        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var rawImg = Path.Combine(_tempDir, $"shot_{cultureName}.png");
            using (var bmp = new Bitmap(480, 270))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.DarkSlateBlue);
                bmp.Save(rawImg, ImageFormat.Png);
            }

            var wbPath = Path.Combine(_tempDir, $"wb_{cultureName}.xlsx");
            SampleWorkbookGenerator.CreateSampleWorkbook(wbPath);
            var excelSvc = new ExcelWorkbookService();
            var preview = excelSvc.InspectWorkbook(wbPath)[0];

            var session = new TestSession
            {
                Id = $"s-{cultureName}",
                Name = sessionName,
                ClientName = clientName,
                EnvironmentName = "UAT-EU",
                TesterId = "qa.i18n",
                SourceWorkbookPath = wbPath,
                WorkingWorkbookPath = wbPath
            };

            var items = excelSvc.ImportTestCases(wbPath, preview.SuggestedMapping, session.Id, session.TesterId);
            items[0].Title = sessionName;
            items[0].StepDescription = stepDesc;
            items[0].ExpectedResult = stepDesc;
            items[0].ActualResult = actualResult;
            items[0].Status = TestStatus.Pass;
            items[0].ExecutedAt = DateTimeOffset.UtcNow;
            items[0].Captures.Add(new ScreenshotCapture
            {
                Id = $"cap-{cultureName}",
                TestCaseItemId = items[0].Id,
                SequenceOrder = 1,
                EvidenceCode = "EV-001",
                RawImagePath = rawImg,
                AnnotatedImagePath = Path.Combine(_tempDir, $"ann_{cultureName}.png"),
                WindowTitle = $"{sessionName} — App",
                TesterId = "qa.i18n",
                AnnotationsJson = AnnotationRenderer.SerializeAnnotations([
                    new AnnotationElement { ToolType = AnnotationToolType.Redact, X1 = 20, Y1 = 20, X2 = 160, Y2 = 60 }
                ]),
                Sha256Hash = "ABCD"
            });

            var outDir = Path.Combine(_tempDir, $"out_{cultureName}");
            var result = new EvidencePackageService().ExportSession(
                session,
                preview.SuggestedMapping,
                items,
                new LicenseInfo(),
                new ExportOptions
                {
                    OutputDirectory = outDir,
                    BaseFileName = $"Pack_{cultureName}",
                    ExportExcelWorkbook = true,
                    ExportPdfReport = true,
                    ExportWordReport = true,
                    ExportEvidenceZip = true,
                    StampMetadataFooter = true,
                    IncludeNotRunStepsInReport = true,
                    OpenOutputFolderWhenDone = false
                });

            Assert.True(File.Exists(result.ExcelWorkbookPath));
            Assert.True(File.Exists(result.PdfReportPath));
            Assert.True(File.Exists(result.WordReportPath));
            Assert.True(File.Exists(result.EvidenceZipPath));

            var pdfBytes = File.ReadAllBytes(result.PdfReportPath!);
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 8));
            Assert.True(pdfBytes.Length > 2000);

            using var zip = ZipFile.OpenRead(result.EvidenceZipPath!);
            var manifestEntry = zip.GetEntry("manifest.json");
            Assert.NotNull(manifestEntry);
            using var doc = JsonDocument.Parse(manifestEntry!.Open());
            var cap = doc.RootElement.GetProperty("captures")[0];
            Assert.Equal("Pass", cap.GetProperty("statusCode").GetString());
            Assert.Equal(TestStatus.Pass.ToDisplayString(culture), cap.GetProperty("status").GetString());
        }
        finally
        {
            CultureInfo.CurrentCulture = origCulture;
            CultureInfo.CurrentUICulture = origUiCulture;
        }
    }
}
