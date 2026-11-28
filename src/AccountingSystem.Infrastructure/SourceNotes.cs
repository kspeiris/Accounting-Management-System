using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<List<SourceNote>> Notes(int company, int? document, DocumentType? type, CancellationToken ct)
    {
        await Company(company, ct);
        var notes = Scope<SourceNote>(company).AsNoTracking();
        if (document is int id)
        {
            await Record<Document>(company, id, ct);
            notes = notes.Where(row => row.DocumentId == id);
        }
        if (type is DocumentType selection)
            notes = notes.Where(row => Scope<Document>(company).Any(doc => doc.Id == row.DocumentId && doc.Type == selection));
        return await notes.Include(row => row.Lines).OrderByDescending(row => row.Date).ThenByDescending(row => row.Id).ToListAsync(ct);
    }

    public async Task<SourceNote> PostNote(int company, int documentId, NewSourceNote input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var key = Clean(input.Key, "Note request key", 100);
        var reason = Clean(input.Reason, "Reason", 1000);
        var reference = Optional(input.Reference);
        var date = ValidDate(input.Date);
        Check(input.Lines is { Count: >= 1 and <= 250 } && input.Lines.All(row => row is not null) &&
            input.Lines.Select(row => row.DocumentLineId).Distinct().Count() == input.Lines.Count,
            "Select each original document line at most once.");
        var amounts = input.Lines.ToDictionary(row => row.DocumentLineId, row => Amount.Store(row.Net));
        Check(amounts.Values.All(amount => amount > 0), "Enter a positive net adjustment for each selected line.");
        var previous = await Scope<SourceNote>(company).Include(row => row.Lines).SingleOrDefaultAsync(row => row.Key == key, ct);
        if (previous is not null)
        {
            Check(previous.DocumentId == documentId && previous.Date == date && previous.Reason == reason && previous.Reference == reference &&
                previous.Lines.Count == amounts.Count && previous.Lines.All(row => amounts.GetValueOrDefault(row.DocumentLineId) == row.Net),
                "This note request key is already in use.");
            return previous;
        }
        var doc = await Document(company, documentId, ct);
        Check(doc.Status == DocumentStatus.Posted && doc.Type is DocumentType.Invoice or DocumentType.Bill && date >= doc.Date,
            "Choose a posted invoice or bill and a note date on or after the posting.");
        await CheckLastSettlement(company, doc.Id, date, ct);
        var existing = await (from row in Scope<SourceNote>(company)
                              join line in db.Set<SourceNoteLine>() on row.Id equals line.SourceNoteId
                              where row.DocumentId == doc.Id && row.ReversedDate == null
                              group line by line.DocumentLineId into groupLines
                              select new { Id = groupLines.Key, Net = groupLines.Sum(row => row.Net), Tax = groupLines.Sum(row => row.Tax) })
            .ToDictionaryAsync(row => row.Id, ct);
        var sale = doc.Type == DocumentType.Invoice;
        var control = await Control(company, sale ? AccountRole.Receivable : AccountRole.Payable, ct);
        var sign = sale ? 1 : -1;
        var lines = new List<SourceNoteLine>();
        var postings = new List<JournalLine>();
        foreach (var (lineId, amount) in amounts)
        {
            var original = doc.Lines.SingleOrDefault(row => row.Id == lineId) ?? throw Missing("Document line");
            if (!sale && original.ProductId is int productId)
                Check(!(await Record<Product>(company, productId, ct)).Tracked,
                    "Use a purchase return for tracked stock. A price note would change the inventory control account without changing the stock layers.");
            var earlier = existing.GetValueOrDefault(lineId);
            var cumulative = amount + (earlier?.Net ?? 0);
            Check(cumulative <= original.Net, "A line adjustment exceeds the original net amount.");
            var tax = Prorate(original.Tax, cumulative, original.Net) - (earlier?.Tax ?? 0);
            Check(tax >= 0, "Reverse newer notes first to preserve the original tax rounding.");
            lines.Add(new SourceNoteLine { DocumentLineId = lineId, Net = amount, Tax = tax });
            AddSigned(postings, original.AccountId, sign * amount);
            if (original.TaxCodeId is int taxId)
            {
                var code = await Record<TaxCode>(company, taxId, ct);
                AddSigned(postings, sale ? code.OutputAccountId : code.InputAccountId, sign * tax);
            }
        }
        var gross = lines.Sum(row => row.Net + row.Tax);
        Check(gross <= doc.Total - doc.Paid - doc.Credited, "The note exceeds the document’s outstanding amount.");
        var source = sale ? "Credit note" : "Debit note";
        var number = await Next<SourceNote>(company, sale ? "CN" : "DN", ct);
        AddSigned(postings, control.Id, -sign * gross);
        var ledger = await Post(company, date, doc.BranchId, $"{source} {number} · {reason}", reference ?? doc.Number,
            source, null, postings, ct, cashFlow: doc.CashFlow);
        var note = new SourceNote { CompanyId = company, DocumentId = documentId, Date = date, Number = number, JournalId = ledger.Id,
            Reason = reason, Reference = reference, Key = key, Amount = gross, Lines = lines };
        db.Add(note);
        doc.Credited += gross;
        await db.SaveChangesAsync(ct);
        Audit(company, "Posted", nameof(SourceNote), note.Id, note);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return note;
    }

    public async Task<SourceNote> ReverseNote(int company, int id, ReverseInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var note = await Scope<SourceNote>(company).Include(row => row.Lines).SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw Missing("Credit or debit note");
        if (note.ReversedDate.HasValue) return note;
        var doc = await Record<Document>(company, note.DocumentId, ct);
        await CheckLastSettlement(company, doc.Id, input.Date, ct);
        Check(!await Scope<SourceNote>(company).AnyAsync(row => row.DocumentId == doc.Id && row.Id > id && row.ReversedDate == null, ct),
            "Reverse newer notes on this document first.");
        await Reverse(await Journal(company, note.JournalId, ct), input, null, ct);
        doc.Credited -= note.Amount;
        note.ReversedDate = input.Date;
        Audit(company, "Reversed", nameof(SourceNote), id, new { note.ReversedDate });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return note;
    }

    private async Task CheckLastSettlement(int company, int document, DateOnly date, CancellationToken ct)
    {
        Check(!await (from prior in Scope<Payment>(company)
                      join existing in db.Allocations on prior.Id equals existing.PaymentId
                      where existing.DocumentId == document && (prior.Date > date || prior.ReversedDate > date)
                      select existing.Id).AnyAsync(ct) &&
              !await Scope<SourceNote>(company).AnyAsync(row => row.DocumentId == document && (row.Date > date || row.ReversedDate > date), ct),
              "Use a date on or after this document’s previous payments, notes, and reversals.");
    }
}
