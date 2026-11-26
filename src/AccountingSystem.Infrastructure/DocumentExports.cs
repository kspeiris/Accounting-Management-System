using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<Report> DocumentPdf(int companyId, int id, CancellationToken ct)
    {
        var company = await Company(companyId, ct);
        var doc = await Document(companyId, id, ct);
        Check(doc.JournalId.HasValue, "Post the document before exporting it.");
        var contact = doc.ContactId is int contactId ? await Record<Contact>(companyId, contactId, ct) : null;
        List<object?[]> rows = [
            ["Company", company.RegistrationNumber, null, null, null, null],
            [contact?.Name ?? "", null, null, null, null, null],
            ["Document date", doc.Date, null, null, null, null],
            ["Due date", doc.DueDate, null, null, null, null],
            ["Status", doc.Status.ToString(), null, null, null, null]
        ];
        rows.AddRange(doc.Lines.Select(line => new object?[] { line.Description, null, line.Quantity, line.UnitPrice, line.Net, line.Tax }));
        rows.Add(["Subtotal", null, null, null, doc.Net, doc.Tax]);
        rows.Add(["Total " + company.Currency, null, null, null, doc.Total, null]);
        if (doc.Type != DocumentType.Expense && doc.Status == DocumentStatus.Posted)
        {
            rows.Add(["Allocated payments", null, null, null, doc.Paid, null]);
            rows.Add(["Adjustments", null, null, null, doc.Credited, null]);
            rows.Add(["Outstanding", null, null, null, doc.Total - doc.Paid - doc.Credited, null]);
        }
        return new($"{company.Name} · {doc.Number}", [new("Description"), new("Details"), new("Qty", "number"),
            new("Unit price", "money"), new("Amount", "money"), new("Tax", "money")], rows);
    }

    public async Task<Report> PaymentPdf(int companyId, int id, CancellationToken ct)
    {
        var company = await Company(companyId, ct);
        var payment = await Scope<Payment>(companyId).AsNoTracking().Include(row => row.Allocations)
            .SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw Missing("Payment");
        var contact = await Record<Contact>(companyId, payment.ContactId, ct);
        var docs = payment.Allocations.Select(row => row.DocumentId).ToArray();
        var numbers = await Scope<Document>(companyId).Where(row => docs.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Number, ct);
        List<object?[]> rows = [["Contact", contact.Name, null], ["Date", payment.Date, null], ["Method", payment.Method, null],
            ["Reference", payment.Reference, null], ["Status", payment.ReversedDate.HasValue ? "Reversed" : "Posted", null]];
        rows.AddRange(payment.Allocations.Select(allocation => new object?[] { "Allocation", numbers[allocation.DocumentId], allocation.Amount }));
        rows.Add(["Total " + company.Currency, null, payment.Total]);
        return new($"{company.Name} · {payment.Number}", [new("Description"), new("Details"), new("Amount", "money")], rows);
    }

    public async Task<Report> NotePdf(int companyId, int id, CancellationToken ct)
    {
        var company = await Company(companyId, ct);
        var note = await Scope<SourceNote>(companyId).AsNoTracking().Include(row => row.Lines)
            .SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw Missing("Credit or debit note");
        var doc = await Document(companyId, note.DocumentId, ct);
        var contact = await Record<Contact>(companyId, doc.ContactId!.Value, ct);
        List<object?[]> rows = [["Original document", doc.Number, null, null, null], ["Contact", contact.Name, null, null, null],
            ["Date", note.Date, null, null, null], ["Reason", note.Reason, null, null, null],
            ["Status", note.ReversedDate.HasValue ? "Reversed" : "Posted", null, null, null]];
        var description = doc.Lines.ToDictionary(row => row.Id, row => row.Description);
        rows.AddRange(note.Lines.Select(row => new object?[] { description[row.DocumentLineId], null, row.Net, row.Tax, row.Net + row.Tax }));
        rows.Add(["Total " + company.Currency, null, null, null, note.Amount]);
        return new($"{company.Name} · {note.Number}", [new("Description"), new("Details"), new("Net", "money"), new("Tax", "money"), new("Total", "money")], rows);
    }
}
