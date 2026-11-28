using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<List<Journal>> Journals(int company, DateOnly? from, DateOnly? to, int page, CancellationToken ct)
    {
        await Company(company, ct);
        var query = Scope<Journal>(company).AsNoTracking();
        if (from is DateOnly start) query = query.Where(row => row.Date >= start);
        if (to is DateOnly end) query = query.Where(row => row.Date <= end);
        return await query.Include(row => row.Lines).OrderByDescending(row => row.Date).ThenByDescending(row => row.Id)
            .Skip((Math.Clamp(page, 1, 100_000) - 1) * 50).Take(50).ToListAsync(ct);
    }

    public Task<Journal> CreateJournal(int company, JournalInput input, CancellationToken ct) => SaveJournal(company, null, input, ct);

    public async Task<Journal> SaveJournal(int company, int? id, JournalInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await Company(company, ct);
        await Record<Branch>(company, input.BranchId, ct);
        Check(input.Lines is { Count: >= 2 and <= 500 } && input.Lines.All(line => line is not null),
            "Add between 2 and 500 valid journal lines.");
        Check(input.Lines.All(line => line.Debit >= 0 && line.Credit >= 0), "Debit and credit amounts cannot be negative.");
        Check(Enum.IsDefined(input.CashFlow), "Select a valid cash flow classification.");
        var lines = input.Lines.Select(line => Line(line.AccountId, Amount.Store(line.Debit), Amount.Store(line.Credit), line.Memo)).ToList();
        await ValidateLines(company, lines, true, false, ct);
        var journal = id is int key ? await Journal(company, key, ct) : new Journal
            { CompanyId = company, Number = await Next<Journal>(company, "JE", ct) };
        Check(journal.Status == JournalStatus.Draft && journal.Source == "Manual", "Only manual journal drafts can be edited.");
        var before = id.HasValue ? new { journal.Date, journal.Memo, journal.Reference, journal.BranchId,
            journal.CashFlow, Lines = journal.Lines.ToList() } : null;
        journal.Date = ValidDate(input.Date);
        journal.Memo = Clean(input.Memo, "Description", 1000);
        journal.Reference = Optional(input.Reference);
        journal.BranchId = input.BranchId;
        journal.CashFlow = input.CashFlow;
        if (id.HasValue) db.JournalLines.RemoveRange(journal.Lines);
        else db.Journals.Add(journal);
        journal.Lines = lines;
        await db.SaveChangesAsync(ct);
        Audit(company, id.HasValue ? "Updated" : "Created", nameof(Journal), journal.Id, journal, before);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return journal;
    }

    public async Task<Journal> ChangeJournal(int company, int id, bool post, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var journal = await Journal(company, id, ct);
        Check(journal.Source == "Manual", "Use the original workflow for this journal.");
        if (journal.Status == JournalStatus.Posted && post) return journal;
        if (journal.Status == JournalStatus.Approved && !post) return journal;
        Check(journal.Status is JournalStatus.Draft or JournalStatus.Approved, "Only an open journal draft can be approved or posted.");
        if (post)
        {
            await OpenPeriod(company, journal.Date, ct);
            await ValidateLines(company, journal.Lines, true, false, ct);
            await CheckBankCutoff(company, journal.Date, journal.Lines, ct);
        }
        var status = journal.Status;
        journal.Status = post ? JournalStatus.Posted : JournalStatus.Approved;
        if (post) journal.PostedAt = DateTime.UtcNow;
        Audit(company, post ? "Posted" : "Approved", nameof(Journal), id, new { journal.Status }, new { Status = status });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return journal;
    }

    public async Task<Journal> VoidJournal(int company, int id, ReverseInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var journal = await Journal(company, id, ct);
        Check(journal.Source == "Manual", "Use the original workflow for this journal.");
        if (journal.Status == JournalStatus.Void) return journal;
        Check(journal.Status is JournalStatus.Draft or JournalStatus.Approved, "Reverse posted journals to correct them.");
        var date = ValidDate(input.Date);
        var reason = Clean(input.Memo, "Void reason", 1000);
        var before = journal.Status;
        journal.Status = JournalStatus.Void;
        Audit(company, "Voided", nameof(Journal), id, new { journal.Status, Date = date, Reason = reason }, new { Status = before });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return journal;
    }

    public async Task<Journal> ReverseJournal(int company, int id, ReverseInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var journal = await Journal(company, id, ct);
        Check(journal.Source == "Manual",
            "Use the original workflow to reverse this posting.");
        var result = await Reverse(journal, input, null, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<Journal> Journal(int company, int id, CancellationToken ct) =>
        await Scope<Journal>(company).Include(row => row.Lines).SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw Missing("Journal");

    private async Task<Journal> Reverse(Journal original, ReverseInput input, int? sourceId, CancellationToken ct)
    {
        Check(original.Status == JournalStatus.Posted, "Only posted entries can be reversed.");
        Check(input.Date >= original.Date, "Reversal date must be on or after the original posting.");
        Check(!await Scope<Journal>(original.CompanyId).AnyAsync(row => row.ReversesId == original.Id, ct), "This journal already has a reversal.");
        return await Post(original.CompanyId, input.Date, original.BranchId, Clean(input.Memo, "Reversal reason", 1000),
            original.Number, "Reversal", sourceId,
            original.Lines.Select(row => Line(row.AccountId, row.Credit, row.Debit, row.Memo)).ToList(), ct, original.Id, original.CashFlow);
    }

    private async Task<Journal> Post(int company, DateOnly date, int branch, string memo, string? reference, string source,
        int? sourceId, List<JournalLine> lines, CancellationToken ct, int? reverses = null, CashFlowClass cashFlow = CashFlowClass.Operating)
    {
        await OpenPeriod(company, date, ct);
        await Record<Branch>(company, branch, ct);
        await ValidateLines(company, lines, false, reverses.HasValue || source is "Year close" or "Credit note" or "Debit note", ct);
        await CheckBankCutoff(company, date, lines, ct);
        var journal = new Journal
        {
            CompanyId = company, Number = await Next<Journal>(company, "JE", ct), Date = date, BranchId = branch,
            Memo = memo, Reference = reference, Source = source, SourceId = sourceId, ReversesId = reverses, CashFlow = cashFlow, Lines = lines
        };
        db.Journals.Add(journal);
        await db.SaveChangesAsync(ct);
        journal.Status = JournalStatus.Posted;
        journal.PostedAt = DateTime.UtcNow;
        Audit(company, reverses.HasValue ? "Reversed" : "Posted", nameof(Journal), journal.Id, new { journal.Number, source, sourceId, reverses });
        await db.SaveChangesAsync(ct);
        return journal;
    }

    private async Task ValidateLines(int company, List<JournalLine> lines, bool manual, bool allowInactive, CancellationToken ct)
    {
        Check(lines.Count is >= 2 and <= 5000, "A journal must contain between 2 and 5000 lines.");
        Check(lines.All(row => row.Debit > 0 && row.Credit == 0 || row.Credit > 0 && row.Debit == 0),
            "Each journal line must have a positive debit or credit.");
        Check(lines.Sum(row => (decimal)row.Debit) == lines.Sum(row => (decimal)row.Credit), "Total debits must equal total credits.");
        var ids = lines.Select(row => row.AccountId).Distinct().ToArray();
        var accounts = await Scope<Account>(company).Where(row => ids.Contains(row.Id)).ToListAsync(ct);
        Check(accounts.Count == ids.Length && (allowInactive || accounts.All(row => row.Active)), "Select active accounts belonging to this company.");
        Check(!manual || accounts.All(row => row.Role is not (AccountRole.Receivable or AccountRole.Payable or AccountRole.Inventory or
            AccountRole.FixedAsset or AccountRole.AccumulatedDepreciation)),
            "Use the source register for receivable, payable, inventory, and fixed asset control accounts.");
    }

    private async Task OpenPeriod(int company, DateOnly date, CancellationToken ct)
    {
        ValidDate(date);
        Check(await Scope<Period>(company).AnyAsync(row => row.Start <= date && row.End >= date && !row.Locked, ct),
            "The posting date must fall within an open accounting period.");
    }

    private static DateOnly ValidDate(DateOnly date)
    {
        Check(date.Year is >= 1900 and < 9999, "Enter a valid date.");
        return date;
    }

    private async Task<string> Next<T>(int company, string prefix, CancellationToken ct) where T : CompanyRecord
    {
        var last = await Scope<T>(company).MaxAsync(row => (int?)row.Id, ct) ?? 0;
        return $"{prefix}-{last + 1:D6}";
    }

    private async Task<Account> Control(int company, AccountRole role, CancellationToken ct) =>
        await Scope<Account>(company).Where(row => row.Role == role && row.Active).OrderBy(row => row.Id).FirstOrDefaultAsync(ct)
        ?? throw new BusinessRuleException($"Configure a {role} control account.");

    private static JournalLine Line(int account, long debit, long credit, string? memo = null) =>
        new() { AccountId = account, Debit = debit, Credit = credit, Memo = Optional(memo, 1000) };

    private static void AddSigned(List<JournalLine> lines, int account, long net)
    {
        if (net > 0) lines.Add(Line(account, net, 0));
        if (net < 0) lines.Add(Line(account, 0, -net));
    }

    public async Task<FinancialYear> CloseYear(int company, int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var year = await Record<FinancialYear>(company, id, ct);
        if (year.Closed) return year;
        Check(!await Scope<FinancialYear>(company).AnyAsync(row => row.End < year.Start && !row.Closed, ct),
            "Close earlier financial years first.");
        var periods = await Scope<Period>(company).Where(row => row.FinancialYearId == id).ToListAsync(ct);
        var closingPeriod = periods.Single(row => row.End == year.End);
        Check(!closingPeriod.Locked, "Open the final accounting period before closing the year.");
        Check(!await Scope<Journal>(company).AnyAsync(row => row.Date >= year.Start && row.Date <= year.End &&
                (row.Status == JournalStatus.Draft || row.Status == JournalStatus.Approved), ct)
            && !await Scope<Document>(company).AnyAsync(row => row.Date >= year.Start && row.Date <= year.End &&
                (row.Status == DocumentStatus.Draft || row.Status == DocumentStatus.Approved), ct),
            "Resolve unposted journals and documents before closing the year.");
        var retained = await Control(company, AccountRole.RetainedEarnings, ct);
        var balances = await (from journal in Scope<Journal>(company)
                              join line in db.JournalLines on journal.Id equals line.JournalId
                              join account in db.Accounts on line.AccountId equals account.Id
                              where journal.Status == JournalStatus.Posted && journal.Date >= year.Start && journal.Date <= year.End
                                  && (account.Type == AccountType.Revenue || account.Type == AccountType.Expense)
                              group line by new { journal.BranchId, line.AccountId } into amounts
                              select new { amounts.Key.BranchId, amounts.Key.AccountId, Net = amounts.Sum(row => row.Debit - row.Credit) }).ToListAsync(ct);
        foreach (var branch in balances.Where(row => row.Net != 0).GroupBy(row => row.BranchId))
        {
            var lines = new List<JournalLine>();
            foreach (var balance in branch) AddSigned(lines, balance.AccountId, -balance.Net);
            AddSigned(lines, retained.Id, branch.Sum(row => row.Net));
            var close = await Post(company, year.End, branch.Key, $"Close {year.Name}", null, "Year close", null, lines, ct);
            year.ClosingJournalId ??= close.Id;
        }
        foreach (var period in periods) period.Locked = true;
        year.Closed = true;
        Audit(company, "Closed", nameof(FinancialYear), id, year);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return year;
    }
}
