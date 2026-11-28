using AccountingSystem.Domain;

namespace AccountingSystem.Application;

public sealed record NewCompany(string Name, string? Currency, DateOnly YearStart, DateOnly YearEnd,
    string? RegistrationNumber = null, string? TaxNumber = null, string? Address = null,
    string? Email = null, string? Phone = null, InventoryMethod InventoryMethod = InventoryMethod.WeightedAverage);
public sealed record CompanySettings(string Name, string? RegistrationNumber, string? TaxNumber,
    string? Address, string? Email, string? Phone);
public sealed record NewBranch(string Name);
public sealed record NewYear(string Name, DateOnly Start, DateOnly End);
public sealed record LockPeriod(bool Locked);
public sealed record NewAccount(string Code, string Name, AccountType Type, AccountRole Role = AccountRole.General,
    int? ParentId = null, string? Description = null, bool Active = true, bool NonCurrent = false);
public sealed record JournalInput(DateOnly Date, string Memo, string? Reference, int BranchId,
    IReadOnlyList<JournalLineInput> Lines, CashFlowClass CashFlow = CashFlowClass.Operating);
public sealed record JournalLineInput(int AccountId, decimal Debit, decimal Credit, string? Memo = null);
public sealed record ReverseInput(DateOnly Date, string Memo);
public sealed record NewContact(ContactType Type, string Name, string? Email, string? Phone, string? Address,
    string? TaxNumber, int PaymentTerms = 30, decimal CreditLimit = 0, bool Active = true);
public sealed record NewTaxCode(string Code, string Name, TaxKind Kind, decimal Rate, DateOnly EffectiveFrom,
    DateOnly? EffectiveTo, int InputAccountId, int OutputAccountId);
public sealed record EndTaxCodeInput(DateOnly End);
public sealed record NewProduct(string Sku, string Name, string? Category, string? Barcode, string Unit,
    bool Tracked, decimal SellPrice, decimal BuyPrice);
public sealed record DocumentInput(DocumentType Type, DateOnly Date, DateOnly DueDate, int BranchId, int? ContactId,
    int? CashAccountId, string? Reference, string? Notes, IReadOnlyList<DocumentLineInput> Lines, CashFlowClass CashFlow = CashFlowClass.Operating);
public sealed record DocumentLineInput(string Description, int AccountId, int? ProductId, int? TaxCodeId,
    decimal Quantity, decimal UnitPrice, decimal Discount, bool TaxInclusive);
public sealed record PaymentInput(DateOnly Date, int ContactId, int CashAccountId, string Method, string? Reference,
    string Key, IReadOnlyList<AllocationInput> Allocations, CashFlowClass CashFlow = CashFlowClass.Operating);
public sealed record AllocationInput(int DocumentId, decimal Amount);
public sealed record StockInput(DateOnly Date, int ProductId, int BranchId, StockKind Kind, decimal Quantity,
    decimal UnitCost, int OffsetAccountId, string Memo);

