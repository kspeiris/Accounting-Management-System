using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public static class SeedData
{
    private static readonly string[] CustomerNames =
    [
        "Acme Corporation", "Global Tech Solutions", "Meridian Logistics", "Apex Manufacturing",
        "Horizon Trading", "Summit Enterprises", "Crestline Retail", "Beacon Industries",
        "Pinnacle Services", "Vanguard Imports", "Atlas Distribution", "Nexus Communications"
    ];

    private static readonly string[] SupplierNames =
    [
        "Office Supplies Co.", "Industrial Materials Ltd", "Tech Components Inc", "Raw Materials Hub",
        "Packaging World", "Fleet Services Group", "Energy Solutions", "Telecom Providers",
        "Insurance Partners", "Legal Counsel LLC", "Marketing Agency Pro", "HR Consultants"
    ];

    private static readonly string[] ProductCategories =
    [
        "Electronics", "Office Supplies", "Raw Materials", "Consumables", "Services",
        "Software", "Hardware", "Furniture", "Equipment", "Packaging"
    ];

    private static readonly string[] ProductNames =
    [
        "Laptop Pro 15\"", "Wireless Mouse", "Mechanical Keyboard", "27\" Monitor", "USB-C Hub",
        "External SSD 1TB", "Webcam HD", "Headset Pro", "Docking Station", "Laptop Stand",
        "A4 Paper Ream", "Ballpoint Pens", "Sticky Notes", "File Folders", "Stapler",
        "Printer Ink", "Whiteboard", "Markers", "Desk Organizer", "Shredder",
        "Steel Sheets", "Aluminum Rods", "Copper Wire", "Plastic Pellets", "Rubber Gaskets",
        "Cleaning Supplies", "Safety Gear", "First Aid", "Janitorial", "Maintenance"
    ];

    private static readonly (string, decimal, decimal)[] ProductPriceData =
    [
        ("Laptop Pro 15\"", 85000m, 68000m),
        ("Wireless Mouse", 3500m, 1800m),
        ("Mechanical Keyboard", 12000m, 7500m),
        ("27\" Monitor", 45000m, 32000m),
        ("USB-C Hub", 8500m, 4200m),
        ("External SSD 1TB", 18000m, 12000m),
        ("Webcam HD", 6500m, 3800m),
        ("Headset Pro", 9500m, 5500m),
        ("Docking Station", 15000m, 9500m),
        ("Laptop Stand", 4500m, 2200m),
        ("A4 Paper Ream", 850m, 450m),
        ("Ballpoint Pens", 120m, 45m),
        ("Sticky Notes", 350m, 150m),
        ("File Folders", 280m, 120m),
        ("Stapler", 950m, 450m),
        ("Printer Ink", 3200m, 1800m),
        ("Whiteboard", 8500m, 4800m),
        ("Markers", 420m, 180m),
        ("Desk Organizer", 1800m, 900m),
        ("Shredder", 12000m, 7200m),
        ("Steel Sheets", 25000m, 18000m),
        ("Aluminum Rods", 18000m, 12000m),
        ("Copper Wire", 35000m, 25000m),
        ("Plastic Pellets", 8500m, 5200m),
        ("Rubber Gaskets", 1200m, 650m),
        ("Cleaning Supplies", 650m, 320m),
        ("Safety Gear", 4500m, 2500m),
        ("First Aid", 2800m, 1400m),
        ("Janitorial", 1200m, 580m),
        ("Maintenance", 3500m, 1800m)
    ];

    private static readonly (string, string)[] AccountCodes =
    [
        ("1000", "Cash on hand"),
        ("1010", "Bank account"),
        ("1100", "Accounts receivable"),
        ("1200", "Inventory"),
        ("1300", "Recoverable tax"),
        ("1400", "Prepayments"),
        ("1500", "Property and equipment"),
        ("1510", "Accumulated depreciation"),
        ("2000", "Accounts payable"),
        ("2100", "Output tax payable"),
        ("2200", "Taxes payable"),
        ("2500", "Long-term loans"),
        ("3000", "Owner's capital"),
        ("3100", "Retained earnings"),
        ("4000", "Sales revenue"),
        ("4100", "Service revenue"),
        ("4200", "Other income"),
        ("5000", "Cost of goods sold"),
        ("6000", "Operating expenses"),
        ("6100", "Rent"),
        ("6200", "Utilities"),
        ("6300", "Salaries"),
        ("6400", "Depreciation"),
        ("6500", "Bank charges"),
        ("6600", "Marketing"),
        ("6700", "Travel"),
        ("6800", "Insurance"),
        ("6900", "Professional fees")
    ];

    public static async Task SeedAsync(BooksDb db, int companyId, CancellationToken ct = default)
    {
        if (await db.Contacts.AnyAsync(c => c.CompanyId == companyId, ct))
            return;

        var branch = await db.Branches.FirstOrDefaultAsync(b => b.CompanyId == companyId, ct)
            ?? new Branch { CompanyId = companyId, Name = "Main" };

        if (branch.Id == 0)
        {
            db.Branches.Add(branch);
            await db.SaveChangesAsync(ct);
        }

        var accounts = await db.Accounts.Where(a => a.CompanyId == companyId).ToListAsync(ct);
        var accountMap = accounts.ToDictionary(a => a.Code, a => a.Id);

        var cashAccountId = accountMap.GetValueOrDefault("1010");
        var receivableAccountId = accountMap.GetValueOrDefault("1100");
        var inventoryAccountId = accountMap.GetValueOrDefault("1200");
        var payableAccountId = accountMap.GetValueOrDefault("2000");
        var salesAccountId = accountMap.GetValueOrDefault("4000");
        var serviceAccountId = accountMap.GetValueOrDefault("4100");
        var cogsAccountId = accountMap.GetValueOrDefault("5000");
        var rentAccountId = accountMap.GetValueOrDefault("6100");
        var utilitiesAccountId = accountMap.GetValueOrDefault("6200");
        var salariesAccountId = accountMap.GetValueOrDefault("6300");
        var marketingAccountId = accountMap.GetValueOrDefault("6600");
        var travelAccountId = accountMap.GetValueOrDefault("6700");
        var insuranceAccountId = accountMap.GetValueOrDefault("6800");
        var professionalAccountId = accountMap.GetValueOrDefault("6900");
        var bankChargesAccountId = accountMap.GetValueOrDefault("6500");
        var outputTaxAccountId = accountMap.GetValueOrDefault("2100");
        var inputTaxAccountId = accountMap.GetValueOrDefault("1300");

        var taxCode = new TaxCode
        {
            CompanyId = companyId,
            Code = "VAT15",
            Name = "VAT 15%",
            Kind = TaxKind.Vat,
            Rate = 15m,
            EffectiveFrom = new DateOnly(2024, 1, 1),
            InputAccountId = inputTaxAccountId,
            OutputAccountId = outputTaxAccountId
        };
        db.TaxCodes.Add(taxCode);
        await db.SaveChangesAsync(ct);
        var taxCodeId = taxCode.Id;

        var contacts = new List<Contact>();
        for (int i = 0; i < CustomerNames.Length; i++)
        {
            var contact = new Contact
            {
                CompanyId = companyId,
                Type = ContactType.Customer,
                Name = CustomerNames[i],
                Email = $"contact{i + 1}@{CustomerNames[i].ToLower().Replace(" ", "").Replace(",", "")}.com",
                Phone = $"+94 11 2{345678 + i:D6}",
                Address = $"{i + 100} Business Park, Colombo {i + 1}, Sri Lanka",
                TaxNumber = $"TAX{i + 1000:D4}",
                PaymentTerms = 30,
                CreditLimit = 5000000,
                Active = true
            };
            contacts.Add(contact);
        }

        for (int i = 0; i < SupplierNames.Length; i++)
        {
            var contact = new Contact
            {
                CompanyId = companyId,
                Type = ContactType.Supplier,
                Name = SupplierNames[i],
                Email = $"orders@{SupplierNames[i].ToLower().Replace(" ", "").Replace(".", "").Replace(",", "")}.com",
                Phone = $"+94 11 5{345678 + i:D6}",
                Address = $"{i + 200} Industrial Zone, Colombo {i + 13}, Sri Lanka",
                TaxNumber = $"TAX{i + 2000:D4}",
                PaymentTerms = 45,
                CreditLimit = 3000000,
                Active = true
            };
            contacts.Add(contact);
        }

        db.Contacts.AddRange(contacts);
        await db.SaveChangesAsync(ct);
        var contactMap = contacts.ToDictionary(c => c.Name, c => c.Id);

        var products = new List<Product>();
        for (int i = 0; i < ProductNames.Length; i++)
        {
            var (name, sellPrice, buyPrice) = ProductPriceData[i];
            var category = ProductCategories[i % ProductCategories.Length];
            var product = new Product
            {
                CompanyId = companyId,
                Sku = $"SKU-{1000 + i:D4}",
                Name = name,
                Category = category,
                Barcode = $"880{100000000 + i:D9}",
                Unit = category == "Services" ? "hr" : "unit",
                Tracked = category != "Services",
                SellPrice = Amount.Store(sellPrice),
                BuyPrice = Amount.Store(buyPrice),
                OnHand = category != "Services" ? 50m : 0m,
                StockValue = Amount.Store(buyPrice * 50m)
            };
            products.Add(product);
        }

        db.Products.AddRange(products);
        await db.SaveChangesAsync(ct);
        var productMap = products.ToDictionary(p => p.Name, p => p.Id);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var startOfYear = new DateOnly(today.Year, 1, 1);
        var periods = await db.Periods.Where(p => p.CompanyId == companyId && p.Start >= startOfYear).ToListAsync(ct);

        var random = new Random(42);
        var journals = new List<Journal>();
        var documents = new List<Document>();
        var payments = new List<Payment>();
        var journalId = 1;
        var docId = 1;
        var paymentId = 1;

        var customerIds = contacts.Where(c => c.Type == ContactType.Customer).Select(c => c.Id).ToList();
        var supplierIds = contacts.Where(c => c.Type == ContactType.Supplier).Select(c => c.Id).ToList();

        for (int month = 1; month <= today.Month; month++)
        {
            var monthStart = new DateOnly(today.Year, month, 1);
            var monthEnd = new DateOnly(today.Year, month, DateTime.DaysInMonth(today.Year, month));

            var invoicesThisMonth = random.Next(8, 15);
            for (int i = 0; i < invoicesThisMonth; i++)
            {
                var date = monthStart.AddDays(random.Next(0, (monthEnd.DayNumber - monthStart.DayNumber + 1)));
                var customerId = customerIds[random.Next(customerIds.Count)];
                var productCount = random.Next(1, 4);
                var lines = new List<DocumentLine>();
                long netTotal = 0;
                long taxTotal = 0;

                for (int j = 0; j < productCount; j++)
                {
                    var product = products[random.Next(products.Count)];
                    var qty = (decimal)random.Next(1, 10);
                    var unitPrice = product.SellPrice;
                    var lineNet = Amount.Store(qty * Amount.Read(unitPrice));
                    var lineTax = Amount.Store(Amount.Read(lineNet) * 0.15m);
                    netTotal += lineNet;
                    taxTotal += lineTax;

                    lines.Add(new DocumentLine
                    {
                        DocumentId = docId,
                        Description = product.Name,
                        AccountId = salesAccountId,
                        ProductId = product.Id,
                        TaxCodeId = taxCodeId,
                        Quantity = qty,
                        UnitPrice = unitPrice,
                        Discount = 0,
                        TaxInclusive = false,
                        Net = lineNet,
                        Tax = lineTax
                    });
                }

                var doc = new Document
                {
                    CompanyId = companyId,
                    Type = DocumentType.Invoice,
                    Status = DocumentStatus.Posted,
                    CashFlow = CashFlowClass.Operating,
                    Number = $"INV-{today.Year}{month:D2}-{docId:D4}",
                    Date = date,
                    DueDate = date.AddDays(30),
                    BranchId = branch.Id,
                    ContactId = customerId,
                    CashAccountId = cashAccountId,
                    Net = netTotal,
                    Tax = taxTotal,
                    Total = netTotal + taxTotal,
                    Paid = 0,
                    Credited = 0,
                    Lines = lines
                };
                documents.Add(doc);
                docId++;

                var journal = new Journal
                {
                    CompanyId = companyId,
                    Number = $"JNL-{today.Year}{month:D2}-{journalId:D4}",
                    Date = date,
                    Memo = $"Sales invoice {doc.Number}",
                    BranchId = branch.Id,
                    Status = JournalStatus.Posted,
                    CashFlow = CashFlowClass.Operating,
                    Source = "Document",
                    SourceId = docId - 1,
                    PostedAt = date.ToDateTime(TimeOnly.MinValue),
                    Lines =
                    [
                        new JournalLine { AccountId = receivableAccountId, Debit = netTotal + taxTotal, Credit = 0, Memo = doc.Number },
                        new JournalLine { AccountId = salesAccountId, Debit = 0, Credit = netTotal, Memo = doc.Number },
                        new JournalLine { AccountId = outputTaxAccountId, Debit = 0, Credit = taxTotal, Memo = doc.Number }
                    ]
                };
                journals.Add(journal);
                journalId++;
            }

            var billsThisMonth = random.Next(5, 12);
            for (int i = 0; i < billsThisMonth; i++)
            {
                var date = monthStart.AddDays(random.Next(0, (monthEnd.DayNumber - monthStart.DayNumber + 1)));
                var supplierId = supplierIds[random.Next(supplierIds.Count)];
                var productCount = random.Next(1, 3);
                var lines = new List<DocumentLine>();
                long netTotal = 0;
                long taxTotal = 0;

                for (int j = 0; j < productCount; j++)
                {
                    var product = products[random.Next(products.Count)];
                    var qty = (decimal)random.Next(5, 50);
                    var unitPrice = product.BuyPrice;
                    var lineNet = Amount.Store(qty * Amount.Read(unitPrice));
                    var lineTax = Amount.Store(Amount.Read(lineNet) * 0.15m);
                    netTotal += lineNet;
                    taxTotal += lineTax;

                    lines.Add(new DocumentLine
                    {
                        DocumentId = docId,
                        Description = product.Name,
                        AccountId = cogsAccountId,
                        ProductId = product.Id,
                        TaxCodeId = taxCodeId,
                        Quantity = qty,
                        UnitPrice = unitPrice,
                        Discount = 0,
                        TaxInclusive = false,
                        Net = lineNet,
                        Tax = lineTax
                    });
                }

                var doc = new Document
                {
                    CompanyId = companyId,
                    Type = DocumentType.Bill,
                    Status = DocumentStatus.Posted,
                    CashFlow = CashFlowClass.Operating,
                    Number = $"BILL-{today.Year}{month:D2}-{docId:D4}",
                    Date = date,
                    DueDate = date.AddDays(45),
                    BranchId = branch.Id,
                    ContactId = supplierId,
                    CashAccountId = cashAccountId,
                    Net = netTotal,
                    Tax = taxTotal,
                    Total = netTotal + taxTotal,
                    Paid = 0,
                    Credited = 0,
                    Lines = lines
                };
                documents.Add(doc);
                docId++;

                var journal = new Journal
                {
                    CompanyId = companyId,
                    Number = $"JNL-{today.Year}{month:D2}-{journalId:D4}",
                    Date = date,
                    Memo = $"Purchase bill {doc.Number}",
                    BranchId = branch.Id,
                    Status = JournalStatus.Posted,
                    CashFlow = CashFlowClass.Operating,
                    Source = "Document",
                    SourceId = docId - 1,
                    PostedAt = date.ToDateTime(TimeOnly.MinValue),
                    Lines =
                    [
                        new JournalLine { AccountId = cogsAccountId, Debit = netTotal, Credit = 0, Memo = doc.Number },
                        new JournalLine { AccountId = inputTaxAccountId, Debit = taxTotal, Credit = 0, Memo = doc.Number },
                        new JournalLine { AccountId = payableAccountId, Debit = 0, Credit = netTotal + taxTotal, Memo = doc.Number }
                    ]
                };
                journals.Add(journal);
                journalId++;
            }

            var expensesThisMonth = random.Next(3, 8);
            var expenseAccounts = new[] { rentAccountId, utilitiesAccountId, marketingAccountId, travelAccountId, insuranceAccountId, professionalAccountId, bankChargesAccountId };
            for (int i = 0; i < expensesThisMonth; i++)
            {
                var date = monthStart.AddDays(random.Next(0, (monthEnd.DayNumber - monthStart.DayNumber + 1)));
                var expenseAccountId = expenseAccounts[random.Next(expenseAccounts.Length)];
                var amount = Amount.Store((decimal)random.Next(5000, 150000) * 100m);

                var doc = new Document
                {
                    CompanyId = companyId,
                    Type = DocumentType.Expense,
                    Status = DocumentStatus.Posted,
                    CashFlow = CashFlowClass.Operating,
                    Number = $"EXP-{today.Year}{month:D2}-{docId:D4}",
                    Date = date,
                    DueDate = date,
                    BranchId = branch.Id,
                    ContactId = null,
                    CashAccountId = cashAccountId,
                    Net = amount,
                    Tax = 0,
                    Total = amount,
                    Paid = amount,
                    Credited = 0,
                    Lines =
                    [
                        new DocumentLine
                        {
                            DocumentId = docId,
                            Description = "Expense payment",
                            AccountId = expenseAccountId,
                            Quantity = 1,
                            UnitPrice = amount,
                            Net = amount,
                            Tax = 0,
                            Discount = 0,
                            TaxInclusive = false
                        }
                    ]
                };
                documents.Add(doc);
                docId++;

                var journal = new Journal
                {
                    CompanyId = companyId,
                    Number = $"JNL-{today.Year}{month:D2}-{journalId:D4}",
                    Date = date,
                    Memo = $"Expense {doc.Number}",
                    BranchId = branch.Id,
                    Status = JournalStatus.Posted,
                    CashFlow = CashFlowClass.Operating,
                    Source = "Document",
                    SourceId = docId - 1,
                    PostedAt = date.ToDateTime(TimeOnly.MinValue),
                    Lines =
                    [
                        new JournalLine { AccountId = expenseAccountId, Debit = amount, Credit = 0, Memo = doc.Number },
                        new JournalLine { AccountId = cashAccountId, Debit = 0, Credit = amount, Memo = doc.Number }
                    ]
                };
                journals.Add(journal);
                journalId++;
            }

            var paymentsThisMonth = random.Next(5, 10);
            for (int i = 0; i < paymentsThisMonth; i++)
            {
                var date = monthStart.AddDays(random.Next(0, (monthEnd.DayNumber - monthStart.DayNumber + 1)));
                var isReceipt = random.Next(2) == 0;
                var contactId = isReceipt ? customerIds[random.Next(customerIds.Count)] : supplierIds[random.Next(supplierIds.Count)];
                var amount = Amount.Store((decimal)random.Next(10000, 500000) * 100m);

                var payment = new Payment
                {
                    CompanyId = companyId,
                    Number = $"PMT-{today.Year}{month:D2}-{paymentId:D4}",
                    Key = Guid.NewGuid().ToString("N")[..16],
                    Date = date,
                    ContactId = contactId,
                    CashAccountId = cashAccountId,
                    JournalId = journalId,
                    Method = "Bank Transfer",
                    Reference = $"Payment {paymentId}",
                    Total = amount,
                    Allocations = []
                };
                payments.Add(payment);

                var journal = new Journal
                {
                    CompanyId = companyId,
                    Number = $"JNL-{today.Year}{month:D2}-{journalId:D4}",
                    Date = date,
                    Memo = $"Payment {payment.Number}",
                    BranchId = branch.Id,
                    Status = JournalStatus.Posted,
                    CashFlow = CashFlowClass.Operating,
                    Source = "Payment",
                    SourceId = paymentId,
                    PostedAt = date.ToDateTime(TimeOnly.MinValue),
                    Lines = isReceipt
                        ? [
                            new JournalLine { AccountId = cashAccountId, Debit = amount, Credit = 0, Memo = payment.Number },
                            new JournalLine { AccountId = receivableAccountId, Debit = 0, Credit = amount, Memo = payment.Number }
                        ]
                        : [
                            new JournalLine { AccountId = payableAccountId, Debit = amount, Credit = 0, Memo = payment.Number },
                            new JournalLine { AccountId = cashAccountId, Debit = 0, Credit = amount, Memo = payment.Number }
                        ]
                };
                journals.Add(journal);
                journalId++;
                paymentId++;
            }
        }

        db.Journals.AddRange(journals);
        await db.SaveChangesAsync(ct);

        foreach (var doc in documents)
        {
            if (doc.Lines != null)
            {
                foreach (var line in doc.Lines)
                {
                    line.DocumentId = doc.Id;
                }
            }
        }
        db.Documents.AddRange(documents);
        await db.SaveChangesAsync(ct);

        foreach (var payment in payments)
        {
            payment.JournalId = payment.JournalId;
        }
        db.Payments.AddRange(payments);
        await db.SaveChangesAsync(ct);

        var stockMovements = new List<StockMovement>();
        var trackedProducts = products.Where(p => p.Tracked).ToList();
        foreach (var product in trackedProducts)
        {
            var receiptCount = random.Next(3, 8);
            for (int i = 0; i < receiptCount; i++)
            {
                var date = new DateOnly(today.Year, random.Next(1, today.Month + 1), random.Next(1, 28));
                var qty = (decimal)random.Next(10, 100);
                var cost = product.BuyPrice;

                var journal = journals.FirstOrDefault(j => j.Lines.Any(l => l.AccountId == cogsAccountId));
                var journalIdForStock = journal?.Id ?? journals.First().Id;

                stockMovements.Add(new StockMovement
                {
                    CompanyId = companyId,
                    ProductId = product.Id,
                    JournalId = journalIdForStock,
                    Date = date,
                    Kind = StockKind.Receipt,
                    Quantity = qty,
                    Cost = Amount.Store(qty * Amount.Read(cost)),
                    RemainingQuantity = product.OnHand,
                    RemainingCost = product.StockValue
                });
            }
        }
        db.StockMovements.AddRange(stockMovements);
        await db.SaveChangesAsync(ct);

        var fixedAssets = new List<FixedAsset>
        {
            new FixedAsset
            {
                CompanyId = companyId,
                Name = "Office Building",
                Category = "Property",
                Acquired = new DateOnly(2023, 1, 15),
                Cost = Amount.Store(25000000m),
                Residual = Amount.Store(2500000m),
                UsefulMonths = 480,
                Method = DepreciationMethod.StraightLine,
                AnnualRate = 2.5m,
                BranchId = branch.Id,
                AcquisitionJournalId = journals.First(j => j.Memo.Contains("Office Building") || j.Memo.Contains("Building")).Id,
                Accumulated = Amount.Store(1250000m)
            },
            new FixedAsset
            {
                CompanyId = companyId,
                Name = "Delivery Vehicle",
                Category = "Vehicles",
                Acquired = new DateOnly(2023, 6, 1),
                Cost = Amount.Store(8500000m),
                Residual = Amount.Store(850000m),
                UsefulMonths = 60,
                Method = DepreciationMethod.ReducingBalance,
                AnnualRate = 20m,
                BranchId = branch.Id,
                AcquisitionJournalId = journals.First(j => j.Memo.Contains("Vehicle") || j.Memo.Contains("Delivery")).Id,
                Accumulated = Amount.Store(1700000m)
            },
            new FixedAsset
            {
                CompanyId = companyId,
                Name = "Computer Equipment",
                Category = "Equipment",
                Acquired = new DateOnly(2024, 1, 10),
                Cost = Amount.Store(3200000m),
                Residual = Amount.Store(160000m),
                UsefulMonths = 36,
                Method = DepreciationMethod.StraightLine,
                AnnualRate = 33.33m,
                BranchId = branch.Id,
                AcquisitionJournalId = journals.First(j => j.Memo.Contains("Equipment") || j.Memo.Contains("Computer")).Id,
                Accumulated = Amount.Store(533000m)
            }
        };
        db.FixedAssets.AddRange(fixedAssets);
        await db.SaveChangesAsync(ct);

        var budgets = new List<Budget>();
        var expenseAccountIds = new[] { rentAccountId, utilitiesAccountId, salariesAccountId, marketingAccountId, travelAccountId, insuranceAccountId, professionalAccountId, bankChargesAccountId };
        foreach (var accountId in expenseAccountIds.Where(id => id > 0))
        {
            for (int month = 1; month <= 12; month++)
            {
                var amount = Amount.Store((decimal)random.Next(50000, 500000) * 100m);
                budgets.Add(new Budget
                {
                    CompanyId = companyId,
                    AccountId = accountId,
                    Month = new DateOnly(today.Year, month, 1),
                    Amount = amount
                });
            }
        }
        db.Budgets.AddRange(budgets);
        await db.SaveChangesAsync(ct);

        var recurringExpenses = new List<RecurringExpense>
        {
            new RecurringExpense
            {
                CompanyId = companyId,
                NextDate = new DateOnly(today.Year, today.Month + 1, 1),
                IntervalMonths = 1,
                Name = "Monthly Rent",
                Template = $"AccountId:{rentAccountId},Amount:5000000,Description:Office rent",
                Active = true
            },
            new RecurringExpense
            {
                CompanyId = companyId,
                NextDate = new DateOnly(today.Year, today.Month + 1, 5),
                IntervalMonths = 1,
                Name = "Internet & Phone",
                Template = $"AccountId:{utilitiesAccountId},Amount:450000,Description:Internet and phone bills",
                Active = true
            },
            new RecurringExpense
            {
                CompanyId = companyId,
                NextDate = new DateOnly(today.Year, today.Month + 1, 10),
                IntervalMonths = 1,
                Name = "Insurance Premium",
                Template = $"AccountId:{insuranceAccountId},Amount:1250000,Description:Business insurance",
                Active = true
            }
        };
        db.RecurringExpenses.AddRange(recurringExpenses);
        await db.SaveChangesAsync(ct);

        db.Audit.Add(new AuditEvent
        {
            CompanyId = companyId,
            Timestamp = DateTime.UtcNow,
            Action = "Seeded",
            Entity = "MockData",
            EntityId = 0,
            After = "Mock data seeded for demonstration"
        });
        await db.SaveChangesAsync(ct);
    }
}