using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<List<AttachmentInfo>> Attachments(int company, string owner, int id, CancellationToken ct)
    {
        await VerifyOwner(company, owner, id, ct);
        return await Scope<Attachment>(company).AsNoTracking().Where(row => row.OwnerType == owner && row.OwnerId == id)
            .OrderBy(row => row.Id).Select(row => new AttachmentInfo(row.Id, row.Name, row.ContentType, row.Content.Length, row.CreatedAt)).ToListAsync(ct);
    }

    public async Task<AttachmentInfo> Attach(int company, string owner, int id, string name, byte[] content, CancellationToken ct)
    {
        await VerifyOwner(company, owner, id, ct);
        name = Clean(Path.GetFileName(name), "File name");
        Check(content is { Length: > 0 and <= 8 * 1024 * 1024 }, "Select a file up to 8 MB.");
        var type = AttachmentType(name, content);
        var row = new Attachment { CompanyId = company, OwnerType = owner, OwnerId = id, Name = name, ContentType = type, Content = content, CreatedAt = DateTime.UtcNow };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Attachments.Add(row);
        await db.SaveChangesAsync(ct);
        var info = new AttachmentInfo(row.Id, name, type, content.Length, row.CreatedAt);
        Audit(company, "Attached", nameof(Attachment), row.Id, new { owner, OwnerId = id, info });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return info;
    }

    public Task<Attachment> DownloadAttachment(int company, int id, CancellationToken ct) => Record<Attachment>(company, id, ct);

    private async Task VerifyOwner(int company, string owner, int id, CancellationToken ct)
    {
        var exists = owner switch
        {
            "documents" => await Scope<Document>(company).AnyAsync(row => row.Id == id, ct),
            "journals" => await Scope<Journal>(company).AnyAsync(row => row.Id == id, ct),
            "payments" => await Scope<Payment>(company).AnyAsync(row => row.Id == id, ct),
            "assets" => await Scope<FixedAsset>(company).AnyAsync(row => row.Id == id, ct),
            "bank-lines" => await Scope<StatementLine>(company).AnyAsync(row => row.Id == id, ct),
            _ => false
        };
        if (!exists) throw Missing("Attachment owner");
    }

    private static string AttachmentType(string name, byte[] bytes)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        var data = bytes.AsSpan();
        if (extension == ".pdf" && data.StartsWith("%PDF-"u8) && data.IndexOf("%%EOF"u8) >= 0) return "application/pdf";
        if (extension == ".png" && data.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (extension is ".jpg" or ".jpeg" && data.StartsWith(new byte[] { 255, 216, 255 })) return "image/jpeg";
        if (extension == ".csv" && !data.Contains((byte)0))
        {
            try
            {
                _ = new UTF8Encoding(false, true).GetCharCount(data);
                return "text/csv";
            }
            catch (DecoderFallbackException) { throw new BusinessRuleException("CSV attachments must use UTF-8 encoding."); }
        }
        if (extension == ".xlsx" && data.StartsWith("PK"u8))
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                if (zip.GetEntry("[Content_Types].xml") is not null && zip.GetEntry("xl/workbook.xml") is not null &&
                    zip.Entries.Count <= 2000 && zip.Entries.Sum(entry => entry.Length) <= 80L * 1024 * 1024)
                    return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            }
            catch (InvalidDataException) { }
        }
        throw new BusinessRuleException("Upload a valid PDF, PNG, JPEG, CSV, or XLSX file.");
    }

    public async Task<Budget> SetBudget(int company, NewBudget input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var account = await Record<Account>(company, input.AccountId, ct);
        Check(account.Active && account.Type is AccountType.Revenue or AccountType.Expense && input.Amount >= 0,
            "Choose an active revenue or expense account and a nonnegative amount.");
        ValidDate(input.Month);
        var month = new DateOnly(input.Month.Year, input.Month.Month, 1);
        var row = await Scope<Budget>(company).SingleOrDefaultAsync(item => item.AccountId == account.Id && item.Month == month, ct);
        var before = row?.Amount;
        if (row is null)
        {
            row = new Budget { CompanyId = company, AccountId = account.Id, Month = month };
            db.Budgets.Add(row);
        }
        row.Amount = Amount.Store(input.Amount);
        await db.SaveChangesAsync(ct);
        Audit(company, "Budgeted", nameof(Budget), row.Id, row, before);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row;
    }

    private async Task<Report> BudgetReport(int company, DateOnly start, DateOnly end, int? accountId, CancellationToken ct)
    {
        var firstMonth = new DateOnly(start.Year, start.Month, 1);
        var actual = await Ledger(company, start, end, null, accountId).ToListAsync(ct);
        var amounts = actual.Where(row => row.Source != "Year close" && row.Type is AccountType.Revenue or AccountType.Expense)
            .GroupBy(row => (row.AccountId, Month: new DateOnly(row.Date.Year, row.Date.Month, 1)))
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Type == AccountType.Revenue ? -row.Net : row.Net));
        var budget = await Scope<Budget>(company).Where(row => row.Month >= firstMonth && row.Month <= end && (accountId == null || row.AccountId == accountId))
            .AsNoTracking().ToListAsync(ct);
        var targets = budget.ToDictionary(row => (row.AccountId, row.Month), row =>
        {
            var monthEnd = MonthEnd(row.Month);
            var first = row.Month < start ? start : row.Month;
            var last = monthEnd > end ? end : monthEnd;
            return Prorate(row.Amount, last.DayNumber - first.DayNumber + 1, monthEnd.Day);
        });
        var accounts = await Scope<Account>(company).AsNoTracking().ToDictionaryAsync(row => row.Id, ct);
        var rows = targets.Keys.Union(amounts.Keys).OrderBy(key => key.Month).ThenBy(key => accounts[key.AccountId].Code)
            .Select(key =>
            {
                var item = accounts[key.AccountId];
                var target = targets.GetValueOrDefault(key);
                var real = amounts.GetValueOrDefault(key);
                return new object?[] { key.Month.ToString("yyyy-MM"), item.Name, target, real,
                    item.Type == AccountType.Revenue ? real - target : target - real };
            }).ToList();
        return new("Budget versus actual", [new("Month"), new("Account"), new("Budget", "money"), new("Actual", "money"), new("Favorable variance", "money")], rows);
    }

    public async Task<RecurringExpense> AddRecurring(int company, NewRecurringExpense input, CancellationToken ct)
    {
        await Record<Branch>(company, input.BranchId, ct);
        await CashAccount(company, input.CashAccountId, ct);
        var account = await Record<Account>(company, input.ExpenseAccountId, ct);
        Check(account.Active && account.Type == AccountType.Expense && account.Role is AccountRole.General or AccountRole.CostOfSales
            && input.Amount > 0 && input.IntervalMonths is >= 1 and <= 120,
            "Select an active expense account, a positive amount, and an interval of 1 to 120 months.");
        Check(Amount.Store(input.Amount) > 0, "The amount must be at least one cent after rounding.");
        if (input.SupplierId is int supplier)
            Check(await Record<Contact>(company, supplier, ct) is { Type: ContactType.Supplier, Active: true }, "Select an active supplier.");
        if (input.TaxCodeId is int tax)
            Check((await Record<TaxCode>(company, tax, ct)).Kind is TaxKind.Vat or TaxKind.Other, "Select a VAT or other invoice tax code.");
        return await Create(new RecurringExpense { CompanyId = company, Name = Clean(input.Name, "Expense name"), NextDate = ValidDate(input.NextDate),
            IntervalMonths = input.IntervalMonths, Template = JsonSerializer.Serialize(input) }, ct);
    }

    public async Task<RecurringExpense> SetRecurring(int company, int id, bool active, CancellationToken ct)
    {
        var row = await Record<RecurringExpense>(company, id, ct);
        Audit(company, active ? "Resumed" : "Paused", nameof(RecurringExpense), id, new { Active = active }, new { row.Active });
        row.Active = active;
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<int> GenerateRecurring(int company, int id, DateOnly through, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await Record<RecurringExpense>(company, id, ct);
        Check(row.Active, "Resume this recurring expense first.");
        ValidDate(through);
        var template = JsonSerializer.Deserialize<NewRecurringExpense>(row.Template)!;
        var generated = 0;
        while (row.NextDate <= through && generated < 24)
        {
            var date = row.NextDate;
            var taxId = template.TaxCodeId;
            if (taxId is int idToLookUp)
            {
                var original = await Record<TaxCode>(company, idToLookUp, ct);
                var rate = await Scope<TaxCode>(company).SingleOrDefaultAsync(tax => tax.Code == original.Code &&
                    tax.EffectiveFrom <= date && (tax.EffectiveTo == null || tax.EffectiveTo >= date), ct);
                Check(rate is not null, "Configure a tax rate for the scheduled date.");
                taxId = rate!.Id;
            }
            await SaveDocumentCore(company, null, new DocumentInput(DocumentType.Expense, date, date, template.BranchId,
                template.SupplierId, template.CashAccountId, $"Recurring #{id}", null,
                [new(template.Name, template.ExpenseAccountId, null, taxId, 1, template.Amount, 0, false)]), ct);
            var next = date.AddMonths(row.IntervalMonths);
            row.NextDate = new DateOnly(next.Year, next.Month, Math.Min(template.NextDate.Day, DateTime.DaysInMonth(next.Year, next.Month)));
            generated++;
        }
        Audit(company, "Generated drafts", nameof(RecurringExpense), id, new { generated, row.NextDate });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return generated;
    }
}
