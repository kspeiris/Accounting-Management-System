using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<List<StatementLine>> BankLines(int company, int cash, CancellationToken ct)
    {
        await CashAccount(company, cash, ct);
        return await Scope<StatementLine>(company).AsNoTracking().Where(row => row.CashAccountId == cash)
            .OrderByDescending(row => row.Date).ThenByDescending(row => row.Id).ToListAsync(ct);
    }

    public async Task<int> ImportBank(int company, BankImport input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await CashAccount(company, input.CashAccountId, ct);
        Check(input.Rows is { Count: >= 1 and <= 5000 } && input.Rows.All(row => row is not null),
            "Import between 1 and 5000 valid statement rows.");
        var cutoff = await LastBankDate(company, input.CashAccountId, ct);
        var previous = await Scope<StatementLine>(company).Where(row => row.CashAccountId == input.CashAccountId)
            .ToDictionaryAsync(row => row.Reference, StringComparer.Ordinal, ct);
        var count = 0;
        foreach (var inputRow in input.Rows)
        {
            var date = ValidDate(inputRow.Date);
            var reference = Clean(inputRow.Reference, "Bank transaction ID");
            var description = Clean(inputRow.Description, "Transaction description", 1000);
            var amount = Amount.Store(inputRow.Amount);
            Check(amount != 0, "Bank statement amounts must be nonzero.");
            if (previous.TryGetValue(reference, out var found))
            {
                Check(found.Date == date && found.Amount == amount, "A bank transaction ID was reused for a different amount or date.");
                continue;
            }
            Check(cutoff is null || date > cutoff, "The import contains a new transaction in a reconciled period.");
            var item = new StatementLine { CompanyId = company, CashAccountId = input.CashAccountId, Date = date,
                Reference = reference, Description = description, Amount = amount };
            previous.Add(reference, item);
            db.StatementLines.Add(item);
            count++;
        }
        Audit(company, "Imported", nameof(StatementLine), null, new { input.CashAccountId, Imported = count });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return count;
    }

    public async Task<List<CashEntry>> BankCandidates(int company, int cash, CancellationToken ct)
    {
        await CashAccount(company, cash, ct);
        var matches = Scope<StatementLine>(company).Where(row => row.CashAccountId == cash && row.JournalLineId != null);
        return await (from journal in Scope<Journal>(company).AsNoTracking()
                      join line in db.JournalLines.AsNoTracking() on journal.Id equals line.JournalId
                      where line.AccountId == cash && journal.Status == JournalStatus.Posted &&
                          !matches.Any(row => row.JournalLineId == line.Id)
                      orderby journal.Date descending, line.Id descending
                      select new CashEntry(line.Id, journal.Id, journal.Date, journal.Number, line.Memo ?? journal.Memo,
                          line.Debit - line.Credit)).ToListAsync(ct);
    }

    public async Task<StatementLine> MatchBank(int company, int id, BankMatch input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await Record<StatementLine>(company, id, ct);
        Check(row.ReconciliationId is null, "This statement line has already been reconciled.");
        if (input.JournalLineId is int lineId)
        {
            var match = await (from journal in Scope<Journal>(company)
                              join line in db.JournalLines on journal.Id equals line.JournalId
                              where journal.Status == JournalStatus.Posted && line.Id == lineId && line.AccountId == row.CashAccountId
                              select line).SingleOrDefaultAsync(ct);
            Check(match is not null && match.Debit - match.Credit == row.Amount, "The ledger line must use this bank account and amount.");
            Check(!await Scope<StatementLine>(company).AnyAsync(item => item.JournalLineId == lineId && item.Id != id, ct),
                "This ledger line is already matched.");
        }
        var before = row.JournalLineId;
        row.JournalLineId = input.JournalLineId;
        Audit(company, input.JournalLineId is null ? "Unmatched" : "Matched", nameof(StatementLine), id,
            new { row.JournalLineId }, new { JournalLineId = before });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return row;
    }

    public async Task<Reconciliation> Reconcile(int company, ReconciliationInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await CashAccount(company, input.CashAccountId, ct);
        var date = ValidDate(input.Date);
        var previous = await LastBankDate(company, input.CashAccountId, ct);
        Check(previous is null || date > previous, "Choose a date after the last reconciliation.");
        var subset = Scope<StatementLine>(company).Where(row => row.CashAccountId == input.CashAccountId && row.Date <= date);
        var pending = await subset.Where(row => row.ReconciliationId == null).ToListAsync(ct);
        Check(pending.All(row => row.JournalLineId.HasValue), "Match all imported statement lines through the closing date first.");
        var ledger = await Ledger(company, null, date, null, input.CashAccountId).ToListAsync(ct);
        var ledgerIds = ledger.Select(row => row.Id).ToHashSet();
        Check(pending.All(row => ledgerIds.Contains(row.JournalLineId!.Value)), "A matched ledger line is dated after the closing date.");
        var matched = await subset.SumAsync(row => row.Amount, ct);
        var declared = Amount.Store(input.StatementBalance);
        Check(declared == matched, "The statement balance must equal the reconciled movements since the opening balance.");
        var book = ledger.Sum(row => row.Net);
        var reconciliation = new Reconciliation { CompanyId = company, Date = date, CashAccountId = input.CashAccountId,
            StatementBalance = declared, BookBalance = book, Outstanding = book - matched, MatchedCount = pending.Count };
        db.Reconciliations.Add(reconciliation);
        await db.SaveChangesAsync(ct);
        foreach (var row in pending) row.ReconciliationId = reconciliation.Id;
        Audit(company, "Completed", nameof(Reconciliation), reconciliation.Id, reconciliation);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return reconciliation;
    }

    private Task<DateOnly?> LastBankDate(int company, int cash, CancellationToken ct) =>
        Scope<Reconciliation>(company).Where(row => row.CashAccountId == cash).MaxAsync(row => (DateOnly?)row.Date, ct);

    private async Task CheckBankCutoff(int company, DateOnly date, List<JournalLine> lines, CancellationToken ct)
    {
        var accounts = lines.Select(line => line.AccountId).Distinct().ToArray();
        Check(!await Scope<Reconciliation>(company).AnyAsync(row => accounts.Contains(row.CashAccountId) && row.Date >= date, ct),
            "A cash account has already been reconciled through the posting date.");
    }

    private async Task<Report> ReconciliationReport(int company, DateOnly start, DateOnly end, int? accountId, CancellationToken ct)
    {
        var data = await (from row in Scope<Reconciliation>(company)
                          join account in Scope<Account>(company) on row.CashAccountId equals account.Id
                          where row.Date >= start && row.Date <= end && (accountId == null || account.Id == accountId)
                          orderby row.Date
                          select new { row.Date, account.Name, row.StatementBalance, row.BookBalance, row.Outstanding, row.MatchedCount }).ToListAsync(ct);
        return new("Bank reconciliations", [new("Date"), new("Account"), new("Statement balance", "money"),
            new("Book balance", "money"), new("Uncleared items", "money"), new("Matches", "number")],
            data.Select(row => new object?[] { row.Date, row.Name, row.StatementBalance, row.BookBalance, row.Outstanding, row.MatchedCount }).ToList());
    }
}
