using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed class BooksDb(DbContextOptions<BooksDb> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<FinancialYear> Years => Set<FinancialYear>();
    public DbSet<Period> Periods => Set<Period>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Journal> Journals => Set<Journal>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<TaxCode> TaxCodes => Set<TaxCode>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentLine> DocumentLines => Set<DocumentLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Allocation> Allocations => Set<Allocation>();
    public DbSet<AuditEvent> Audit => Set<AuditEvent>();
    public DbSet<StatementLine> StatementLines => Set<StatementLine>();
    public DbSet<Reconciliation> Reconciliations => Set<Reconciliation>();
    public DbSet<FixedAsset> FixedAssets => Set<FixedAsset>();
    public DbSet<DepreciationEntry> Depreciation => Set<DepreciationEntry>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<RecurringExpense> RecurringExpenses => Set<RecurringExpense>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        CompanyScope<Branch>(model);
        CompanyScope<FinancialYear>(model);
        CompanyScope<Period>(model);
        CompanyScope<Account>(model);
        CompanyScope<Journal>(model);
        CompanyScope<Contact>(model);
        CompanyScope<TaxCode>(model);
        CompanyScope<Product>(model);
        CompanyScope<StockMovement>(model);
        CompanyScope<Document>(model);
        CompanyScope<Payment>(model);
        CompanyScope<AuditEvent>(model);
        model.Entity<Company>().HasIndex(row => row.Name).IsUnique();
        model.Entity<Branch>().HasIndex(row => new { row.CompanyId, row.Name }).IsUnique();
        model.Entity<Period>().HasIndex(row => new { row.CompanyId, row.Start }).IsUnique();
        model.Entity<Period>().HasOne<FinancialYear>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.FinancialYearId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Account>().HasIndex(row => new { row.CompanyId, row.Code }).IsUnique();
        model.Entity<Account>().HasOne<Account>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.ParentId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Journal>().HasIndex(row => new { row.CompanyId, row.Number }).IsUnique();
        model.Entity<Journal>().HasIndex(row => new { row.CompanyId, row.Source, row.SourceId }).IsUnique();
        model.Entity<Journal>().HasIndex(row => row.ReversesId).IsUnique();
        model.Entity<Journal>().HasIndex(row => new { row.CompanyId, row.Status, row.Date });
        model.Entity<Journal>().HasOne<Branch>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.BranchId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Journal>().HasOne<Journal>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.ReversesId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Journal>().HasMany(row => row.Lines).WithOne().HasForeignKey(row => row.JournalId);
        model.Entity<JournalLine>().HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<JournalLine>().ToTable(table => table.HasCheckConstraint("CK_JournalLine_OneSide",
            "(Debit > 0 AND Credit = 0) OR (Credit > 0 AND Debit = 0)"));
        model.Entity<Contact>().HasIndex(row => new { row.CompanyId, row.Type, row.Name });
        model.Entity<TaxCode>().HasIndex(row => new { row.CompanyId, row.Code, row.EffectiveFrom }).IsUnique();
        model.Entity<TaxCode>().HasOne<Account>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.InputAccountId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TaxCode>().HasOne<Account>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.OutputAccountId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Product>().HasIndex(row => new { row.CompanyId, row.Sku }).IsUnique();
        model.Entity<StockMovement>().HasOne<Product>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.ProductId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StockMovement>().HasOne<Journal>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.JournalId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StockMovement>().HasIndex(row => new { row.CompanyId, row.ProductId, row.Date });
        model.Entity<Document>().HasIndex(row => new { row.CompanyId, row.Number }).IsUnique();
        model.Entity<Document>().HasIndex(row => new { row.CompanyId, row.Type, row.Date });
        model.Entity<Document>().HasOne<Journal>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.JournalId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Document>().HasOne<Contact>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.ContactId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Document>().HasOne<Branch>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.BranchId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Document>().HasOne<Account>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.CashAccountId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Document>().HasMany(row => row.Lines).WithOne().HasForeignKey(row => row.DocumentId);
        model.Entity<DocumentLine>().HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<DocumentLine>().HasOne<TaxCode>().WithMany().HasForeignKey(row => row.TaxCodeId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<DocumentLine>().HasOne<Product>().WithMany().HasForeignKey(row => row.ProductId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Payment>().HasIndex(row => new { row.CompanyId, row.Key }).IsUnique();
        model.Entity<Payment>().HasIndex(row => new { row.CompanyId, row.Number }).IsUnique();
        model.Entity<Payment>().HasOne<Contact>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.ContactId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Payment>().HasOne<Journal>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.JournalId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Payment>().HasOne<Account>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, Id = row.CashAccountId }).HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Payment>().HasMany(row => row.Allocations).WithOne().HasForeignKey(row => row.PaymentId);
        model.Entity<Allocation>().HasOne<Document>().WithMany().HasForeignKey(row => row.DocumentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Allocation>().HasIndex(row => new { row.PaymentId, row.DocumentId }).IsUnique();
        Operations(model);
        CompanyScope<SourceNote>(model);
        model.Entity<SourceNote>().HasIndex(row => new { row.CompanyId, row.Number }).IsUnique();
        model.Entity<SourceNote>().HasIndex(row => new { row.CompanyId, row.Key }).IsUnique();
        model.Entity<SourceNote>().HasIndex(row => new { row.CompanyId, row.DocumentId, row.Date });
        model.Entity<SourceNote>().HasOne<Document>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.DocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<SourceNote>().HasOne<Journal>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.JournalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<SourceNote>().HasMany(row => row.Lines).WithOne().HasForeignKey(row => row.SourceNoteId);
        model.Entity<SourceNoteLine>().HasOne<DocumentLine>().WithMany().HasForeignKey(row => row.DocumentLineId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<SourceNoteLine>().HasIndex(row => new { row.SourceNoteId, row.DocumentLineId }).IsUnique();
    }

    private static void Operations(ModelBuilder model)
    {
        CompanyScope<StatementLine>(model);
        CompanyScope<Reconciliation>(model);
        CompanyScope<FixedAsset>(model);
        CompanyScope<DepreciationEntry>(model);
        CompanyScope<Attachment>(model);
        CompanyScope<Budget>(model);
        CompanyScope<RecurringExpense>(model);
        model.Entity<StatementLine>().HasIndex(row => new { row.CompanyId, row.CashAccountId, row.Reference }).IsUnique();
        model.Entity<StatementLine>().HasIndex(row => row.JournalLineId).IsUnique();
        model.Entity<StatementLine>().HasOne<JournalLine>().WithMany().HasForeignKey(row => row.JournalLineId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StatementLine>().HasOne<Account>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.CashAccountId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StatementLine>().HasOne<Reconciliation>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.ReconciliationId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Reconciliation>().HasIndex(row => new { row.CompanyId, row.CashAccountId, row.Date }).IsUnique();
        model.Entity<Reconciliation>().HasOne<Account>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.CashAccountId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<FixedAsset>().HasOne<Journal>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.AcquisitionJournalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<FixedAsset>().HasOne<Journal>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.DisposalJournalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<FixedAsset>().HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<DepreciationEntry>().HasIndex(row => new { row.CompanyId, row.FixedAssetId, row.Date }).IsUnique();
        model.Entity<DepreciationEntry>().HasOne<FixedAsset>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.FixedAssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<DepreciationEntry>().HasOne<Journal>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.JournalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Attachment>().HasIndex(row => new { row.CompanyId, row.OwnerType, row.OwnerId });
        model.Entity<Budget>().HasIndex(row => new { row.CompanyId, row.AccountId, row.Month }).IsUnique();
        model.Entity<Budget>().HasOne<Account>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.AccountId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RecurringExpense>().HasIndex(row => new { row.CompanyId, row.Active, row.NextDate });
    }

    private static void CompanyScope<T>(ModelBuilder model) where T : CompanyRecord
    {
        model.Entity<T>().HasAlternateKey(row => new { row.CompanyId, row.Id });
        model.Entity<T>().HasOne<Company>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}
