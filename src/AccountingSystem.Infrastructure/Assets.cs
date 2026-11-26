using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<FixedAsset> AcquireAsset(int company, AssetInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var name = Clean(input.Name, "Asset name");
        var cost = Amount.Store(input.Cost);
        var residual = Amount.Store(input.Residual);
        var date = ValidDate(input.Acquired);
        Check(cost > 0 && residual >= 0 && residual <= cost && input.UsefulMonths is >= 1 and <= 1200
            && Enum.IsDefined(input.Method) && input.AnnualRate is >= 0 and <= 100
            && (input.Method == DepreciationMethod.StraightLine || input.AnnualRate > 0), "Enter valid asset cost, residual and depreciation settings.");
        var assetAccount = await Control(company, AccountRole.FixedAsset, ct);
        var offset = await Record<Account>(company, input.OffsetAccountId, ct);
        Check(offset.Active && offset.Role is AccountRole.General or AccountRole.Cash && offset.Id != assetAccount.Id &&
            offset.Type is AccountType.Asset or AccountType.Equity or AccountType.Liability,
            "Choose an eligible acquisition offset account.");
        var journal = await Post(company, date, input.BranchId, $"Acquire {name}", null, "Asset acquisition", null,
            [Line(assetAccount.Id, cost, 0), Line(offset.Id, 0, cost)], ct, cashFlow: CashFlowClass.Investing);
        var asset = new FixedAsset
        {
            CompanyId = company, Name = name, Category = Optional(input.Category), Acquired = date, Cost = cost, Residual = residual,
            UsefulMonths = input.UsefulMonths, Method = input.Method, AnnualRate = input.AnnualRate, BranchId = input.BranchId,
            AcquisitionJournalId = journal.Id
        };
        db.FixedAssets.Add(asset);
        await db.SaveChangesAsync(ct);
        Audit(company, "Acquired", nameof(FixedAsset), asset.Id, asset);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return asset;
    }

    public async Task<FixedAsset> Depreciate(int company, int id, DepreciationInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var asset = await Record<FixedAsset>(company, id, ct);
        var end = ValidDate(input.Date);
        Check(end == MonthEnd(end) && end > asset.Acquired && asset.Disposed is null, "Enter a month-end date after acquisition for an active asset.");
        var expense = await Control(company, AccountRole.DepreciationExpense, ct);
        var contra = await Control(company, AccountRole.AccumulatedDepreciation, ct);
        var previous = await Scope<DepreciationEntry>(company).Where(row => row.FixedAssetId == id).MaxAsync(row => (DateOnly?)row.Date, ct);
        var first = MonthEnd(asset.Acquired.AddMonths(1));
        var next = previous.HasValue ? MonthEnd(previous.Value.AddMonths(1)) : first;
        Check(end >= first, "Depreciation begins at the end of the month after acquisition.");
        var changed = 0;
        while (next <= end && asset.Accumulated < asset.Cost - asset.Residual && changed < 120)
        {
            var monthNumber = (next.Year - first.Year) * 12 + next.Month - first.Month + 1;
            var remaining = asset.Cost - asset.Residual - asset.Accumulated;
            var monthly = asset.Method == DepreciationMethod.StraightLine
                ? (long)decimal.Round((asset.Cost - asset.Residual) * (decimal)monthNumber / asset.UsefulMonths, 0, MidpointRounding.AwayFromZero)
                    - asset.Accumulated
                : (long)decimal.Round((asset.Cost - asset.Accumulated) * asset.AnnualRate / 1200, 0, MidpointRounding.AwayFromZero);
            var amount = monthNumber >= asset.UsefulMonths ? remaining : Math.Clamp(monthly, 0, remaining);
            if (amount > 0)
            {
                var journal = await Post(company, next, asset.BranchId, $"Depreciation · {asset.Name}", null, "Depreciation", null,
                    [Line(expense.Id, amount, 0), Line(contra.Id, 0, amount)], ct);
                asset.Accumulated += amount;
                db.Depreciation.Add(new DepreciationEntry
                    { CompanyId = company, FixedAssetId = id, JournalId = journal.Id, Date = next, Amount = amount });
            }
            next = MonthEnd(next.AddMonths(1));
            changed++;
        }
        Check(changed < 120 || next > end || asset.Accumulated >= asset.Cost - asset.Residual, "Process no more than 120 months per run.");
        Audit(company, "Depreciated", nameof(FixedAsset), id, new { Through = end, asset.Accumulated });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return asset;
    }

    public async Task<FixedAsset> DisposeAsset(int company, int id, AssetDisposal input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var asset = await Record<FixedAsset>(company, id, ct);
        var date = ValidDate(input.Date);
        Check(asset.Disposed is null && date >= asset.Acquired && input.Proceeds >= 0, "Choose a nonnegative disposal for an active asset.");
        var last = await Scope<DepreciationEntry>(company).Where(row => row.FixedAssetId == id).MaxAsync(row => (DateOnly?)row.Date, ct);
        Check(last is null || last <= date, "The disposal date cannot precede prior depreciation.");
        var proceeds = Amount.Store(input.Proceeds);
        var appraised = asset.Cost - asset.Accumulated;
        var gain = proceeds - appraised;
        var main = await Control(company, AccountRole.FixedAsset, ct);
        var contra = await Control(company, AccountRole.AccumulatedDepreciation, ct);
        var lines = new List<JournalLine>();
        AddSigned(lines, main.Id, -asset.Cost);
        AddSigned(lines, contra.Id, asset.Accumulated);
        if (proceeds > 0)
        {
            Check(input.CashAccountId.HasValue, "Select the account receiving the disposal proceeds.");
            var cash = await CashAccount(company, input.CashAccountId!.Value, ct);
            AddSigned(lines, cash.Id, proceeds);
        }
        if (gain != 0)
        {
            var account = await Record<Account>(company, gain > 0 ? input.GainAccountId : input.LossAccountId, ct);
            Check(account.Active && account.Type == (gain > 0 ? AccountType.Revenue : AccountType.Expense), "Select the appropriate gain or loss account.");
            AddSigned(lines, account.Id, -gain);
        }
        var journal = await Post(company, date, asset.BranchId, $"Dispose {asset.Name}", null, "Asset disposal", null,
            lines, ct, cashFlow: CashFlowClass.Investing);
        asset.Disposed = date;
        asset.DisposalJournalId = journal.Id;
        Audit(company, "Disposed", nameof(FixedAsset), id, new { asset.Disposed, asset.DisposalJournalId, Proceeds = proceeds });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return asset;
    }

    private static DateOnly MonthEnd(DateOnly date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));

    private async Task<Report> AssetReport(int company, DateOnly to, int? branch, CancellationToken ct)
    {
        var assets = await Scope<FixedAsset>(company).AsNoTracking().Where(row => row.Acquired <= to && (branch == null || row.BranchId == branch))
            .OrderBy(row => row.Acquired).ThenBy(row => row.Id).ToListAsync(ct);
        var costs = await Scope<DepreciationEntry>(company).AsNoTracking().Where(row => row.Date <= to)
            .GroupBy(row => row.FixedAssetId).Select(group => new { Id = group.Key, Amount = group.Sum(row => row.Amount) })
            .ToDictionaryAsync(row => row.Id, row => row.Amount, ct);
        return new("Fixed asset register", [new("Asset"), new("Category"), new("Acquired"), new("Cost", "money"),
            new("Accumulated depreciation", "money"), new("Carrying amount", "money"), new("Disposed")],
            assets.Select(row =>
            {
                var disposed = row.Disposed <= to;
                var accumulated = costs.GetValueOrDefault(row.Id);
                return new object?[] { row.Name, row.Category, row.Acquired, row.Cost, accumulated, disposed ? 0L : row.Cost - accumulated,
                    disposed ? row.Disposed : null };
            }).ToList());
    }
}
