using System.Text.Json;
using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService(BooksDb db)
{
    private IQueryable<T> Scope<T>(int companyId) where T : CompanyRecord =>
        db.Set<T>().Where(row => row.CompanyId == companyId);

    public async Task<Company> Company(int id, CancellationToken ct) =>
        await db.Companies.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw Missing("Company");

    private async Task<T> Record<T>(int companyId, int id, CancellationToken ct) where T : CompanyRecord =>
        await Scope<T>(companyId).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw Missing(typeof(T).Name);

    private static BusinessRuleException Missing(string name) => new(name + " was not found.", 404);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BusinessRuleException(message);
    }

    private static string Clean(string? value, string label, int limit = 200)
    {
        var result = Optional(value, limit);
        return result ?? throw new BusinessRuleException(label + " is required.");
    }

    private static string? Optional(string? value, int limit = 200)
    {
        value = value?.Trim();
        Check(value is null || value.Length <= limit, $"Text fields can hold up to {limit} characters.");
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private void Audit(int companyId, string action, string entity, int? id, object? after, object? before = null) =>
        db.Audit.Add(new AuditEvent
        {
            CompanyId = companyId, Timestamp = DateTime.UtcNow, Action = action, Entity = entity, EntityId = id,
            Before = before is null ? null : JsonSerializer.Serialize(before),
            After = after is null ? null : JsonSerializer.Serialize(after)
        });

    public Task<List<Company>> Companies(CancellationToken ct) => db.Companies.AsNoTracking().OrderBy(row => row.Name).ToListAsync(ct);

    public async Task<Company> CreateCompany(NewCompany input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var currency = (Optional(input.Currency, 3) ?? "LKR").ToUpperInvariant();
        Check(currency.Length == 3 && currency.All(character => character is >= 'A' and <= 'Z'), "Use a three-letter currency code.");
        Check(Enum.IsDefined(input.InventoryMethod), "Select a supported inventory method.");
        var company = new Company
        {
            Name = Clean(input.Name, "Company name"), Currency = currency, InventoryMethod = input.InventoryMethod,
            RegistrationNumber = Optional(input.RegistrationNumber), TaxNumber = Optional(input.TaxNumber),
            Address = Optional(input.Address, 1000), Email = Optional(input.Email), Phone = Optional(input.Phone),
            CreatedAt = DateTime.UtcNow
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);
        db.Branches.Add(new Branch { CompanyId = company.Id, Name = "Main" });
        foreach (var (code, name, type, role) in DefaultAccounts)
            db.Accounts.Add(new Account { CompanyId = company.Id, Code = code, Name = name, Type = type, Role = role,
                NonCurrent = code is "1500" or "1510" or "2500" });
        await AddYear(company.Id, new NewYear($"FY {input.YearStart.Year}", input.YearStart, input.YearEnd), ct);
        Audit(company.Id, "Created", nameof(Company), company.Id, company);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return company;
    }

    public async Task<Company> UpdateCompany(int id, CompanySettings input, CancellationToken ct)
    {
        var company = await Company(id, ct);
        var before = db.Entry(company).CurrentValues.ToObject();
        company.Name = Clean(input.Name, "Company name");
        company.RegistrationNumber = Optional(input.RegistrationNumber);
        company.TaxNumber = Optional(input.TaxNumber);
        company.Address = Optional(input.Address, 1000);
        company.Email = Optional(input.Email);
        company.Phone = Optional(input.Phone);
        Audit(id, "Updated", nameof(Company), id, company, before);
        await db.SaveChangesAsync(ct);
        return company;
    }

    public async Task<List<T>> List<T>(int company, CancellationToken ct) where T : CompanyRecord
    {
        await Company(company, ct);
        return await Scope<T>(company).AsNoTracking().OrderBy(row => row.Id).ToListAsync(ct);
    }

    public async Task<Branch> AddBranch(int company, NewBranch input, CancellationToken ct)
    {
        await Company(company, ct);
        return await Create(new Branch { CompanyId = company, Name = Clean(input.Name, "Branch name") }, ct);
    }

    private async Task<T> Create<T>(T row, CancellationToken ct) where T : CompanyRecord
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Add(row);
        await db.SaveChangesAsync(ct);
        Audit(row.CompanyId, "Created", typeof(T).Name, row.Id, row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row;
    }

    public async Task<FinancialYear> CreateYear(int company, NewYear input, CancellationToken ct)
    {
        await Company(company, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var year = await AddYear(company, input, ct);
        Audit(company, "Created", nameof(FinancialYear), year.Id, year);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return year;
    }

    private async Task<FinancialYear> AddYear(int company, NewYear input, CancellationToken ct)
    {
        Check(input.Start.Year >= 1900 && input.End.Year < 9999 && input.Start <= input.End && input.End.DayNumber - input.Start.DayNumber < 732,
            "Enter a valid financial year spanning up to two years.");
        Check(!await Scope<FinancialYear>(company).AnyAsync(y => y.Start <= input.End && y.End >= input.Start, ct),
            "Financial years cannot overlap.");
        var year = new FinancialYear { CompanyId = company, Name = Clean(input.Name, "Year name"), Start = input.Start, End = input.End };
        db.Years.Add(year);
        await db.SaveChangesAsync(ct);
        var start = year.Start;
        while (start <= year.End)
        {
            var monthEnd = new DateOnly(start.Year, start.Month, DateTime.DaysInMonth(start.Year, start.Month));
            var end = monthEnd < year.End ? monthEnd : year.End;
            db.Periods.Add(new Period { CompanyId = company, FinancialYearId = year.Id, Start = start, End = end });
            start = end.AddDays(1);
        }
        await db.SaveChangesAsync(ct);
        return year;
    }

    public async Task<Period> SetLock(int company, int id, bool locked, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var period = await Record<Period>(company, id, ct);
        var year = await Record<FinancialYear>(company, period.FinancialYearId, ct);
        Check(!year.Closed, "This financial year is closed.");
        Audit(company, locked ? "Locked" : "Opened", nameof(Period), id, new { Locked = locked }, new { period.Locked });
        period.Locked = locked;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return period;
    }

    public async Task<Account> SaveAccount(int company, int? id, NewAccount input, CancellationToken ct)
    {
        await Company(company, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var account = id is int key ? await Record<Account>(company, key, ct) : new Account { CompanyId = company };
        var before = id is null ? null : db.Entry(account).CurrentValues.ToObject();
        Check(Enum.IsDefined(input.Type) && Enum.IsDefined(input.Role), "Select a valid account classification.");
        Check(input.Role switch
        {
            AccountRole.Cash or AccountRole.Receivable or AccountRole.Inventory or AccountRole.FixedAsset or
                AccountRole.AccumulatedDepreciation => input.Type == AccountType.Asset,
            AccountRole.Payable => input.Type == AccountType.Liability,
            AccountRole.CostOfSales or AccountRole.DepreciationExpense => input.Type == AccountType.Expense,
            AccountRole.RetainedEarnings => input.Type == AccountType.Equity,
            AccountRole.Tax => input.Type is AccountType.Asset or AccountType.Liability,
            _ => true
        }, "The account role does not match the type.");
        Check(!input.NonCurrent || input.Type is AccountType.Asset or AccountType.Liability &&
            input.Role is AccountRole.General or AccountRole.FixedAsset or AccountRole.AccumulatedDepreciation,
            "Select a noncurrent asset or liability account.");
        if (id.HasValue)
        {
            Check(account.Type == input.Type && account.Role == input.Role, "Create a new account to use a different classification.");
            Check(input.Active || account.Role is AccountRole.General or AccountRole.Cash, "Control accounts must remain active.");
        }
        var parent = input.ParentId;
        while (parent is int parentId)
        {
            Check(id != parentId, "An account cannot be its own ancestor.");
            var parentAccount = await Record<Account>(company, parentId, ct);
            Check(parentAccount.Type == input.Type, "Parent and child accounts must have the same type.");
            parent = parentAccount.ParentId;
        }
        account.Code = Clean(input.Code, "Account code", 30).ToUpperInvariant();
        account.Name = Clean(input.Name, "Account name");
        account.Type = input.Type;
        account.Role = input.Role;
        account.ParentId = input.ParentId;
        account.Description = Optional(input.Description, 1000);
        account.NonCurrent = input.NonCurrent || input.Role is AccountRole.FixedAsset or AccountRole.AccumulatedDepreciation;
        account.Active = input.Active;
        if (id is null) db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);
        Audit(company, id is null ? "Created" : "Updated", nameof(Account), account.Id, account, before);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return account;
    }

    private static readonly (string, string, AccountType, AccountRole)[] DefaultAccounts =
    [
        ("1000", "Cash on hand", AccountType.Asset, AccountRole.Cash),
        ("1010", "Bank account", AccountType.Asset, AccountRole.Cash),
        ("1100", "Accounts receivable", AccountType.Asset, AccountRole.Receivable),
        ("1200", "Inventory", AccountType.Asset, AccountRole.Inventory),
        ("1300", "Recoverable tax", AccountType.Asset, AccountRole.Tax),
        ("1400", "Prepayments", AccountType.Asset, AccountRole.General),
        ("1500", "Property and equipment", AccountType.Asset, AccountRole.FixedAsset),
        ("1510", "Accumulated depreciation", AccountType.Asset, AccountRole.AccumulatedDepreciation),
        ("2000", "Accounts payable", AccountType.Liability, AccountRole.Payable),
        ("2100", "Output tax payable", AccountType.Liability, AccountRole.Tax),
        ("2200", "Taxes payable", AccountType.Liability, AccountRole.Tax),
        ("2500", "Long-term loans", AccountType.Liability, AccountRole.General),
        ("3000", "Owner’s capital", AccountType.Equity, AccountRole.General),
        ("3100", "Retained earnings", AccountType.Equity, AccountRole.RetainedEarnings),
        ("4000", "Sales revenue", AccountType.Revenue, AccountRole.General),
        ("4100", "Service revenue", AccountType.Revenue, AccountRole.General),
        ("4200", "Other income", AccountType.Revenue, AccountRole.General),
        ("5000", "Cost of goods sold", AccountType.Expense, AccountRole.CostOfSales),
        ("6000", "Operating expenses", AccountType.Expense, AccountRole.General),
        ("6100", "Rent", AccountType.Expense, AccountRole.General),
        ("6200", "Utilities", AccountType.Expense, AccountRole.General),
        ("6300", "Salaries", AccountType.Expense, AccountRole.General),
        ("6400", "Depreciation", AccountType.Expense, AccountRole.DepreciationExpense),
        ("6500", "Bank charges", AccountType.Expense, AccountRole.General)
    ];
}
