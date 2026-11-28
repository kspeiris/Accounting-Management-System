using AccountingSystem.Application;
using AccountingSystem.Domain;
using AccountingSystem.Infrastructure;

internal static partial class ApiRoutes
{
    public static void Register(RouteGroupBuilder api)
    {
        api.MapGet("/companies", (BookService books, CancellationToken ct) => books.Companies(ct));
        api.MapPost("/companies", (NewCompany input, BookService books, CancellationToken ct) => books.CreateCompany(input, ct));
        var c = api.MapGroup("/companies/{companyId:int}");
        c.MapGet("", (int companyId, BookService books, CancellationToken ct) => books.Company(companyId, ct));
        c.MapPut("", (int companyId, CompanySettings input, BookService books, CancellationToken ct) => books.UpdateCompany(companyId, input, ct));

        c.MapGet("/branches", (int companyId, BookService books, CancellationToken ct) => books.List<Branch>(companyId, ct));
        c.MapPost("/branches", (int companyId, NewBranch input, BookService books, CancellationToken ct) => books.AddBranch(companyId, input, ct));
        c.MapGet("/years", (int companyId, BookService books, CancellationToken ct) => books.List<FinancialYear>(companyId, ct));
        c.MapPost("/years", (int companyId, NewYear input, BookService books, CancellationToken ct) => books.CreateYear(companyId, input, ct));
        c.MapPost("/years/{id:int}/close", (int companyId, int id, BookService books, CancellationToken ct) => books.CloseYear(companyId, id, ct));
        c.MapGet("/periods", (int companyId, BookService books, CancellationToken ct) => books.List<Period>(companyId, ct));
        c.MapPut("/periods/{id:int}", (int companyId, int id, LockPeriod input, BookService books, CancellationToken ct) => books.SetLock(companyId, id, input.Locked, ct));

        c.MapGet("/accounts", (int companyId, BookService books, CancellationToken ct) => books.List<Account>(companyId, ct));
        c.MapPost("/accounts", (int companyId, NewAccount input, BookService books, CancellationToken ct) => books.SaveAccount(companyId, null, input, ct));
        c.MapPut("/accounts/{id:int}", (int companyId, int id, NewAccount input, BookService books, CancellationToken ct) => books.SaveAccount(companyId, id, input, ct));

        c.MapGet("/journals", (int companyId, DateOnly? from, DateOnly? to, int? page, BookService books, CancellationToken ct) =>
            books.Journals(companyId, from, to, page ?? 1, ct));
        c.MapPost("/journals", (int companyId, JournalInput input, BookService books, CancellationToken ct) => books.CreateJournal(companyId, input, ct));
        c.MapPut("/journals/{id:int}", (int companyId, int id, JournalInput input, BookService books, CancellationToken ct) => books.SaveJournal(companyId, id, input, ct));
        c.MapGet("/journals/{id:int}", (int companyId, int id, BookService books, CancellationToken ct) => books.Journal(companyId, id, ct));
        c.MapPost("/journals/{id:int}/approve", (int companyId, int id, BookService books, CancellationToken ct) => books.ChangeJournal(companyId, id, false, ct));
        c.MapPost("/journals/{id:int}/post", (int companyId, int id, BookService books, CancellationToken ct) => books.ChangeJournal(companyId, id, true, ct));
        c.MapPost("/journals/{id:int}/void", (int companyId, int id, ReverseInput input, BookService books, CancellationToken ct) => books.VoidJournal(companyId, id, input, ct));
        c.MapPost("/journals/{id:int}/reverse", (int companyId, int id, ReverseInput input, BookService books, CancellationToken ct) => books.ReverseJournal(companyId, id, input, ct));

        c.MapGet("/contacts", (int companyId, BookService books, CancellationToken ct) => books.List<Contact>(companyId, ct));
        c.MapPost("/contacts", (int companyId, NewContact input, BookService books, CancellationToken ct) => books.SaveContact(companyId, null, input, ct));
        c.MapPut("/contacts/{id:int}", (int companyId, int id, NewContact input, BookService books, CancellationToken ct) => books.SaveContact(companyId, id, input, ct));
        c.MapGet("/tax-codes", (int companyId, BookService books, CancellationToken ct) => books.List<TaxCode>(companyId, ct));
        c.MapPost("/tax-codes", (int companyId, NewTaxCode input, BookService books, CancellationToken ct) => books.AddTaxCode(companyId, input, ct));
        c.MapPut("/tax-codes/{id:int}/end", (int companyId, int id, EndTaxCodeInput input, BookService books, CancellationToken ct) => books.EndTaxCode(companyId, id, input.End, ct));

        c.MapGet("/products", (int companyId, BookService books, CancellationToken ct) => books.List<Product>(companyId, ct));
        c.MapPost("/products", (int companyId, NewProduct input, BookService books, CancellationToken ct) => books.AddProduct(companyId, input, ct));
        c.MapGet("/stock", (int companyId, BookService books, CancellationToken ct) => books.List<StockMovement>(companyId, ct));
        c.MapPost("/stock", (int companyId, StockInput input, BookService books, CancellationToken ct) => books.AdjustStock(companyId, input, ct));

        c.MapGet("/documents", (int companyId, DocumentType? type, int? page, BookService books, CancellationToken ct) =>
            books.Documents(companyId, type, page ?? 1, ct));
        c.MapPost("/documents", (int companyId, DocumentInput input, BookService books, CancellationToken ct) => books.SaveDocument(companyId, null, input, ct));
        c.MapGet("/documents/{id:int}", (int companyId, int id, BookService books, CancellationToken ct) => books.Document(companyId, id, ct));
        c.MapPut("/documents/{id:int}", (int companyId, int id, DocumentInput input, BookService books, CancellationToken ct) => books.SaveDocument(companyId, id, input, ct));
        c.MapPost("/documents/{id:int}/approve", (int companyId, int id, BookService books, CancellationToken ct) => books.ApproveDocument(companyId, id, ct));
        c.MapPost("/documents/{id:int}/post", (int companyId, int id, BookService books, CancellationToken ct) => books.PostDocument(companyId, id, ct));
        c.MapPost("/documents/{id:int}/void", (int companyId, int id, ReverseInput input, BookService books, CancellationToken ct) => books.VoidDocument(companyId, id, input, ct));

        c.MapGet("/payments", (int companyId, ContactType? type, int? page, BookService books, CancellationToken ct) =>
            books.Payments(companyId, type, page ?? 1, ct));
        c.MapPost("/payments", (int companyId, PaymentInput input, BookService books, CancellationToken ct) => books.Pay(companyId, input, ct));
        c.MapPost("/payments/{id:int}/reverse", (int companyId, int id, ReverseInput input, BookService books, CancellationToken ct) => books.ReversePayment(companyId, id, input, ct));
        c.MapGet("/open-items", (int companyId, DateOnly asOf, int? contact, BookService books, CancellationToken ct) => books.OpenItems(companyId, asOf, contact, ct));
        RegisterOperations(c);

        c.MapPost("/seed", async (int companyId, BookService books, BooksDb db, CancellationToken ct) =>
        {
            await SeedData.SeedAsync(db, companyId, ct);
            return Results.Ok(new { message = "Mock data seeded successfully" });
        });

        c.MapGet("/audit", async (int companyId, BookService books, CancellationToken ct) =>
            (await books.List<AuditEvent>(companyId, ct)).OrderByDescending(row => row.Id));
        c.MapGet("/dashboard", (int companyId, DateOnly from, DateOnly to, int? branch, BookService books, CancellationToken ct) =>
            books.Dashboard(companyId, from, to, branch, ct));
        c.MapGet("/reports/{kind}", (int companyId, string kind, DateOnly from, DateOnly to, int? branch, int? account, int? contact,
            BookService books, CancellationToken ct) => books.Report(companyId, kind, from, to, branch, account, contact, ct));
        c.MapGet("/reports/{kind}/export/{format}", async (int companyId, string kind, string format, DateOnly from, DateOnly to, int? branch,
            int? account, int? contact, BookService books, CancellationToken ct) =>
        {
            var report = await books.Report(companyId, kind, from, to, branch, account, contact, ct);
            return format switch
            {
                "csv" => Results.File(ReportExport.Csv(report), "text/csv; charset=utf-8", kind + ".csv"),
                "xlsx" => Results.File(ReportExport.Excel(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", kind + ".xlsx"),
                "pdf" => Results.File(ReportExport.Pdf(report), "application/pdf", kind + ".pdf"),
                _ => Results.NotFound()
            };
        });
    }
}
