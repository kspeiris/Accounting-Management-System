using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    private sealed record StatementEvent(DateOnly Date, string Number, string Event, long Increase, long Decrease);

    private async Task<Report> ContactStatement(int company, int contactId, DateOnly start, DateOnly end, int? branch, CancellationToken ct)
    {
        var contact = await Record<Contact>(company, contactId, ct);
        var docs = await Scope<Document>(company).Where(row => row.ContactId == contact.Id && row.Type != DocumentType.Expense &&
            row.JournalId != null && row.Date <= end && (branch == null || row.BranchId == branch)).AsNoTracking()
            .Select(row => new { row.Id, row.Number, row.Date, row.Total, row.VoidDate }).ToListAsync(ct);
        var events = new List<StatementEvent>();
        foreach (var doc in docs)
        {
            events.Add(new(doc.Date, doc.Number, contact.Type == ContactType.Customer ? "Invoice" : "Bill", doc.Total, 0));
            if (doc.VoidDate is DateOnly reversed && reversed <= end)
                events.Add(new(reversed, doc.Number, "Voided", 0, doc.Total));
        }
        var settlements = await (from pay in Scope<Payment>(company)
                                 join allocation in db.Allocations on pay.Id equals allocation.PaymentId
                                 join doc in Scope<Document>(company) on allocation.DocumentId equals doc.Id
                                 where pay.ContactId == contact.Id && pay.Date <= end && (branch == null || doc.BranchId == branch)
                                 group allocation by new { pay.Number, pay.Date, pay.ReversedDate } into amounts
                                 select new { amounts.Key, Total = amounts.Sum(line => line.Amount) }).ToListAsync(ct);
        foreach (var payment in settlements)
        {
            events.Add(new(payment.Key.Date, payment.Key.Number, "Payment", 0, payment.Total));
            if (payment.Key.ReversedDate is DateOnly reversed && reversed <= end)
                events.Add(new(reversed, payment.Key.Number, "Payment reversal", payment.Total, 0));
        }
        var docIds = docs.Select(row => row.Id).ToArray();
        var notes = await Scope<SourceNote>(company).AsNoTracking().Where(row => docIds.Contains(row.DocumentId) && row.Date <= end).ToListAsync(ct);
        foreach (var note in notes)
        {
            events.Add(new(note.Date, note.Number, contact.Type == ContactType.Customer ? "Credit note" : "Debit note", 0, note.Amount));
            if (note.ReversedDate is DateOnly reversed && reversed <= end)
                events.Add(new(reversed, note.Number, "Note reversal", note.Amount, 0));
        }
        var balance = events.Where(row => row.Date < start).Sum(row => row.Increase - row.Decrease);
        List<object?[]> rows = [[null, null, "Opening balance", null, null, balance]];
        foreach (var row in events.Where(row => row.Date >= start).OrderBy(row => row.Date).ThenBy(row => row.Number).ThenBy(row => row.Event))
        {
            balance += row.Increase - row.Decrease;
            rows.Add([row.Date, row.Number, row.Event, row.Increase, row.Decrease, balance]);
        }
        rows.Add([end, null, "Closing balance", null, null, balance]);
        return new($"{contact.Type} statement · {contact.Name}", [new("Date"), new("Reference"), new("Event"),
            new("Charges", "money"), new("Credits", "money"), new("Balance", "money")], rows);
    }

    private async Task<Report> ComparativeIncome(int company, DateOnly from, DateOnly to, int? branch, CancellationToken ct)
    {
        var previous = await Ledger(company, from.AddYears(-1), to.AddYears(-1), branch, null).ToListAsync(ct);
        var current = await Ledger(company, from, to, branch, null).ToListAsync(ct);
        var now = Income(current.Where(row => row.Source != "Year close").ToList());
        var then = Income(previous.Where(row => row.Source != "Year close").ToList());
        var a = now.Rows.ToDictionary(row => (string)row[0]!, row => (long)row[1]!);
        var b = then.Rows.ToDictionary(row => (string)row[0]!, row => (long)row[1]!);
        var rows = a.Keys.Union(b.Keys).Select(label =>
        {
            var currentValue = a.GetValueOrDefault(label);
            var priorValue = b.GetValueOrDefault(label);
            var delta = currentValue - priorValue;
            var percent = priorValue == 0 ? (decimal?)null : decimal.Round(delta * 100m / Math.Abs(priorValue), 2);
            return new object?[] { label, currentValue, priorValue, delta, percent };
        }).ToList();
        return new("Year-over-year income", [new("Account"), new("Selected period", "money"), new("Previous year", "money"),
            new("Difference", "money"), new("Change (%)", "number")], rows);
    }
}
