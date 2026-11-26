namespace AccountingSystem.Application;

public sealed record ReportColumn(string Label, string Kind = "text");
public sealed record Report(string Title, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<object?[]> Rows);
public sealed record Activity(int Id, string Number, DateOnly Date, string Memo, string Source, long Amount);
public sealed record MonthlyValue(string Month, long Revenue, long Expenses, long CashFlow);
public sealed record Breakdown(string Name, long Amount);
public sealed record DueItem(int Id, string Number, string Contact, DateOnly DueDate, long Outstanding);
public sealed record Dashboard(long Revenue, long Expenses, long Profit, long Cash, long Receivable, long Payable,
    IReadOnlyList<MonthlyValue> Months, IReadOnlyList<Breakdown> ExpenseBreakdown,
    IReadOnlyList<Activity> Activity, IReadOnlyList<DueItem> Due, int Drafts, int Overdue, int LowStock,
    long PriorRevenue, long PriorExpenses, long PriorProfit, long PriorCash, long PriorReceivable, long PriorPayable);
