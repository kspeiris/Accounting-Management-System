using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<List<Payment>> Payments(int company, ContactType? type, int page, CancellationToken ct)
    {
        await Company(company, ct);
        var list = Scope<Payment>(company).AsNoTracking();
        if (type is ContactType selection)
            list = list.Where(row => Scope<Contact>(company).Any(person => person.Id == row.ContactId && person.Type == selection));
        return await list.Include(row => row.Allocations)
            .OrderByDescending(row => row.Date).ThenByDescending(row => row.Id)
            .Skip((Math.Clamp(page, 1, 100_000) - 1) * 50).Take(50).ToListAsync(ct);
    }

    public async Task<Payment> Pay(int company, PaymentInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var key = Clean(input.Key, "Payment request key", 100);
        var date = ValidDate(input.Date);
        var method = Clean(input.Method, "Payment method", 50);
        var reference = Optional(input.Reference);
        Check(Enum.IsDefined(input.CashFlow), "Select a valid cash flow classification.");
        Check(input.Allocations is { Count: >= 1 and <= 250 } && input.Allocations.All(row => row is not null),
            "Allocate this payment to between 1 and 250 valid documents.");
        Check(input.Allocations.Select(row => row.DocumentId).Distinct().Count() == input.Allocations.Count,
            "A document can appear only once per payment.");
        var allocations = input.Allocations.Select(row => new Allocation
            { DocumentId = row.DocumentId, Amount = Amount.Store(row.Amount) }).ToList();
        Check(allocations.All(row => row.Amount > 0), "Every allocation must be positive.");
        var previous = await Scope<Payment>(company).Include(row => row.Allocations).SingleOrDefaultAsync(row => row.Key == key, ct);
        if (previous is not null)
        {
            Check(previous.Date == date && previous.Method == method && previous.Reference == reference
                && previous.ContactId == input.ContactId && previous.CashAccountId == input.CashAccountId
                && (await Journal(company, previous.JournalId, ct)).CashFlow == input.CashFlow
                && previous.Allocations.Select(row => (row.DocumentId, row.Amount)).ToHashSet()
                    .SetEquals(allocations.Select(row => (row.DocumentId, row.Amount))), "This payment request key is already in use.");
            return previous;
        }
        var contact = await Record<Contact>(company, input.ContactId, ct);
        var cash = await CashAccount(company, input.CashAccountId, ct);
        var customer = contact.Type == ContactType.Customer;
        var control = await Control(company, customer ? AccountRole.Receivable : AccountRole.Payable, ct);
        var documents = new List<Document>();
        foreach (var allocation in allocations)
        {
            var doc = await Record<Document>(company, allocation.DocumentId, ct);
            Check(doc.Status == DocumentStatus.Posted && doc.Date <= date && doc.ContactId == contact.Id
                && doc.Type == (customer ? DocumentType.Invoice : DocumentType.Bill), "Choose an eligible posted document for this contact.");
            await CheckLastSettlement(company, doc.Id, date, ct);
            Check(allocation.Amount <= doc.Total - doc.Paid - doc.Credited, "Allocation exceeds the outstanding balance.");
            documents.Add(doc);
        }
        Check(documents.All(doc => doc.BranchId == documents[0].BranchId), "Allocate one payment to documents from the same branch.");
        var total = allocations.Sum(row => row.Amount);
        var payment = new Payment
        {
            CompanyId = company, Key = key, Number = await Next<Payment>(company, customer ? "RCPT" : "PAY", ct),
            Date = date, ContactId = contact.Id, CashAccountId = cash.Id, Method = method, Reference = reference,
            Total = total, Allocations = allocations
        };
        var bankPosting = customer ? total : -total;
        var lines = new List<JournalLine>();
        AddSigned(lines, cash.Id, bankPosting);
        AddSigned(lines, control.Id, -bankPosting);
        var journal = await Post(company, date, documents[0].BranchId, $"Payment {payment.Number}", reference, "Payment", null,
            lines, ct, cashFlow: input.CashFlow);
        payment.JournalId = journal.Id;
        db.Payments.Add(payment);
        for (var i = 0; i < documents.Count; i++) documents[i].Paid += allocations[i].Amount;
        await db.SaveChangesAsync(ct);
        Audit(company, "Posted", nameof(Payment), payment.Id, payment);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return payment;
    }

    public async Task<Payment> ReversePayment(int company, int id, ReverseInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var payment = await Scope<Payment>(company).Include(row => row.Allocations).SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw Missing("Payment");
        if (payment.ReversedDate.HasValue) return payment;
        var journal = await Journal(company, payment.JournalId, ct);
        await Reverse(journal, input, null, ct);
        foreach (var allocation in payment.Allocations)
        {
            var doc = await Record<Document>(company, allocation.DocumentId, ct);
            doc.Paid -= allocation.Amount;
        }
        payment.ReversedDate = input.Date;
        Audit(company, "Reversed", nameof(Payment), id, new { payment.ReversedDate });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return payment;
    }
}
