using System.Globalization;
using System.Text;
using AccountingSystem.Application;
using AccountingSystem.Domain;
using ClosedXML.Excel;
using SkiaSharp;

namespace AccountingSystem.Infrastructure;

public static class ReportExport
{
    public static byte[] Csv(Report report)
    {
        var result = new StringBuilder();
        result.AppendLine(string.Join(",", report.Columns.Select(column => Escape(column.Label))));
        foreach (var row in report.Rows)
            result.AppendLine(string.Join(",", row.Select((value, index) => Escape(Text(value, report.Columns[index]),
                value is string))));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(result.ToString())).ToArray();
    }

    private static string Escape(string value, bool text = true)
    {
        if (text && value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static byte[] Excel(Report report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Report");
        for (var column = 0; column < report.Columns.Count; column++)
        {
            sheet.Cell(1, column + 1).Value = report.Columns[column].Label;
            for (var row = 0; row < report.Rows.Count; row++)
            {
                var value = report.Rows[row][column];
                var cell = sheet.Cell(row + 2, column + 1);
                if (value is long cents && report.Columns[column].Kind == "money")
                {
                    cell.Value = Amount.Read(cents);
                    cell.Style.NumberFormat.Format = "#,##0.00;(#,##0.00)";
                }
                else if (value is DateOnly date)
                {
                    cell.Value = date.ToDateTime(TimeOnly.MinValue);
                    cell.Style.DateFormat.Format = "yyyy-mm-dd";
                }
                else if (value is decimal number) cell.Value = number;
                else if (value is not null) cell.Value = Text(value, report.Columns[column]);
            }
        }
        var heading = sheet.Range(1, 1, 1, report.Columns.Count);
        heading.Style.Fill.BackgroundColor = XLColor.FromHtml("#172554");
        heading.Style.Font.Bold = true;
        heading.Style.Font.FontColor = XLColor.White;
        sheet.Columns(1, report.Columns.Count).AdjustToContents().Width = 24;
        sheet.SheetView.FreezeRows(1);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static byte[] Pdf(Report report)
    {
        using var stream = new MemoryStream();
        using var document = SKDocument.CreatePdf(stream) ?? throw new InvalidOperationException("PDF exporter could not start.");
        using var regular = new SKFont(SKTypeface.Default, 8);
        using var heading = new SKFont(SKTypeface.Default, 22);
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(23, 37, 84) };
        using var line = new SKPaint { Color = new SKColor(225, 231, 241) };
        using var fill = new SKPaint { Color = new SKColor(240, 244, 251) };
        const int margin = 36;
        const int rowsPerPage = 29;
        const int pageWidth = 842;
        const int pageHeight = 595;
        var col = (pageWidth - 2f * margin) / report.Columns.Count;
        var pages = Math.Max(1, (report.Rows.Count + rowsPerPage - 1) / rowsPerPage);
        for (var page = 0; page < pages; page++)
        {
            var canvas = document.BeginPage(pageWidth, pageHeight);
            canvas.DrawText(report.Title, margin, 45, SKTextAlign.Left, heading, paint);
            canvas.DrawRect(margin, 61, pageWidth - 2 * margin, 18, fill);
            for (var i = 0; i < report.Columns.Count; i++)
                DrawCell(canvas, report.Columns[i].Label, i, 73, false);
            for (var j = 0; j < rowsPerPage && page * rowsPerPage + j < report.Rows.Count; j++)
            {
                var row = report.Rows[page * rowsPerPage + j];
                var baseline = 94 + j * 16;
                for (var i = 0; i < row.Length; i++)
                    DrawCell(canvas, Text(row[i], report.Columns[i]), i, baseline, report.Columns[i].Kind != "text");
                canvas.DrawLine(margin, baseline + 4, pageWidth - margin, baseline + 4, line);
            }
            canvas.DrawText($"Ledgerdesk  |  Page {page + 1} / {pages}", margin, 574, SKTextAlign.Left, regular, paint);
            document.EndPage();
        }
        document.Close();
        return stream.ToArray();

        void DrawCell(SKCanvas canvas, string value, int i, float baseline, bool right)
        {
            var available = col - 12;
            var text = value.Replace('\r', ' ').Replace('\n', ' ');
            if (regular.MeasureText(text) > available)
            {
                var elements = StringInfo.ParseCombiningCharacters(text);
                var length = 0;
                while (length + 1 < elements.Length && regular.MeasureText(text[..elements[length + 1]] + "…") <= available) length++;
                text = text[..elements[length]] + "…";
            }
            canvas.DrawText(text, margin + col * i + (right ? col - 6 : 6), baseline,
                right ? SKTextAlign.Right : SKTextAlign.Left, regular, paint);
        }
    }

    private static string Text(object? value, ReportColumn column) => value switch
    {
        null => "",
        long cents when column.Kind == "money" => Amount.Read(cents).ToString("0.00", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable typed => typed.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}
