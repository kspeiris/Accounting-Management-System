using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    private sealed record LedgerRow(int Id, int JournalId, int AccountId, string Code, string Account, AccountType Type,
        AccountRole Role, bool NonCurrent, DateOnly Date, string Number, string Source, CashFlowClass CashFlow, string Memo, long Debit, long Credit)
    {
        public long Net => Debit - Credit;
    }

    private IQueryable<LedgerRow> Ledger(int company, DateOnly? start, DateOnly to, int? branch, int? account, bool workingBalances = false)
    {
        return from journal in Scope<Journal>(company).AsNoTracking()
               join line in db.JournalLines.AsNoTracking() on journal.Id equals line.JournalId
               join row in Scope<Account>(company).AsNoTracking() on line.AccountId equals row.Id
               where journal.Status == JournalStatus.Posted && journal.Date <= to
                 && (start == null || journal.Date >= start) && (branch == null || journal.BranchId == branch)
                 && (account == null || line.AccountId == account)
                 && (!workingBalances || row.Role == AccountRole.Cash || row.Role == AccountRole.Receivable || row.Role == AccountRole.Payable)
               select new LedgerRow(line.Id, journal.Id, row.Id, row.Code, row.Name, row.Type, row.Role, row.NonCurrent,
                   journal.Date, journal.Number, journal.Source, journal.CashFlow, line.Memo ?? journal.Memo, line.Debit, line.Credit);
    }

    public async Task<Dashboard> Dashboard(int company, DateOnly from, DateOnly to, int? branch, CancellationToken ct)
    {
        await Company(company, ct);
        DateRange(from, to);
        if (branch is int branchId) await Record<Branch>(company, branchId, ct);
        var priorEnd = from.AddDays(-1);
        var priorStart = from.AddDays(-(to.DayNumber - from.DayNumber + 1));
        var rows = await Ledger(company, priorStart, to, branch, null).ToListAsync(ct);
        var current = rows.Where(row => row.Date >= from && row.Source != "Year close").ToList();
        var prior = rows.Where(row => row.Date <= priorEnd && row.Source != "Year close").ToList();
        var balance = await Ledger(company, null, to, branch, null, workingBalances: true).ToListAsync(ct);
        var revenue = Revenue(current);
        var expenses = Expense(current);
        var pastRevenue = Revenue(prior);
        var pastExpense = Expense(prior);
        var byMonth = current.GroupBy(row => (row.Date.Year, row.Date.Month))
            .ToDictionary(group => group.Key, group => group.ToList());
        var months = new List<MonthlyValue>();
        var month = new DateOnly(from.Year, from.Month, 1);
        while (month <= to)
        {
            var selected = byMonth.GetValueOrDefault((month.Year, month.Month)) ?? [];
            months.Add(new MonthlyValue(month.ToString("yyyy-MM"), Revenue(selected), Expense(selected),
                selected.Where(row => row.Role == AccountRole.Cash).Sum(row => row.Net)));
            month = month.AddMonths(1);
        }
        var docs = await Outstanding(company, to, branch, null, ct);
        var expenseAccounts = current.Where(row => row.Type == AccountType.Expense)
            .GroupBy(row => new { row.Code, row.Account })
            .Select(group => new Breakdown($"{group.Key.Code} · {group.Key.Account}", group.Sum(row => row.Net))).ToList();
        var positive = expenseAccounts.Where(row => row.Amount > 0).OrderByDescending(row => row.Amount).ToList();
        var breakdown = positive.Take(positive.Count > 8 ? 7 : 8).ToList();
        if (positive.Count > 8) breakdown.Add(new("Other expense accounts", positive.Skip(7).Sum(row => row.Amount)));
        var credits = expenseAccounts.Where(row => row.Amount < 0).Sum(row => row.Amount);
        if (credits < 0) breakdown.Add(new("Net expense credits", credits));
        var activity = current.GroupBy(row => row.JournalId).Select(group =>
        {
            var first = group.First();
            return new Activity(first.JournalId, first.Number, first.Date, first.Memo, first.Source, group.Sum(row => row.Debit));
        }).OrderByDescending(row => row.Date).ThenByDescending(row => row.Id).Take(8).ToList();
        var draftCount = await Scope<Document>(company).CountAsync(row => (branch == null || row.BranchId == branch)
            && (row.Status == DocumentStatus.Draft || row.Status == DocumentStatus.Approved), ct);
        var lowStock = (await Scope<Product>(company).Where(row => row.Tracked).ToListAsync(ct)).Count(row => row.OnHand <= 0);
        return new Dashboard(revenue, expenses, revenue - expenses, Role(balance, AccountRole.Cash), Role(balance, AccountRole.Receivable),
            -Role(balance, AccountRole.Payable), months, breakdown, activity,
            docs.OrderBy(item => item.Item.DueDate).Select(item => item.Item).Take(8).ToList(), draftCount,
            docs.Count(item => item.Type == DocumentType.Invoice && item.Item.DueDate < to), lowStock,
            pastRevenue, pastExpense, pastRevenue - pastExpense, Role(balance.Where(row => row.Date <= priorEnd), AccountRole.Cash),
            Role(balance.Where(row => row.Date <= priorEnd), AccountRole.Receivable), -Role(balance.Where(row => row.Date <= priorEnd), AccountRole.Payable));
    }

    public async Task<Report> Report(int company, string kind, DateOnly from, DateOnly to, int? branch, int? account,
        int? contact, CancellationToken ct)
    {
        await Company(company, ct);
        DateRange(from, to);
        if (branch is int branchId) await Record<Branch>(company, branchId, ct);
        if (account is int accountId) await Record<Account>(company, accountId, ct);
        if (contact is int contactId) await Record<Contact>(company, contactId, ct);
        switch (kind)
        {
            case "receivables":
            case "payables":
                return await Aging(company, kind == "receivables" ? DocumentType.Invoice : DocumentType.Bill, to, branch, contact, ct);
            case "sales":
            case "purchases":
            case "expenses":
            case "tax":
                return await DocumentReport(company, kind, from, to, branch, account, ct);
            case "inventory":
                Check(branch is null, "Inventory valuation is company-wide. Use Stock movements for a branch.");
                return await InventoryReport(company, kind, from, to, null, ct);
            case "stock-movements":
                return await InventoryReport(company, kind, from, to, branch, ct);
            case "bank-reconciliations":
                return await ReconciliationReport(company, from, to, account, ct);
            case "fixed-assets":
                return await AssetReport(company, to, branch, ct);
            case "budget":
                return await BudgetReport(company, from, to, account, ct);
            case "contact-statement":
                Check(contact.HasValue, "Choose a customer or supplier.");
                return await ContactStatement(company, contact!.Value, from, to, branch, ct);
            case "comparative-income":
                return await ComparativeIncome(company, from, to, branch, ct);
        }
        var ledger = await Ledger(company, null, to, branch, kind == "cash-flow" ? null : account).ToListAsync(ct);
        var period = ledger.Where(row => row.Date >= from).ToList();
        var operations = period.Where(row => row.Source != "Year close").ToList();
        return kind switch
        {
            "trial-balance" => TrialBalance(ledger, from),
            "general-ledger" => GeneralLedger(ledger, from, false),
            "cash-book" => GeneralLedger(ledger.Where(row => row.Role == AccountRole.Cash).ToList(), from, true),
            "income-statement" => Income(operations),
            "balance-sheet" => BalanceSheet(ledger),
            "cash-flow" => CashFlow(ledger, operations, from),
            "equity" => Equity(ledger, from),
            "journal" => JournalRegister(period),
            "ratios" => Ratios(ledger, operations),
            "tax-balances" => GeneralLedger(ledger.Where(row => row.Role == AccountRole.Tax).ToList(), from, false) with { Title = "Tax account balances" },
            _ => throw Missing("Report")
        };
    }

    private static void DateRange(DateOnly from, DateOnly to)
    {
        Check(ValidDate(from) <= ValidDate(to) && to.DayNumber - from.DayNumber <= 36600, "Enter a date range spanning up to 100 years.");
    }

    private static long Revenue(IEnumerable<LedgerRow> rows) => -rows.Where(row => row.Type == AccountType.Revenue).Sum(row => row.Net);
    private static long Expense(IEnumerable<LedgerRow> rows) => rows.Where(row => row.Type == AccountType.Expense).Sum(row => row.Net);
    private static long Role(IEnumerable<LedgerRow> rows, AccountRole role) => rows.Where(row => row.Role == role).Sum(row => row.Net);

    private static Report TrialBalance(List<LedgerRow> ledger, DateOnly from)
    {
        var rows = ledger.GroupBy(row => new { row.Code, row.Account }).OrderBy(group => group.Key.Code).Select(group =>
        {
            var opening = group.Where(row => row.Date < from).Sum(row => row.Net);
            var debit = group.Where(row => row.Date >= from).Sum(row => row.Debit);
            var credit = group.Where(row => row.Date >= from).Sum(row => row.Credit);
            var closing = opening + debit - credit;
            return new object?[] { group.Key.Code, group.Key.Account, opening, debit, credit, Math.Max(0, closing), Math.Max(0, -closing) };
        }).ToList();
        rows.Add(new object?[] { "", "Total", rows.Sum(row => (long)row[2]!), rows.Sum(row => (long)row[3]!),
            rows.Sum(row => (long)row[4]!), rows.Sum(row => (long)row[5]!), rows.Sum(row => (long)row[6]!) });
        return new("Trial balance", [new("Code"), new("Account"), new("Opening", "money"), new("Debits", "money"),
            new("Credits", "money"), new("Closing debit", "money"), new("Closing credit", "money")], rows);
    }

    private static Report GeneralLedger(List<LedgerRow> ledger, DateOnly from, bool cash)
    {
        var result = new List<object?[]>();
        foreach (var group in ledger.GroupBy(row => new { row.Code, row.Account }).OrderBy(group => group.Key.Code))
        {
            var account = $"{group.Key.Code} · {group.Key.Account}";
            var open = group.Where(row => row.Date < from).Sum(row => row.Net);
            result.Add([null, account, null, "Opening balance", null, null, open]);
            foreach (var row in group.Where(row => row.Date >= from).OrderBy(row => row.Date).ThenBy(row => row.JournalId).ThenBy(row => row.Id))
            {
                open += row.Net;
                result.Add([row.Date, account, row.Number, row.Memo, row.Debit, row.Credit, open]);
            }
        }
        return new(cash ? "Cash and bank book" : "General ledger", [new("Date"), new("Account"), new("Journal"), new("Description"),
            new("Debit", "money"), new("Credit", "money"), new("Balance", "money")], result);
    }

    private static Report Income(List<LedgerRow> ledger)
    {
        var sales = Revenue(ledger);
        var expenses = Expense(ledger);
        var cogs = Role(ledger, AccountRole.CostOfSales);
        var rows = new List<object?[]>();
        AddAccounts(rows, ledger.Where(row => row.Type == AccountType.Revenue), -1);
        rows.Add(["Total revenue", sales]);
        rows.Add(["Cost of sales", cogs]);
        rows.Add(["Gross profit", sales - cogs]);
        AddAccounts(rows, ledger.Where(row => row.Type == AccountType.Expense && row.Role != AccountRole.CostOfSales), 1);
        rows.Add(["Total expenses", expenses]);
        rows.Add(["Net profit", sales - expenses]);
        return new("Income statement", [new("Account"), new("Amount", "money")], rows);
    }

    private static Report BalanceSheet(List<LedgerRow> ledger)
    {
        var rows = new List<object?[]>();
        var assets = ledger.Where(row => row.Type == AccountType.Asset).ToList();
        var liabilities = ledger.Where(row => row.Type == AccountType.Liability).ToList();
        var equity = ledger.Where(row => row.Type == AccountType.Equity).ToList();
        var assetTotal = assets.Sum(row => row.Net);
        var liabilityTotal = -liabilities.Sum(row => row.Net);
        var netIncome = Revenue(ledger) - Expense(ledger);
        var equityTotal = -equity.Sum(row => row.Net) + netIncome;
        AddSection(assets.Where(row => !row.NonCurrent), "Current assets", 1);
        AddSection(assets.Where(row => row.NonCurrent), "Noncurrent assets", 1);
        rows.Add(["Total assets", assetTotal]);
        AddSection(liabilities.Where(row => !row.NonCurrent), "Current liabilities", -1);
        AddSection(liabilities.Where(row => row.NonCurrent), "Noncurrent liabilities", -1);
        rows.Add(["Total liabilities", liabilityTotal]);
        AddAccounts(rows, equity, -1);
        rows.Add(["Unclosed earnings", netIncome]);
        rows.Add(["Total equity", equityTotal]);
        rows.Add(["Liabilities and equity", liabilityTotal + equityTotal]);
        rows.Add(["Balance check", assetTotal - liabilityTotal - equityTotal]);
        return new("Balance sheet", [new("Account"), new("Amount", "money")], rows);

        void AddSection(IEnumerable<LedgerRow> section, string title, int sign)
        {
            var values = section.ToList();
            AddAccounts(rows, values, sign);
            rows.Add([title, sign * values.Sum(row => row.Net)]);
        }
    }

    private static Report CashFlow(List<LedgerRow> ledger, List<LedgerRow> period, DateOnly from)
    {
        var opening = Role(ledger.Where(row => row.Date < from), AccountRole.Cash);
        var closing = Role(ledger, AccountRole.Cash);
        var operating = period.Where(row => row.CashFlow == CashFlowClass.Operating).ToList();
        var nonOperating = period.Where(row => row.CashFlow != CashFlowClass.Operating).ToList();
        var adjustment = Expense(nonOperating) - Revenue(nonOperating);
        var profit = Revenue(period) - Expense(period);
        var adjustments = operating.Where(row => row.Role != AccountRole.Cash &&
            row.Type is AccountType.Asset or AccountType.Liability or AccountType.Equity)
            .GroupBy(row => new { row.Code, row.Account }).OrderBy(group => group.Key.Code)
            .Select(group => new object?[] { "Operating", $"Movement in {group.Key.Account}", -group.Sum(row => row.Net) })
            .Where(row => (long)row[2]! != 0).ToList();
        var operatingTotal = profit + adjustment + adjustments.Sum(row => (long)row[2]!);
        var investing = Role(period.Where(row => row.CashFlow == CashFlowClass.Investing), AccountRole.Cash);
        var financing = Role(period.Where(row => row.CashFlow == CashFlowClass.Financing), AccountRole.Cash);
        var change = operatingTotal + investing + financing;
        List<object?[]> rows = [["Operating", "Net profit", profit], ["Operating", "Investing and financing income adjustments", adjustment]];
        rows.AddRange(adjustments);
        rows.AddRange([["Operating", "Net cash from operating activities", operatingTotal],
            ["Investing", "Net cash from investing activities", investing],
            ["Financing", "Net cash from financing activities", financing],
            ["Cash", "Net change in cash", change], ["Cash", "Opening cash", opening], ["Cash", "Closing cash", closing],
            ["Cash", "Cash reconciliation difference", closing - opening - change]]);
        return new("Cash flow statement · indirect method", [new("Activity"), new("Description"), new("Amount", "money")], rows);
    }

    private static void AddAccounts(List<object?[]> rows, IEnumerable<LedgerRow> ledger, int sign)
    {
        foreach (var group in ledger.GroupBy(row => new { row.Code, row.Account }).OrderBy(group => group.Key.Code))
            rows.Add([$"{group.Key.Code} · {group.Key.Account}", sign * group.Sum(row => row.Net)]);
    }

    private static Report Equity(List<LedgerRow> ledger, DateOnly from)
    {
        var equity = ledger.Where(row => row.Type == AccountType.Equity);
        var prior = ledger.Where(row => row.Date < from).ToList();
        var opening = -equity.Where(row => row.Date < from).Sum(row => row.Net) + Revenue(prior) - Expense(prior);
        var changes = -equity.Where(row => row.Date >= from && row.Source != "Year close").Sum(row => row.Net);
        var income = ledger.Where(row => row.Date >= from && row.Source != "Year close").ToList();
        var profit = Revenue(income) - Expense(income);
        return new("Changes in equity", [new("Description"), new("Amount", "money")],
            [["Opening equity", opening], ["Equity transactions", changes], ["Net profit", profit], ["Closing equity", opening + changes + profit]]);
    }

    private static Report JournalRegister(List<LedgerRow> ledger) =>
        new("Journal register", [new("Date"), new("Journal"), new("Source"), new("Description"), new("Debits", "money"), new("Credits", "money")],
            ledger.GroupBy(row => row.JournalId).OrderBy(group => group.First().Date).ThenBy(group => group.Key).Select(group =>
            {
                var row = group.First();
                return new object?[] { row.Date, row.Number, row.Source, row.Memo, group.Sum(item => item.Debit), group.Sum(item => item.Credit) };
            }).ToList());

    private static Report Ratios(List<LedgerRow> ledger, List<LedgerRow> operations)
    {
        var sales = Revenue(operations);
        var profits = sales - Expense(operations);
        var assets = ledger.Where(row => row.Type == AccountType.Asset).Sum(row => row.Net);
        var liabilities = -ledger.Where(row => row.Type == AccountType.Liability).Sum(row => row.Net);
        var equity = assets - liabilities;
        var currentAssets = ledger.Where(row => row.Type == AccountType.Asset && !row.NonCurrent).Sum(row => row.Net);
        var currentLiabilities = -ledger.Where(row => row.Type == AccountType.Liability && !row.NonCurrent).Sum(row => row.Net);
        static decimal? Ratio(long numerator, long denominator, decimal factor = 1) =>
            denominator == 0 ? null : decimal.Round(numerator * factor / denominator, 2);
        return new("Financial ratios", [new("Ratio"), new("Basis"), new("Value", "number")],
            [["Gross profit margin (%)", "(Revenue − cost of sales) / revenue", Ratio(sales - Role(operations, AccountRole.CostOfSales), sales, 100)],
             ["Net profit margin (%)", "Net profit / revenue", Ratio(profits, sales, 100)],
             ["Current ratio", "Current assets / current liabilities", Ratio(currentAssets, currentLiabilities)],
             ["Quick ratio", "(Cash and receivables) / current liabilities", Ratio(Role(ledger, AccountRole.Cash) + Role(ledger, AccountRole.Receivable), currentLiabilities)],
             ["Liabilities to equity", "Total liabilities / closing equity", Ratio(liabilities, equity)],
             ["Return on closing assets (%)", "Net profit / closing assets", Ratio(profits, assets, 100)]]);
    }

    private sealed record OpenItem(DocumentType Type, DueItem Item);

    private async Task<List<OpenItem>> Outstanding(int company, DateOnly date, int? branch, int? contact, CancellationToken ct)
    {
        var docs = await (from doc in Scope<Document>(company).AsNoTracking()
                          join person in Scope<Contact>(company).AsNoTracking() on doc.ContactId equals person.Id
                          where doc.Type != DocumentType.Expense && doc.JournalId != null && doc.Date <= date
                              && (doc.VoidDate == null || doc.VoidDate > date) && (branch == null || doc.BranchId == branch)
                              && (contact == null || doc.ContactId == contact)
                          select new { doc.Id, doc.Type, doc.Number, person.Name, doc.DueDate, doc.Total }).ToListAsync(ct);
        var paid = await (from payment in Scope<Payment>(company).AsNoTracking()
                          join allocation in db.Allocations.AsNoTracking() on payment.Id equals allocation.PaymentId
                          where payment.Date <= date && (payment.ReversedDate == null || payment.ReversedDate > date)
                          group allocation by allocation.DocumentId into amounts
                          select new { Id = amounts.Key, Total = amounts.Sum(row => row.Amount) }).ToDictionaryAsync(row => row.Id, row => row.Total, ct);
        var credits = await Scope<SourceNote>(company).AsNoTracking().Where(row => row.Date <= date && (row.ReversedDate == null || row.ReversedDate > date))
            .GroupBy(row => row.DocumentId).Select(group => new { Id = group.Key, Total = group.Sum(row => row.Amount) })
            .ToDictionaryAsync(row => row.Id, row => row.Total, ct);
        return docs.Select(doc => new OpenItem(doc.Type, new DueItem(doc.Id, doc.Number, doc.Name, doc.DueDate,
            doc.Total - paid.GetValueOrDefault(doc.Id) - credits.GetValueOrDefault(doc.Id))))
            .Where(row => row.Item.Outstanding > 0).ToList();
    }

    public async Task<List<DueItem>> OpenItems(int company, DateOnly date, int? contact, CancellationToken ct)
    {
        await Company(company, ct);
        return (await Outstanding(company, ValidDate(date), null, contact, ct)).Select(row => row.Item).ToList();
    }

    private async Task<Report> Aging(int company, DocumentType type, DateOnly asOf, int? branch, int? contact, CancellationToken ct)
    {
        var open = await Outstanding(company, asOf, branch, contact, ct);
        var rows = open.Where(row => row.Type == type).Select(row => row.Item).OrderBy(row => row.Contact).ThenBy(row => row.DueDate).Select(item =>
        {
            var age = asOf.DayNumber - item.DueDate.DayNumber;
            return new object?[] { item.Contact, item.Number, item.DueDate, item.Outstanding, age <= 0 ? item.Outstanding : 0L,
                age is > 0 and <= 30 ? item.Outstanding : 0L, age is > 30 and <= 60 ? item.Outstanding : 0L,
                age is > 60 and <= 90 ? item.Outstanding : 0L, age > 90 ? item.Outstanding : 0L };
        }).ToList();
        return new(type == DocumentType.Invoice ? "Receivables aging" : "Payables aging",
            [new("Contact"), new("Document"), new("Due date"), new("Outstanding", "money"), new("Current", "money"),
             new("1–30 days", "money"), new("31–60 days", "money"), new("61–90 days", "money"), new("90+ days", "money")], rows);
    }

    private async Task<Report> DocumentReport(int company, string kind, DateOnly from, DateOnly to, int? branch, int? account, CancellationToken ct)
    {
        var type = kind switch { "sales" => DocumentType.Invoice, "purchases" => DocumentType.Bill, _ => DocumentType.Expense };
        var adjustments = await Scope<SourceNote>(company).AsNoTracking().Include(row => row.Lines)
            .Where(row => row.Date >= from && row.Date <= to || row.ReversedDate >= from && row.ReversedDate <= to).ToListAsync(ct);
        var adjustedDocs = adjustments.Select(row => row.DocumentId).Distinct().ToArray();
        var byDocument = adjustments.ToLookup(row => row.DocumentId);
        var docs = await Scope<Document>(company).AsNoTracking().Include(row => row.Lines)
            .Where(row => row.JournalId != null && (kind == "tax" || row.Type == type)
                && (branch == null || row.BranchId == branch)
                && (row.Date >= from && row.Date <= to || row.VoidDate >= from && row.VoidDate <= to || adjustedDocs.Contains(row.Id)))
            .OrderBy(row => row.Date).ToListAsync(ct);
        var people = await Scope<Contact>(company).ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        var taxes = await Scope<TaxCode>(company).ToDictionaryAsync(row => row.Id, ct);
        var rows = new List<object?[]>();
        foreach (var doc in docs)
        {
            var sale = doc.Type == DocumentType.Invoice;
            var original = doc.Lines.Where(row => account == null || (kind != "tax"
                ? row.AccountId == account
                : row.TaxCodeId is int taxId && (sale ? taxes[taxId].OutputAccountId : taxes[taxId].InputAccountId) == account))
                .ToDictionary(row => row.Id);
            if (original.Count == 0) continue;
            var lines = original.Values.Select(row => (row.TaxCodeId, row.Net, row.Tax)).ToList();
            if (doc.Date >= from && doc.Date <= to) Add(doc.Date, doc.Number, "Posted", 1, lines);
            if (doc.VoidDate is DateOnly voidDate && voidDate >= from && voidDate <= to) Add(voidDate, doc.Number, "Reversal", -1, lines);
            foreach (var note in byDocument[doc.Id])
            {
                var noteLines = note.Lines.Where(row => original.ContainsKey(row.DocumentLineId))
                    .Select(row => (original[row.DocumentLineId].TaxCodeId, row.Net, row.Tax)).ToList();
                if (noteLines.Count == 0) continue;
                if (note.Date >= from && note.Date <= to)
                    Add(note.Date, note.Number, sale ? "Credit note" : "Debit note", -1, noteLines);
                if (note.ReversedDate is DateOnly date && date >= from && date <= to)
                    Add(date, note.Number, "Note reversal", 1, noteLines);
            }
            void Add(DateOnly date, string number, string description, int sign, List<(int? TaxCodeId, long Net, long Tax)> entries)
            {
                if (kind != "tax")
                {
                    var net = entries.Sum(row => row.Net) * sign;
                    var tax = entries.Sum(row => row.Tax) * sign;
                    rows.Add([date, number, doc.ContactId is int id ? people[id] : null, description, net, tax, net + tax]);
                    return;
                }
                foreach (var line in entries.Where(row => row.TaxCodeId.HasValue))
                {
                    var tax = taxes[line.TaxCodeId!.Value];
                    rows.Add([date, number, tax.Kind.ToString(), tax.Code, sale ? "Output" : "Input",
                        line.Net * sign, line.Tax * sign]);
                }
            }
        }
        rows = rows.OrderBy(row => (DateOnly)row[0]!).ThenBy(row => (string)row[1]!).ToList();
        return kind == "tax"
            ? new("Tax transaction register", [new("Date"), new("Document"), new("Tax type"), new("Code"), new("Side"), new("Tax base", "money"), new("Tax", "money")], rows)
            : new(type + " register", [new("Date"), new("Document"), new("Contact"), new("Event"), new("Net", "money"),
                new("Tax", "money"), new("Total", "money")], rows);
    }

    private async Task<Report> InventoryReport(int company, string kind, DateOnly from, DateOnly to, int? branch, CancellationToken ct)
    {
        var movements = await (from row in Scope<StockMovement>(company).AsNoTracking()
                               join product in Scope<Product>(company) on row.ProductId equals product.Id
                               join journal in Scope<Journal>(company) on row.JournalId equals journal.Id
                               where row.Date <= to && (branch == null || journal.BranchId == branch)
                               orderby row.Date, row.Id
                               select new { row.Date, product.Sku, product.Name, row.Quantity, row.Cost, row.Kind, journal.Number }).ToListAsync(ct);
        if (kind == "stock-movements")
            return new("Stock movements", [new("Date"), new("SKU"), new("Product"), new("Journal"), new("Movement"),
                new("Quantity", "number"), new("Cost", "money")], movements.Where(row => row.Date >= from)
                .Select(row => new object?[] { row.Date, row.Sku, row.Name, row.Number, row.Kind.ToString(), row.Quantity, row.Cost }).ToList());
        return new("Inventory valuation", [new("SKU"), new("Product"), new("Quantity", "number"), new("Value", "money")],
            movements.GroupBy(row => new { row.Sku, row.Name }).OrderBy(group => group.Key.Sku).Select(group => new object?[] {
                group.Key.Sku, group.Key.Name, group.Sum(row => row.Kind == StockKind.Receipt ? row.Quantity : -row.Quantity),
                group.Sum(row => row.Kind == StockKind.Receipt ? row.Cost : -row.Cost) }).ToList());
    }
}
