using AccountingSystem.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AccountingSystem.API;

internal sealed class DesignFactory : IDesignTimeDbContextFactory<BooksDb>
{
    public BooksDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<BooksDb>().UseSqlite("Data Source=ledger.sqlite").Options);
}
