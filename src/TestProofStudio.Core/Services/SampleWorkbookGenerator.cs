using ClosedXML.Excel;

namespace TestProofStudio.Core.Services;

public static class SampleWorkbookGenerator
{
    public static string CreateSampleWorkbook(string destinationPath)
    {
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("SAP_OTC_UAT");

        ws.Cell(1, 1).Value = "Client UAT Script — SAP S/4HANA Order-to-Cash (Phase 2)";
        ws.Range(1, 1, 1, 9).Merge();
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;

        string[] headers =
        [
            "Test Case ID",
            "Scenario Title",
            "Step #",
            "Step Description",
            "Expected Result",
            "Actual Result",
            "Status",
            "Tester Notes",
            "Evidence Ref"
        ];

        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
        }

        var rows = new (string TcId, string Title, string Step, string Desc, string Exp)[]
        {
            ("OTC-001", "Standard Sales Order Creation", "1", "Open Fiori app VA01 and enter Order Type OR, Sales Org 1710.", "VA01 initial screen opens without authorization errors."),
            ("OTC-001", "Standard Sales Order Creation", "2", "Enter Sold-To Party 17100001, Material TG11, Qty 10 and press Enter.", "Pricing condition PR00 calculates unit price and net value."),
            ("OTC-001", "Standard Sales Order Creation", "3", "Save Sales Order and record document number.", "Standard Order 4xxx is saved and confirmation toast appears."),
            ("OTC-002", "Outbound Delivery & Goods Issue", "1", "Open VL01N with Shipping Point 1710 and reference Sales Order.", "Delivery creation screen loads all open schedule lines."),
            ("OTC-002", "Outbound Delivery & Goods Issue", "2", "Enter Picked Quantity = 10 and click Post Goods Issue.", "Material document is posted and inventory reduces by 10."),
            ("OTC-003", "Customer Billing & FI Posting", "1", "Execute VF01 against Outbound Delivery and verify tax code.", "Billing document total matches Sales Order + VAT."),
            ("OTC-003", "Customer Billing & FI Posting", "2", "Release billing document to Accounting and check FB03.", "AR subledger and Revenue GL accounts balance to zero.")
        };

        for (var i = 0; i < rows.Length; i++)
        {
            var r = 4 + i;
            ws.Cell(r, 1).Value = rows[i].TcId;
            ws.Cell(r, 2).Value = rows[i].Title;
            ws.Cell(r, 3).Value = rows[i].Step;
            ws.Cell(r, 4).Value = rows[i].Desc;
            ws.Cell(r, 5).Value = rows[i].Exp;
            ws.Row(r).Style.Alignment.WrapText = true;
        }

        ws.Cell(12, 1).Value = "Total Steps:";
        ws.Cell(12, 2).FormulaA1 = "COUNTA(A4:A10)";
        ws.Cell(12, 6).Value = "Passed:";
        ws.Cell(12, 7).FormulaA1 = "COUNTIF(G4:G10,\"Pass\")";

        ws.Columns(1, 9).AdjustToContents();
        ws.Column(4).Width = 42;
        ws.Column(5).Width = 42;
        ws.Column(6).Width = 30;
        ws.Column(8).Width = 28;

        wb.SaveAs(destinationPath);
        return destinationPath;
    }
}
