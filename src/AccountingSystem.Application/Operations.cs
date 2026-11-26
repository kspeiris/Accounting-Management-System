using AccountingSystem.Domain;

namespace AccountingSystem.Application;

public sealed record BankImport(int CashAccountId, IReadOnlyList<BankRow> Rows);
public sealed record BankRow(DateOnly Date, string Reference, string Description, decimal Amount);
public sealed record BankMatch(int? JournalLineId);
public sealed record ReconciliationInput(int CashAccountId, DateOnly Date, decimal StatementBalance);
public sealed record CashEntry(int Id, int JournalId, DateOnly Date, string Number, string Memo, long Amount);
public sealed record AssetInput(string Name, string? Category, DateOnly Acquired, decimal Cost, decimal Residual,
    int UsefulMonths, DepreciationMethod Method, decimal AnnualRate, int BranchId, int OffsetAccountId);
public sealed record DepreciationInput(DateOnly Date);
public sealed record AssetDisposal(DateOnly Date, decimal Proceeds, int? CashAccountId, int GainAccountId, int LossAccountId);
public sealed record AttachmentInfo(int Id, string Name, string ContentType, int Size, DateTime CreatedAt);
public sealed record NewBudget(int AccountId, DateOnly Month, decimal Amount);
public sealed record NewRecurringExpense(DateOnly NextDate, int IntervalMonths, string Name, int BranchId,
    int CashAccountId, int ExpenseAccountId, int? SupplierId, decimal Amount, int? TaxCodeId);
public sealed record ProcessRecurring(DateOnly Through);
public sealed record NewSourceNote(DateOnly Date, string Reason, string? Reference, string Key, IReadOnlyList<NoteLineInput> Lines);
public sealed record NoteLineInput(int DocumentLineId, decimal Net);
