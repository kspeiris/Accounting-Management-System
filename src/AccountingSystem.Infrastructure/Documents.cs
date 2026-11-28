using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<Contact> SaveContact(int company, int? id, NewContact input, CancellationToken ct)
    {
        await Company(company, ct);
        Check(Enum.IsDefined(input.Type) && input.PaymentTerms is >= 0 and <= 3650 && input.CreditLimit >= 0,
            "Enter valid contact terms.");
        var row = id is int key ? await Record<Contact>(company, key, ct) : new Contact { CompanyId = company, Type = input.Type };
        Check(row.Type == input.Type, "A contact’s type cannot change.");
        var before = id is null ? null : db.Entry(row).CurrentValues.ToObject();
        row.Name = Clean(input.Name, "Contact name");
        row.Email = Optional(input.Email);
        row.Phone = Optional(input.Phone);
        row.Address = Optional(input.Address, 1000);
        row.TaxNumber = Optional(input.TaxNumber);
        row.PaymentTerms = input.PaymentTerms;
        row.CreditLimit = Amount.Store(input.CreditLimit);
        row.Active = input.Active;
        if (id is null) return await Create(row, ct);
        Audit(company, "Updated", nameof(Contact), row.Id, row, before);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<TaxCode> AddTaxCode(int company, NewTaxCode input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var code = Clean(input.Code, "Tax code", 30).ToUpperInvariant();
        var from = ValidDate(input.EffectiveFrom);
        var to = input.EffectiveTo;
        Check((to is null || ValidDate(to.Value) >= from) && input.Rate is >= 0 and <= 100 && Enum.IsDefined(input.Kind),
            "Enter valid tax dates and a rate from 0 to 100 percent.");
        var inputAccount = await Record<Account>(company, input.InputAccountId, ct);
        var outputAccount = await Record<Account>(company, input.OutputAccountId, ct);
        Check(inputAccount is { Active: true, Role: AccountRole.Tax, Type: AccountType.Asset } &&
              outputAccount is { Active: true, Role: AccountRole.Tax, Type: AccountType.Liability },
              "Select an active recoverable input tax asset and output tax liability.");
        Check(!await Scope<TaxCode>(company).AnyAsync(row => row.Code == code &&
            (row.EffectiveTo == null || row.EffectiveTo >= from) && (to == null || row.EffectiveFrom <= to), ct),
            "Effective dates overlap another version of this tax code.");
        var tax = new TaxCode
        {
            CompanyId = company, Code = code, Name = Clean(input.Name, "Tax name"), Rate = input.Rate, Kind = input.Kind,
            EffectiveFrom = from, EffectiveTo = to, InputAccountId = inputAccount.Id, OutputAccountId = outputAccount.Id
        };
        db.TaxCodes.Add(tax);
        await db.SaveChangesAsync(ct);
        Audit(company, "Created", nameof(TaxCode), tax.Id, tax);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return tax;
    }

    public async Task<TaxCode> EndTaxCode(int company, int id, DateOnly end, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var tax = await Record<TaxCode>(company, id, ct);
        Check(ValidDate(end) >= tax.EffectiveFrom && (tax.EffectiveTo is null || end <= tax.EffectiveTo),
            "Choose an end date inside the original effective range.");
        Check(!await (from line in db.DocumentLines
                     join doc in Scope<Document>(company) on line.DocumentId equals doc.Id
                     where line.TaxCodeId == id && doc.JournalId != null && doc.Date > end select line.Id).AnyAsync(ct),
            "This rate has already been posted after the proposed end date.");
        var before = tax.EffectiveTo;
        tax.EffectiveTo = end;
        Audit(company, "Ended", nameof(TaxCode), id, new { tax.EffectiveTo }, new { EffectiveTo = before });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return tax;
    }

    public async Task<List<Document>> Documents(int company, DocumentType? type, int page, CancellationToken ct)
    {
        await Company(company, ct);
        var query = Scope<Document>(company).AsNoTracking();
        if (type is DocumentType kind) query = query.Where(row => row.Type == kind);
        return await query.Include(row => row.Lines).OrderByDescending(row => row.Date).ThenByDescending(row => row.Id)
            .Skip((Math.Clamp(page, 1, 100_000) - 1) * 50).Take(50).ToListAsync(ct);
    }

    public async Task<Document> Document(int company, int id, CancellationToken ct) =>
        await Scope<Document>(company).Include(row => row.Lines).SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw Missing("Document");

    public async Task<Document> SaveDocument(int company, int? id, DocumentInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var doc = await SaveDocumentCore(company, id, input, ct);
        await tx.CommitAsync(ct);
        return doc;
    }

    private async Task<Document> SaveDocumentCore(int company, int? id, DocumentInput input, CancellationToken ct)
    {
        await Company(company, ct);
        var date = ValidDate(input.Date);
        var due = ValidDate(input.DueDate);
        Check(due >= date && Enum.IsDefined(input.Type) && Enum.IsDefined(input.CashFlow),
            "Choose a valid document type, cash flow classification, and due date.");
        await Record<Branch>(company, input.BranchId, ct);
        var sales = input.Type == DocumentType.Invoice;
        var expense = input.Type == DocumentType.Expense;
        Check(input.ContactId.HasValue || expense, "Select a customer or supplier.");
        if (input.ContactId is int contactId)
        {
            var contact = await Record<Contact>(company, contactId, ct);
            Check(contact.Active && contact.Type == (sales ? ContactType.Customer : ContactType.Supplier),
                "Select an active contact of the correct type.");
        }
        Check(expense == input.CashAccountId.HasValue, "A paid expense requires a cash or bank account.");
        if (input.CashAccountId is int cash) await CashAccount(company, cash, ct);
        Check(input.Lines is { Count: >= 1 and <= 250 } && input.Lines.All(line => line is not null),
            "Add between 1 and 250 valid document lines.");

        var prefix = input.Type switch { DocumentType.Invoice => "INV", DocumentType.Bill => "BILL", _ => "EXP" };
        var doc = id is int key ? await Document(company, key, ct) : new Document
        { CompanyId = company, Type = input.Type, Number = await Next<Document>(company, prefix, ct) };
        Check(doc.Status == DocumentStatus.Draft && doc.Type == input.Type, "Only drafts of the same type can be edited.");
        var before = id is null ? null : new { doc.Date, doc.DueDate, doc.Total, Lines = doc.Lines.ToList() };
        doc.Date = date;
        doc.DueDate = due;
        doc.CashFlow = input.CashFlow;
        doc.BranchId = input.BranchId;
        doc.ContactId = input.ContactId;
        doc.CashAccountId = input.CashAccountId;
        doc.Reference = Optional(input.Reference);
        doc.Notes = Optional(input.Notes, 5000);
        var lines = new List<DocumentLine>();
        foreach (var line in input.Lines)
        {
            Check(line.Quantity is > 0 and <= 1_000_000 && line.UnitPrice >= 0 && line.Discount is >= 0 and <= 100,
                "Enter positive quantities, nonnegative prices and discounts from 0 to 100 percent.");
            var account = await Record<Account>(company, line.AccountId, ct);
            Product? product = line.ProductId is int productId ? await Record<Product>(company, productId, ct) : null;
            var trackedPurchase = product?.Tracked == true && input.Type == DocumentType.Bill;
            Check(account.Active && (sales
                ? account.Type == AccountType.Revenue
                : trackedPurchase ? account.Role == AccountRole.Inventory
                : account.Type is AccountType.Expense or AccountType.Asset && account.Role is AccountRole.General or AccountRole.CostOfSales),
                "Select a revenue account for sales, an inventory account for stock purchases, or an expense or asset account for other purchases.");
            Check(!expense || product?.Tracked != true, "Record tracked inventory purchases as supplier bills.");
            TaxCode? tax = line.TaxCodeId is int taxId ? await Record<TaxCode>(company, taxId, ct) : null;
            Check(tax is null || tax.EffectiveFrom <= date && (tax.EffectiveTo is null || tax.EffectiveTo >= date),
                "The tax code is not effective on the document date.");
            Check(tax is null || tax.Kind is TaxKind.Vat or TaxKind.Other,
                "Use a VAT or other invoice tax code. Record separate tax accruals in journals.");
            var unit = Amount.Store(line.UnitPrice);
            var extended = Amount.Read(unit) * line.Quantity * (1 - line.Discount / 100m);
            var rate = (tax?.Rate ?? 0) / 100m;
            var gross = Amount.Store(extended);
            var net = line.TaxInclusive ? Amount.Store(extended / (1 + rate)) : gross;
            var taxAmount = line.TaxInclusive ? gross - net : Amount.Store(Amount.Read(net) * rate);
            lines.Add(new DocumentLine
            {
                Description = Clean(line.Description, "Line description", 1000), AccountId = account.Id,
                ProductId = product?.Id, TaxCodeId = tax?.Id, Quantity = line.Quantity, UnitPrice = unit,
                Discount = line.Discount, TaxInclusive = line.TaxInclusive, Net = net, Tax = taxAmount
            });
        }
        doc.Net = lines.Sum(row => row.Net);
        doc.Tax = lines.Sum(row => row.Tax);
        doc.Total = checked(doc.Net + doc.Tax);
        Check(doc.Total > 0, "The document total must be positive.");
        if (id is null) db.Documents.Add(doc);
        else db.DocumentLines.RemoveRange(doc.Lines);
        doc.Lines = lines;
        await db.SaveChangesAsync(ct);
        Audit(company, id is null ? "Created" : "Updated", nameof(Document), doc.Id, doc, before);
        await db.SaveChangesAsync(ct);
        return doc;
    }

    public async Task<Document> ApproveDocument(int company, int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var doc = await Document(company, id, ct);
        if (doc.Status == DocumentStatus.Approved) return doc;
        Check(doc.Status == DocumentStatus.Draft, "Only drafts can be approved.");
        doc.Status = DocumentStatus.Approved;
        Audit(company, "Approved", nameof(Document), id, new { doc.Status }, new { Status = DocumentStatus.Draft });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return doc;
    }

    public async Task<Document> PostDocument(int company, int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var doc = await Document(company, id, ct);
        if (doc.Status == DocumentStatus.Posted) return doc;
        Check(doc.Status is DocumentStatus.Draft or DocumentStatus.Approved, "This document cannot be posted.");
        var sale = doc.Type == DocumentType.Invoice;
        var cashExpense = doc.Type == DocumentType.Expense;
        var offset = cashExpense
            ? await CashAccount(company, doc.CashAccountId!.Value, ct)
            : await Control(company, sale ? AccountRole.Receivable : AccountRole.Payable, ct);
        if (doc.ContactId is int contactId)
        {
            var contact = await Record<Contact>(company, contactId, ct);
            Check(contact.Active, "This contact is inactive.");
            if (sale && contact.CreditLimit > 0)
            {
                var outstanding = await Scope<Document>(company).Where(row => row.ContactId == contactId &&
                    row.Type == DocumentType.Invoice && row.Status == DocumentStatus.Posted).SumAsync(row => row.Total - row.Paid - row.Credited, ct);
                Check(outstanding + doc.Total <= contact.CreditLimit, "Posting would exceed the customer’s credit limit.");
            }
        }

        var postings = new List<JournalLine>();
        var stock = new List<StockMovement>();
        var sign = sale ? -1 : 1;
        var companySettings = await Company(company, ct);
        var stockAccount = await Control(company, AccountRole.Inventory, ct);
        var costAccount = await Control(company, AccountRole.CostOfSales, ct);
        AddSigned(postings, offset.Id, -sign * doc.Total);
        foreach (var line in doc.Lines)
        {
            var account = await Record<Account>(company, line.AccountId, ct);
            Check(account.Active, "A document account is inactive.");
            AddSigned(postings, account.Id, sign * line.Net);
            if (line.TaxCodeId is int taxId)
            {
                var tax = await Record<TaxCode>(company, taxId, ct);
                Check(tax.EffectiveFrom <= doc.Date && (tax.EffectiveTo is null || tax.EffectiveTo >= doc.Date),
                    "A tax code is no longer effective on the document date.");
                AddSigned(postings, sale ? tax.OutputAccountId : tax.InputAccountId, sign * line.Tax);
            }
            if (line.ProductId is not int productId) continue;
            var product = await Record<Product>(company, productId, ct);
            if (!product.Tracked) continue;
            Check(sale || account.Id == stockAccount.Id, "Use the company inventory control account for tracked purchases.");
            var movement = await MoveStock(companySettings, product, doc.Date, sale ? StockKind.Issue : StockKind.Receipt,
                line.Quantity, line.Net, ct);
            stock.Add(movement);
            if (sale)
            {
                AddSigned(postings, costAccount.Id, movement.Cost);
                AddSigned(postings, stockAccount.Id, -movement.Cost);
            }
        }
        var journal = await Post(company, doc.Date, doc.BranchId, $"{doc.Type} {doc.Number}", doc.Reference,
            doc.Type.ToString(), doc.Id, postings, ct, cashFlow: doc.CashFlow);
        foreach (var movement in stock) movement.JournalId = journal.Id;
        db.StockMovements.AddRange(stock);
        doc.Status = DocumentStatus.Posted;
        doc.JournalId = journal.Id;
        Audit(company, "Posted", nameof(Document), doc.Id, new { doc.Status, doc.JournalId });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return doc;
    }

    public async Task<Document> VoidDocument(int company, int id, ReverseInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var doc = await Document(company, id, ct);
        if (doc.Status == DocumentStatus.Void) return doc;
        var date = ValidDate(input.Date);
        var reason = Clean(input.Memo, "Void reason", 1000);
        var status = doc.Status;
        if (doc.Status == DocumentStatus.Posted)
        {
            Check(doc.Paid == 0 && doc.Credited == 0, "Reverse allocated payments and notes before voiding this document.");
            await CheckLastSettlement(company, doc.Id, input.Date, ct);
            var original = await Journal(company, doc.JournalId!.Value, ct);
            var reversal = await Reverse(original, input, null, ct);
            await ReverseStock(company, original.Id, reversal, ct);
        }
        doc.Status = DocumentStatus.Void;
        doc.VoidDate = date;
        Audit(company, "Voided", nameof(Document), id, new { doc.Status, doc.VoidDate, Reason = reason }, new { Status = status });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return doc;
    }

    private async Task<Account> CashAccount(int company, int accountId, CancellationToken ct)
    {
        var account = await Record<Account>(company, accountId, ct);
        Check(account is { Active: true, Role: AccountRole.Cash }, "Select an active cash or bank account.");
        return account;
    }
}
