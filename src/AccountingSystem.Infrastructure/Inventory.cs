using AccountingSystem.Application;
using AccountingSystem.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccountingSystem.Infrastructure;

public sealed partial class BookService
{
    public async Task<Product> AddProduct(int company, NewProduct input, CancellationToken ct)
    {
        await Company(company, ct);
        Check(input.SellPrice >= 0 && input.BuyPrice >= 0, "Prices cannot be negative.");
        return await Create(new Product
        {
            CompanyId = company, Sku = Clean(input.Sku, "SKU", 50).ToUpperInvariant(), Name = Clean(input.Name, "Item name"),
            Category = Optional(input.Category), Barcode = Optional(input.Barcode), Unit = Clean(input.Unit, "Unit", 30),
            Tracked = input.Tracked, SellPrice = Amount.Store(input.SellPrice), BuyPrice = Amount.Store(input.BuyPrice)
        }, ct);
    }

    public async Task<StockMovement> AdjustStock(int company, StockInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var settings = await Company(company, ct);
        var product = await Record<Product>(company, input.ProductId, ct);
        var inventory = await Control(company, AccountRole.Inventory, ct);
        var offset = await Record<Account>(company, input.OffsetAccountId, ct);
        Check(offset.Active && offset.Role is AccountRole.General or AccountRole.CostOfSales, "Choose an eligible stock offset account.");
        Check(input.Quantity is > 0 and <= 1_000_000 && input.UnitCost >= 0 && Enum.IsDefined(input.Kind), "Enter valid stock adjustments.");
        var cost = input.Kind == StockKind.Receipt ? Amount.Store(input.Quantity * Amount.Read(Amount.Store(input.UnitCost))) : 0;
        var movement = await MoveStock(settings, product, input.Date, input.Kind, input.Quantity, cost, ct);
        Check(movement.Cost > 0, "Manual adjustments require a nonzero stock value.");
        var lines = new List<JournalLine>();
        var net = input.Kind == StockKind.Receipt ? movement.Cost : -movement.Cost;
        AddSigned(lines, inventory.Id, net);
        AddSigned(lines, offset.Id, -net);
        var journal = await Post(company, input.Date, input.BranchId, Clean(input.Memo, "Reason"), product.Sku,
            "Stock adjustment", null, lines, ct);
        movement.JournalId = journal.Id;
        db.StockMovements.Add(movement);
        await db.SaveChangesAsync(ct);
        Audit(company, "Posted", nameof(StockMovement), movement.Id, movement);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return movement;
    }

    private async Task<StockMovement> MoveStock(Company company, Product product, DateOnly date, StockKind kind,
        decimal quantity, long receiptCost, CancellationToken ct)
    {
        Check(product.Tracked, "Only tracked inventory items can move stock.");
        Check(!await Scope<StockMovement>(company.Id).AnyAsync(row => row.ProductId == product.Id && row.Date > date, ct),
            "Stock movements must be posted in date order for each product.");
        var movement = new StockMovement
        {
            CompanyId = company.Id, ProductId = product.Id, Date = date, Kind = kind, Quantity = quantity
        };
        if (kind == StockKind.Receipt)
        {
            movement.Cost = receiptCost;
            movement.RemainingCost = receiptCost;
            movement.RemainingQuantity = quantity;
            product.OnHand += quantity;
            product.StockValue += receiptCost;
            return movement;
        }
        Check(product.OnHand >= quantity, $"Insufficient stock for {product.Sku}.");
        if (company.InventoryMethod == InventoryMethod.WeightedAverage)
        {
            movement.Cost = Prorate(product.StockValue, quantity, product.OnHand);
        }
        else
        {
            var layers = await Scope<StockMovement>(company.Id).Where(row => row.ProductId == product.Id &&
                row.Kind == StockKind.Receipt && row.Date <= date).OrderBy(row => row.Date).ThenBy(row => row.Id).ToListAsync(ct);
            var outstanding = quantity;
            foreach (var layer in layers.Where(row => row.RemainingQuantity > 0))
            {
                var used = Math.Min(outstanding, layer.RemainingQuantity);
                var cost = Prorate(layer.RemainingCost, used, layer.RemainingQuantity);
                layer.RemainingQuantity -= used;
                layer.RemainingCost -= cost;
                movement.Cost += cost;
                outstanding -= used;
                if (outstanding == 0) break;
            }
            Check(outstanding == 0, "Inventory layers do not cover the issue.");
        }
        product.OnHand -= quantity;
        product.StockValue -= movement.Cost;
        return movement;
    }

    private static long Prorate(long cost, decimal used, decimal available) =>
        used == available ? cost : (long)decimal.Round(cost * used / available, 0, MidpointRounding.AwayFromZero);

    private async Task ReverseStock(int companyId, int originalJournalId, Journal reversal, CancellationToken ct)
    {
        var original = await Scope<StockMovement>(companyId).Where(row => row.JournalId == originalJournalId)
            .OrderByDescending(row => row.Id).ToListAsync(ct);
        if (original.Count == 0) return;
        var company = await Company(companyId, ct);
        foreach (var row in original)
        {
            var product = await Record<Product>(companyId, row.ProductId, ct);
            Check(!await Scope<StockMovement>(companyId).AnyAsync(move => move.ProductId == product.Id && move.Date > reversal.Date, ct),
                "Use a reversal date on or after the latest stock movement.");
            StockMovement result;
            if (row.Kind == StockKind.Issue)
            {
                result = await MoveStock(company, product, reversal.Date, StockKind.Receipt, row.Quantity, row.Cost, ct);
            }
            else
            {
                var canRemove = company.InventoryMethod == InventoryMethod.Fifo
                    ? row.RemainingQuantity == row.Quantity && row.RemainingCost == row.Cost
                    : !await Scope<StockMovement>(companyId).AnyAsync(move => move.ProductId == product.Id && move.Kind == StockKind.Issue &&
                        (move.Date > row.Date || move.Date == row.Date && move.Id > row.Id), ct);
                Check(canRemove && product.OnHand >= row.Quantity && product.StockValue >= row.Cost,
                    "This bill’s inventory has already been used. Its full reversal would misstate the inventory value.");
                row.RemainingQuantity = 0;
                row.RemainingCost = 0;
                product.OnHand -= row.Quantity;
                product.StockValue -= row.Cost;
                result = new StockMovement { CompanyId = companyId, ProductId = product.Id, Date = reversal.Date,
                    Kind = StockKind.Issue, Quantity = row.Quantity, Cost = row.Cost };
            }
            result.JournalId = reversal.Id;
            db.StockMovements.Add(result);
        }
    }
}
