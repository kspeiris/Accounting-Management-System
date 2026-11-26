using System.Globalization;
using System.Text;
using AccountingSystem.Application;
using AccountingSystem.Domain;
using AccountingSystem.Infrastructure;
using Microsoft.VisualBasic.FileIO;

internal static partial class ApiRoutes
{
    private static void RegisterOperations(RouteGroupBuilder c)
    {
        c.MapGet("/bank-lines", (int companyId, int account, BookService books, CancellationToken ct) => books.BankLines(companyId, account, ct));
        c.MapGet("/bank-lines/candidates", (int companyId, int account, BookService books, CancellationToken ct) => books.BankCandidates(companyId, account, ct));
        c.MapPut("/bank-lines/{id:int}/match", (int companyId, int id, BankMatch input, BookService books, CancellationToken ct) =>
            books.MatchBank(companyId, id, input, ct));
        c.MapPost("/bank-lines/import", async (int companyId, int account, HttpRequest request, BookService books, CancellationToken ct) =>
        {
            var file = await ReadUploadedFile(request, 4 * 1024 * 1024, ct);
            using var stream = file.OpenReadStream();
            using var parser = new TextFieldParser(stream, new UTF8Encoding(false, true), true) { HasFieldsEnclosedInQuotes = true };
            parser.SetDelimiters(",");
            try
            {
                var headers = parser.ReadFields();
                if (headers is null || !headers.SequenceEqual(new[] { "date", "reference", "description", "amount" }, StringComparer.OrdinalIgnoreCase))
                    throw new BusinessRuleException("Use the CSV headings date,reference,description,amount, in that order.");
                var rows = new List<BankRow>();
                while (!parser.EndOfData)
                {
                    var row = parser.ReadFields();
                    if (row is not { Length: 4 } || !DateOnly.TryParseExact(row[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                        || !decimal.TryParse(row[3], NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount))
                        throw new BusinessRuleException("Use YYYY-MM-DD dates and signed amounts such as -1250.50.");
                    rows.Add(new(date, row[1], row[2], amount));
                    if (rows.Count > 5000) throw new BusinessRuleException("Split the statement into files with 5000 rows or fewer.");
                }
                return new { imported = await books.ImportBank(companyId, new BankImport(account, rows), ct) };
            }
            catch (Exception error) when (error is MalformedLineException or DecoderFallbackException)
            {
                throw new BusinessRuleException("The statement must be a valid UTF-8 CSV file.");
            }
        });
        c.MapGet("/bank-reconciliations", (int companyId, BookService books, CancellationToken ct) => books.List<Reconciliation>(companyId, ct));
        c.MapPost("/bank-reconciliations", (int companyId, ReconciliationInput input, BookService books, CancellationToken ct) => books.Reconcile(companyId, input, ct));

        c.MapGet("/assets", (int companyId, BookService books, CancellationToken ct) => books.List<FixedAsset>(companyId, ct));
        c.MapPost("/assets", (int companyId, AssetInput input, BookService books, CancellationToken ct) => books.AcquireAsset(companyId, input, ct));
        c.MapPost("/assets/{id:int}/depreciate", (int companyId, int id, DepreciationInput input, BookService books, CancellationToken ct) =>
            books.Depreciate(companyId, id, input, ct));
        c.MapPost("/assets/{id:int}/dispose", (int companyId, int id, AssetDisposal input, BookService books, CancellationToken ct) =>
            books.DisposeAsset(companyId, id, input, ct));

        c.MapGet("/budgets", (int companyId, BookService books, CancellationToken ct) => books.List<Budget>(companyId, ct));
        c.MapPut("/budgets", (int companyId, NewBudget input, BookService books, CancellationToken ct) => books.SetBudget(companyId, input, ct));
        c.MapGet("/recurring-expenses", (int companyId, BookService books, CancellationToken ct) => books.List<RecurringExpense>(companyId, ct));
        c.MapPost("/recurring-expenses", (int companyId, NewRecurringExpense input, BookService books, CancellationToken ct) => books.AddRecurring(companyId, input, ct));
        c.MapPut("/recurring-expenses/{id:int}", (int companyId, int id, bool active, BookService books, CancellationToken ct) =>
            books.SetRecurring(companyId, id, active, ct));
        c.MapPost("/recurring-expenses/{id:int}/generate", (int companyId, int id, ProcessRecurring input, BookService books, CancellationToken ct) =>
            books.GenerateRecurring(companyId, id, input.Through, ct));

        c.MapGet("/{owner}/{id:int}/attachments", (int companyId, string owner, int id, BookService books, CancellationToken ct) =>
            books.Attachments(companyId, owner, id, ct));
        c.MapPost("/{owner}/{id:int}/attachments", async (int companyId, string owner, int id, HttpRequest request, BookService books, CancellationToken ct) =>
        {
            var file = await ReadUploadedFile(request, 8 * 1024 * 1024, ct);
            using var bytes = new MemoryStream((int)file.Length);
            await file.CopyToAsync(bytes, ct);
            return await books.Attach(companyId, owner, id, file.FileName, bytes.ToArray(), ct);
        });
        c.MapGet("/attachments/{id:int}", async (int companyId, int id, BookService books, CancellationToken ct) =>
        {
            var item = await books.DownloadAttachment(companyId, id, ct);
            return Results.File(item.Content, item.ContentType, item.Name);
        });
        c.MapGet("/documents/{id:int}/pdf", async (int companyId, int id, BookService books, CancellationToken ct) =>
            Results.File(ReportExport.Pdf(await books.DocumentPdf(companyId, id, ct)), "application/pdf", $"document-{id}.pdf"));
        c.MapGet("/notes", (int companyId, int? document, DocumentType? type, BookService books, CancellationToken ct) =>
            books.Notes(companyId, document, type, ct));
        c.MapPost("/documents/{id:int}/notes", (int companyId, int id, NewSourceNote input, BookService books, CancellationToken ct) =>
            books.PostNote(companyId, id, input, ct));
        c.MapPost("/notes/{id:int}/reverse", (int companyId, int id, ReverseInput input, BookService books, CancellationToken ct) =>
            books.ReverseNote(companyId, id, input, ct));
        c.MapGet("/notes/{id:int}/pdf", async (int companyId, int id, BookService books, CancellationToken ct) =>
            Results.File(ReportExport.Pdf(await books.NotePdf(companyId, id, ct)), "application/pdf", $"adjustment-{id}.pdf"));
        c.MapGet("/payments/{id:int}/pdf", async (int companyId, int id, BookService books, CancellationToken ct) =>
            Results.File(ReportExport.Pdf(await books.PaymentPdf(companyId, id, ct)), "application/pdf", $"payment-{id}.pdf"));
    }

    private static async Task<IFormFile> ReadUploadedFile(HttpRequest request, int limit, CancellationToken ct)
    {
        if (!request.HasFormContentType) throw new BusinessRuleException("Select a file to upload.");
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (InvalidDataException) { throw new BusinessRuleException("The uploaded file exceeds the size limit or is invalid."); }
        if (form.Files.Count != 1 || form.Files[0].Length <= 0 || form.Files[0].Length > limit)
            throw new BusinessRuleException($"Upload a single file up to {limit / (1024 * 1024)} MB.");
        return form.Files[0];
    }
}
