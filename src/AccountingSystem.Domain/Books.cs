namespace AccountingSystem.Domain;

public enum AccountType { Asset, Liability, Equity, Revenue, Expense }
public enum AccountRole { General, Cash, Receivable, Payable, Inventory, CostOfSales, Tax, RetainedEarnings, FixedAsset, AccumulatedDepreciation, DepreciationExpense }
public enum ContactType { Customer, Supplier }
public enum JournalStatus { Draft, Approved, Posted, Void }
public enum DocumentType { Invoice, Bill, Expense }
public enum DocumentStatus { Draft, Approved, Posted, Void }
public enum TaxKind { Vat, Sscl, Withholding, IncomeTax, Other }
public enum InventoryMethod { WeightedAverage, Fifo }
public enum StockKind { Receipt, Issue }
public enum CashFlowClass { Operating, Investing, Financing }

public sealed class BusinessRuleException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

public static class Amount
{
    public static long Store(decimal value)
    {
        if (value is < -1_000_000_000_000m or > 1_000_000_000_000m)
            throw new BusinessRuleException("Amount is outside the supported range.");
        return (long)decimal.Round(value * 100m, 0, MidpointRounding.AwayFromZero);
    }

    public static decimal Read(long value) => value / 100m;
}

public sealed class Company
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Currency { get; set; } = "LKR";
    public string? RegistrationNumber { get; set; }
    public string? TaxNumber { get; set; }
    public string? Address { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public InventoryMethod InventoryMethod { get; set; }
    public DateTime CreatedAt { get; set; }
}

public abstract class CompanyRecord
{
    public int Id { get; set; }
    public int CompanyId { get; set; }
}

public sealed class Branch : CompanyRecord
{
    public string Name { get; set; } = "";
}

public sealed class FinancialYear : CompanyRecord
{
    public string Name { get; set; } = "";
    public DateOnly Start { get; set; }
    public DateOnly End { get; set; }
    public bool Closed { get; set; }
    public int? ClosingJournalId { get; set; }
}

public sealed class Period : CompanyRecord
{
    public int FinancialYearId { get; set; }
    public DateOnly Start { get; set; }
    public DateOnly End { get; set; }
    public bool Locked { get; set; }
}

public sealed class Account : CompanyRecord
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    public AccountRole Role { get; set; }
    public int? ParentId { get; set; }
    public string? Description { get; set; }
    public bool NonCurrent { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class Journal : CompanyRecord
{
    public string Number { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Memo { get; set; } = "";
    public string? Reference { get; set; }
    public int BranchId { get; set; }
    public JournalStatus Status { get; set; }
    public CashFlowClass CashFlow { get; set; }
    public string Source { get; set; } = "Manual";
    public int? SourceId { get; set; }
    public int? ReversesId { get; set; }
    public DateTime? PostedAt { get; set; }
    public List<JournalLine> Lines { get; set; } = [];
}

public sealed class JournalLine
{
    public int Id { get; set; }
    public int JournalId { get; set; }
    public int AccountId { get; set; }
    public string? Memo { get; set; }
    public long Debit { get; set; }
    public long Credit { get; set; }
}

public sealed class Contact : CompanyRecord
{
    public ContactType Type { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? TaxNumber { get; set; }
    public int PaymentTerms { get; set; }
    public long CreditLimit { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class TaxCode : CompanyRecord
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public TaxKind Kind { get; set; }
    public decimal Rate { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public int InputAccountId { get; set; }
    public int OutputAccountId { get; set; }
}

public sealed class Product : CompanyRecord
{
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Category { get; set; }
    public string? Barcode { get; set; }
    public string Unit { get; set; } = "unit";
    public bool Tracked { get; set; }
    public long SellPrice { get; set; }
    public long BuyPrice { get; set; }
    public decimal OnHand { get; set; }
    public long StockValue { get; set; }
}

public sealed class StockMovement : CompanyRecord
{
    public int ProductId { get; set; }
    public int JournalId { get; set; }
    public DateOnly Date { get; set; }
    public StockKind Kind { get; set; }
    public decimal Quantity { get; set; }
    public long Cost { get; set; }
    public decimal RemainingQuantity { get; set; }
    public long RemainingCost { get; set; }
}

public sealed class Document : CompanyRecord
{
    public DocumentType Type { get; set; }
    public DocumentStatus Status { get; set; }
    public CashFlowClass CashFlow { get; set; }
    public string Number { get; set; } = "";
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public DateOnly? VoidDate { get; set; }
    public int BranchId { get; set; }
    public int? ContactId { get; set; }
    public int? CashAccountId { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public long Net { get; set; }
    public long Tax { get; set; }
    public long Total { get; set; }
    public long Paid { get; set; }
    public long Credited { get; set; }
    public int? JournalId { get; set; }
    public List<DocumentLine> Lines { get; set; } = [];
}

public sealed class DocumentLine
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public string Description { get; set; } = "";
    public int AccountId { get; set; }
    public int? ProductId { get; set; }
    public int? TaxCodeId { get; set; }
    public decimal Quantity { get; set; }
    public long UnitPrice { get; set; }
    public decimal Discount { get; set; }
    public bool TaxInclusive { get; set; }
    public long Net { get; set; }
    public long Tax { get; set; }
}

public sealed class Payment : CompanyRecord
{
    public string Number { get; set; } = "";
    public string Key { get; set; } = "";
    public DateOnly Date { get; set; }
    public int ContactId { get; set; }
    public int CashAccountId { get; set; }
    public int JournalId { get; set; }
    public string Method { get; set; } = "";
    public string? Reference { get; set; }
    public long Total { get; set; }
    public DateOnly? ReversedDate { get; set; }
    public List<Allocation> Allocations { get; set; } = [];
}

public sealed class Allocation
{
    public int Id { get; set; }
    public int PaymentId { get; set; }
    public int DocumentId { get; set; }
    public long Amount { get; set; }
}

public sealed class AuditEvent : CompanyRecord
{
    public DateTime Timestamp { get; set; }
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public int? EntityId { get; set; }
    public string? Before { get; set; }
    public string? After { get; set; }
}

