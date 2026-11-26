using AccountingSystem.Application;
using AccountingSystem.Domain;
using AccountingSystem.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AccountingSystem.IntegrationTests;

public sealed class AccountingTests : IAsyncLifetime
{
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly DateOnly End = new(2026, 12, 31);
    private static readonly DateOnly Day = new(2026, 3, 10);
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"ledgerdesk-test-{Guid.NewGuid():N}.sqlite");
    private BooksDb _db = null!;
    private BookService _books = null!;
    private Company _company = null!;
    private Branch _branch = null!;
    private List<Account> _accounts = [];
    private static CancellationToken Ct => CancellationToken.None;

    public async Task InitializeAsync()
    {
        _db = new(new DbContextOptionsBuilder<BooksDb>().UseSqlite(ConnectionString(_file)).Options);
        await _db.Database.MigrateAsync(Ct);
        _books = new BookService(_db);
        _company = await _books.CreateCompany(new("North Shore Trading", null, Start, End, InventoryMethod: InventoryMethod.Fifo), Ct);
        _branch = (await _books.List<Branch>(_company.Id, Ct)).Single();
        _accounts = await _books.List<Account>(_company.Id, Ct);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        File.Delete(_file);
    }

    [Fact]
    public async Task InvoiceAndPaymentFlowThroughLedgerAndFinancialStatements()
    {
        var customer = await Contact(ContactType.Customer);
        var tax = await _books.AddTaxCode(_company.Id, new("TEST", "Example tax", TaxKind.Vat, 10, Start, End, Account("1300"), Account("2100")), Ct);
        var input = new DocumentInput(DocumentType.Invoice, Day, Day.AddDays(30), _branch.Id, customer.Id, null, "order-42", null,
            [new("Service", Account("4100"), null, tax.Id, 2, 55m, 0, true)]);
        var invoice = await _books.SaveDocument(_company.Id, null, input, Ct);
        Assert.Equal(10_000, invoice.Net);
        Assert.Equal(1_000, invoice.Tax);
        Assert.Equal(11_000, invoice.Total);

        await _books.ApproveDocument(_company.Id, invoice.Id, Ct);
        await _books.PostDocument(_company.Id, invoice.Id, Ct);
        await _books.PostDocument(_company.Id, invoice.Id, Ct);
        var payment = new PaymentInput(Day.AddDays(1), customer.Id, Account("1010"), "Bank transfer", "receipt", "retry-key",
            [new(invoice.Id, 45m)]);
        var first = await _books.Pay(_company.Id, payment, Ct);
        Assert.Equal(first.Id, (await _books.Pay(_company.Id, payment, Ct)).Id);
        Assert.Equal(65_00, (await _books.OpenItems(_company.Id, Day.AddDays(1), customer.Id, Ct)).Single().Outstanding);
        Assert.Equal(110_00, (await _books.OpenItems(_company.Id, Day, customer.Id, Ct)).Single().Outstanding);
        Assert.Equal(2, await _db.Journals.CountAsync(Ct));

        var dashboard = await _books.Dashboard(_company.Id, Start, End, null, Ct);
        Assert.Equal(100_00, dashboard.Revenue);
        Assert.Equal(45_00, dashboard.Cash);
        Assert.Equal(65_00, dashboard.Receivable);
        var profit = await Report("income-statement");
        Assert.Equal(100_00L, profit.Rows.Single(row => (string?)row[0] == "Net profit")[1]);
        var sheet = await Report("balance-sheet");
        Assert.Equal(0L, sheet.Rows.Single(row => (string?)row[0] == "Balance check")[1]);
        var trial = await Report("trial-balance");
        Assert.Equal(trial.Rows[^1][3], trial.Rows[^1][4]);
        Assert.Equal(trial.Rows[^1][5], trial.Rows[^1][6]);

        await _books.ReversePayment(_company.Id, first.Id, new(Day.AddDays(2), "Cancelled by bank"), Ct);
        await _books.VoidDocument(_company.Id, invoice.Id, new(Day.AddDays(3), "Duplicate order"), Ct);
        Assert.Empty(await _books.OpenItems(_company.Id, End, customer.Id, Ct));
        Assert.Equal(65_00L, (await _books.OpenItems(_company.Id, Day.AddDays(1), customer.Id, Ct)).Single().Outstanding);
        Assert.Equal(0L, (await _books.Dashboard(_company.Id, Start, End, null, Ct)).Revenue);
    }

    [Fact]
    public async Task BalancingLocksIsolationAndPostedRowsAreEnforced()
    {
        var other = await _books.CreateCompany(new("Separate Company", "USD", Start, End), Ct);
        var otherAccount = (await _books.List<Account>(other.Id, Ct)).First();
        var incomplete = new JournalInput(Day, "Opening capital", null, _branch.Id,
            [new(Account("1010"), 100m, 0), new(Account("3000"), 0, 99.99m)]);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.CreateJournal(_company.Id, incomplete, Ct));
        var different = incomplete with { Lines = [new(otherAccount.Id, 100m, 0), new(Account("3000"), 0, 100m)] };
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.CreateJournal(_company.Id, different, Ct));
        var journal = await _books.CreateJournal(_company.Id, incomplete with
            { Lines = [new(Account("1010"), 100m, 0), new(Account("3000"), 0, 100m)] }, Ct);
        var period = (await _books.List<Period>(_company.Id, Ct)).Single(row => row.Start <= Day && row.End >= Day);
        await _books.SetLock(_company.Id, period.Id, true, Ct);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.ChangeJournal(_company.Id, journal.Id, true, Ct));
        await _books.SetLock(_company.Id, period.Id, false, Ct);
        await _books.ChangeJournal(_company.Id, journal.Id, true, Ct);
        await Assert.ThrowsAsync<SqliteException>(() => _db.Database.ExecuteSqlRawAsync("UPDATE JournalLines SET Debit = Debit + 1 WHERE Debit > 0"));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.Journal(other.Id, journal.Id, Ct));
        var reversal = await _books.ReverseJournal(_company.Id, journal.Id, new(Day, "Correction"), Ct);
        Assert.Equal(journal.Id, reversal.ReversesId);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.ReverseJournal(_company.Id, journal.Id, new(Day, "Duplicate"), Ct));
        Assert.Equal(0L, (await _books.Dashboard(_company.Id, Start, End, null, Ct)).Cash);
    }

    [Fact]
    public async Task FifoInventoryPostsCostAndRejectsOversellingAtomically()
    {
        var supplier = await Contact(ContactType.Supplier);
        var customer = await Contact(ContactType.Customer);
        var product = await _books.AddProduct(_company.Id, new("STK-1", "Stock item", null, null, "box", true, 20, 5), Ct);
        async Task<Document> Move(DocumentType kind, int contact, int account, decimal quantity, decimal price, DateOnly date)
        {
            return await _books.SaveDocument(_company.Id, null, new(kind, date, date, _branch.Id, contact, null, null, null,
                [new("Stock item", account, product.Id, null, quantity, price, 0, false)]), Ct);
        }
        foreach (var cost in new[] { 5m, 7m })
        {
            var bill = await Move(DocumentType.Bill, supplier.Id, Account("1200"), 10, cost, Day);
            await _books.PostDocument(_company.Id, bill.Id, Ct);
        }
        var tooMany = await Move(DocumentType.Invoice, customer.Id, Account("4000"), 21, 20, Day.AddDays(1));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.PostDocument(_company.Id, tooMany.Id, Ct));
        var invoice = await Move(DocumentType.Invoice, customer.Id, Account("4000"), 12, 20, Day.AddDays(1));
        await _books.PostDocument(_company.Id, invoice.Id, Ct);
        var saved = (await _books.List<Product>(_company.Id, Ct)).Single();
        Assert.Equal(8m, saved.OnHand);
        Assert.Equal(56_00, saved.StockValue);
        Assert.Equal(64_00L, (await Report("income-statement")).Rows.Single(row => (string?)row[0] == "Cost of sales")[1]);
        Assert.Equal(56_00L, (await Report("inventory")).Rows.Single()[3]);
        await _books.VoidDocument(_company.Id, invoice.Id, new(Day.AddDays(2), "Stock returned by customer"), Ct);
        var returned = (await _books.List<Product>(_company.Id, Ct)).Single();
        Assert.Equal(20m, returned.OnHand);
        Assert.Equal(120_00L, returned.StockValue);
        Assert.Equal(0L, (await Report("income-statement")).Rows.Single(row => (string?)row[0] == "Cost of sales")[1]);
    }

    [Fact]
    public async Task ExportsAndBackupRestoreRetainExactBooks()
    {
        var report = await Report("trial-balance");
        Assert.Contains("Closing debit", System.Text.Encoding.UTF8.GetString(ReportExport.Csv(report)));
        Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(ReportExport.Excel(report)[..2]));
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(ReportExport.Pdf(report)[..5]));
        var source = Path.Combine(Path.GetTempPath(), $"ledgerdesk-backup-{Guid.NewGuid():N}.sqlite");
        var target = Path.Combine(Path.GetTempPath(), $"ledgerdesk-copy-{Guid.NewGuid():N}.sqlite");
        try
        {
            await using (var snapshot = new LocalBackup(ConnectionString(_file)).Snapshot())
            await using (var output = File.Create(source))
                await snapshot.CopyToAsync(output, Ct);
            LocalBackup.Restore(ConnectionString(target), source);
            await using var restored = new BooksDb(new DbContextOptionsBuilder<BooksDb>().UseSqlite(ConnectionString(target)).Options);
            Assert.Equal(_company.Name, (await restored.Companies.SingleAsync(Ct)).Name);
            Assert.Equal(_accounts.Count, await restored.Accounts.CountAsync(Ct));
        }
        finally
        {
            File.Delete(source);
            File.Delete(target);
        }
    }

    [Fact]
    public async Task SupplierPaymentBankMatchingAndYearClosingProtectBalances()
    {
        var supplier = await Contact(ContactType.Supplier);
        var bank = Account("1010");
        var bill = await _books.SaveDocument(_company.Id, null, new(DocumentType.Bill, Day, Day.AddDays(15),
            _branch.Id, supplier.Id, null, "supplier-001", null, [new("Rent", Account("6100"), null, null, 1, 150, 0, false)]), Ct);
        await _books.PostDocument(_company.Id, bill.Id, Ct);
        var payment = await _books.Pay(_company.Id, new(Day.AddDays(1), supplier.Id, bank, "Bank transfer", "transfer-1", "payment-key",
            [new(bill.Id, 100)]), Ct);
        var bankRows = new BankImport(bank, [new(Day.AddDays(1), "BT-1", "Supplier payment", -100)]);
        Assert.Equal(1, await _books.ImportBank(_company.Id, bankRows, Ct));
        Assert.Equal(0, await _books.ImportBank(_company.Id, bankRows, Ct));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.Reconcile(_company.Id, new(bank, Day.AddDays(2), -100), Ct));
        var row = (await _books.BankLines(_company.Id, bank, Ct)).Single();
        var bankEntry = (await _books.BankCandidates(_company.Id, bank, Ct)).Single();
        Assert.Equal(payment.JournalId, bankEntry.JournalId);
        await _books.MatchBank(_company.Id, row.Id, new(bankEntry.Id), Ct);
        var reconciled = await _books.Reconcile(_company.Id, new(bank, Day.AddDays(2), -100), Ct);
        Assert.Equal(0L, reconciled.Outstanding);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.MatchBank(_company.Id, row.Id, new(null), Ct));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.ReversePayment(_company.Id, payment.Id, new(Day.AddDays(1), "Backdated"), Ct));
        Assert.Equal(50_00L, (await _books.OpenItems(_company.Id, End, supplier.Id, Ct)).Single().Outstanding);

        var year = (await _books.List<FinancialYear>(_company.Id, Ct)).Single();
        var closed = await _books.CloseYear(_company.Id, year.Id, Ct);
        Assert.True(closed.Closed);
        Assert.All(await _books.List<Period>(_company.Id, Ct), period => Assert.True(period.Locked));
        Assert.Equal(-150_00L, (await Report("income-statement")).Rows.Single(item => (string?)item[0] == "Net profit")[1]);
        Assert.Equal(0L, (await Report("balance-sheet")).Rows.Single(item => (string?)item[0] == "Balance check")[1]);
    }

    [Fact]
    public async Task FixedAssetsAndIndirectCashFlowReconcile()
    {
        var capital = await _books.CreateJournal(_company.Id, new(Day, "Capital contribution", null, _branch.Id,
            [new(Account("1010"), 1200, 0), new(Account("3000"), 0, 1200)], CashFlowClass.Financing), Ct);
        await _books.ChangeJournal(_company.Id, capital.Id, true, Ct);
        var asset = await _books.AcquireAsset(_company.Id,
            new("Printer", "Equipment", Day, 1000, 100, 9, DepreciationMethod.StraightLine, 0, _branch.Id, Account("1010")), Ct);
        var through = new DateOnly(2026, 5, 31);
        await _books.Depreciate(_company.Id, asset.Id, new(through), Ct);
        await _books.Depreciate(_company.Id, asset.Id, new(through), Ct);
        Assert.Equal(2, (await _books.List<DepreciationEntry>(_company.Id, Ct)).Count);
        Assert.Equal(800_00L, (await Report("fixed-assets")).Rows.Single()[5]);
        await _books.DisposeAsset(_company.Id, asset.Id,
            new(through.AddDays(1), 850, Account("1010"), Account("4200"), Account("6000")), Ct);
        var flow = await Report("cash-flow");
        object? Cash(string label) => flow.Rows.Single(row => (string?)row[1] == label)[2];
        Assert.Equal(0L, Cash("Net cash from operating activities"));
        Assert.Equal(-150_00L, Cash("Net cash from investing activities"));
        Assert.Equal(1200_00L, Cash("Net cash from financing activities"));
        Assert.Equal(1050_00L, Cash("Closing cash"));
        Assert.Equal(0L, Cash("Cash reconciliation difference"));
        Assert.Equal(0L, (await Report("fixed-assets")).Rows.Single()[5]);
    }

    [Fact]
    public async Task RecurringExpensesGenerateDraftsOnceAndReportBudgetVariance()
    {
        var source = await _books.AddRecurring(_company.Id, new(new DateOnly(2026, 1, 31), 1, "Internet", _branch.Id,
            Account("1010"), Account("6200"), null, 10, null), Ct);
        var february = new DateOnly(2026, 2, 28);
        Assert.Equal(2, await _books.GenerateRecurring(_company.Id, source.Id, february, Ct));
        Assert.Equal(0, await _books.GenerateRecurring(_company.Id, source.Id, february, Ct));
        Assert.Equal(new DateOnly(2026, 3, 31), (await _books.List<RecurringExpense>(_company.Id, Ct)).Single().NextDate);
        var drafts = await _books.Documents(_company.Id, DocumentType.Expense, 1, Ct);
        Assert.Equal(2, drafts.Count);
        Assert.All(drafts, draft => Assert.Equal(DocumentStatus.Draft, draft.Status));
        var expense = drafts.First(row => row.Date == february);
        await _books.PostDocument(_company.Id, expense.Id, Ct);
        await _books.SetBudget(_company.Id, new(Account("6200"), february, 15), Ct);
        var budget = await Report("budget");
        Assert.Equal(500L, budget.Rows.Single()[4]);

        var attachment = await _books.Attach(_company.Id, "documents", expense.Id, "receipt.csv", "description,amount\nInternet,10\n"u8.ToArray(), Ct);
        Assert.Equal(attachment.Id, (await _books.Attachments(_company.Id, "documents", expense.Id, Ct)).Single().Id);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _books.Attach(_company.Id, "documents", expense.Id, "not-a-pdf.pdf", "some text"u8.ToArray(), Ct));
    }

    [Fact]
    public async Task CreditNotesAdjustLedgerTaxAndHistoricalReceivables()
    {
        var customer = await Contact(ContactType.Customer);
        var tax = await _books.AddTaxCode(_company.Id,
            new("AMOUNT", "Test rate", TaxKind.Vat, 10, Start, End, Account("1300"), Account("2100")), Ct);
        var invoice = await _books.SaveDocument(_company.Id, null, new(DocumentType.Invoice, Day, Day.AddDays(30), _branch.Id,
            customer.Id, null, null, null, [new("Service", Account("4100"), null, tax.Id, 1, 100, 0, false)]), Ct);
        await _books.PostDocument(_company.Id, invoice.Id, Ct);
        await _books.Pay(_company.Id, new(Day.AddDays(1), customer.Id, Account("1010"), "Bank", null, "initial",
            [new(invoice.Id, 45)]), Ct);
        var input = new NewSourceNote(Day.AddDays(2), "Price correction", null, "note1", [new(invoice.Lines.Single().Id, 20)]);
        var note = await _books.PostNote(_company.Id, invoice.Id, input, Ct);
        Assert.Equal(22_00L, note.Amount);
        Assert.Equal(note.Id, (await _books.PostNote(_company.Id, invoice.Id, input, Ct)).Id);
        Assert.Equal(65_00L, (await _books.OpenItems(_company.Id, Day.AddDays(1), customer.Id, Ct)).Single().Outstanding);
        Assert.Equal(43_00L, (await _books.OpenItems(_company.Id, Day.AddDays(2), customer.Id, Ct)).Single().Outstanding);
        Assert.Equal(-200L, (await Report("tax")).Rows.Single(row => (string?)row[1] == note.Number)[6]);
        Assert.Equal(43_00L, (await _books.Report(_company.Id, "contact-statement", Start, End, null, null, customer.Id, Ct)).Rows[^1][5]);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _books.Pay(_company.Id,
            new(Day.AddDays(3), customer.Id, Account("1010"), "Bank", null, "over-allocation", [new(invoice.Id, 50)]), Ct));
        await _books.ReverseNote(_company.Id, note.Id, new(Day.AddDays(4), "Cancelled correction"), Ct);
        Assert.Equal(65_00L, (await _books.OpenItems(_company.Id, End, customer.Id, Ct)).Single().Outstanding);
        Assert.Equal(43_00L, (await _books.OpenItems(_company.Id, Day.AddDays(3), customer.Id, Ct)).Single().Outstanding);
    }

    private static string ConnectionString(string path) => new SqliteConnectionStringBuilder
        { DataSource = path, Pooling = false, ForeignKeys = true }.ToString();
    private int Account(string code) => _accounts.Single(row => row.Code == code).Id;
    private Task<Contact> Contact(ContactType type) => _books.SaveContact(_company.Id, null, new(type, type.ToString(), null, null, null, null), Ct);
    private Task<Report> Report(string kind) => _books.Report(_company.Id, kind, Start, End, null, null, null, Ct);
}
