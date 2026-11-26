namespace AccountingSystem.Domain;

public enum DepreciationMethod { StraightLine, ReducingBalance }

public sealed class StatementLine : CompanyRecord
{
    public int CashAccountId { get; set; }
    public DateOnly Date { get; set; }
    public string Reference { get; set; } = "";
    public string Description { get; set; } = "";
    public long Amount { get; set; }
    public int? JournalLineId { get; set; }
    public int? ReconciliationId { get; set; }
}

public sealed class Reconciliation : CompanyRecord
{
    public int CashAccountId { get; set; }
    public DateOnly Date { get; set; }
    public long StatementBalance { get; set; }
    public long BookBalance { get; set; }
    public long Outstanding { get; set; }
    public int MatchedCount { get; set; }
}

public sealed class FixedAsset : CompanyRecord
{
    public string Name { get; set; } = "";
    public string? Category { get; set; }
    public DateOnly Acquired { get; set; }
    public long Cost { get; set; }
    public long Residual { get; set; }
    public int UsefulMonths { get; set; }
    public DepreciationMethod Method { get; set; }
    public decimal AnnualRate { get; set; }
    public int BranchId { get; set; }
    public int AcquisitionJournalId { get; set; }
    public long Accumulated { get; set; }
    public DateOnly? Disposed { get; set; }
    public int? DisposalJournalId { get; set; }
}

public sealed class DepreciationEntry : CompanyRecord
{
    public int FixedAssetId { get; set; }
    public int JournalId { get; set; }
    public DateOnly Date { get; set; }
    public long Amount { get; set; }
}

public sealed class Attachment : CompanyRecord
{
    public string OwnerType { get; set; } = "";
    public int OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}

public sealed class Budget : CompanyRecord
{
    public int AccountId { get; set; }
    public DateOnly Month { get; set; }
    public long Amount { get; set; }
}

public sealed class RecurringExpense : CompanyRecord
{
    public DateOnly NextDate { get; set; }
    public int IntervalMonths { get; set; }
    public string Name { get; set; } = "";
    public string Template { get; set; } = "";
    public bool Active { get; set; } = true;
}
