using AccountingSystem.Domain;
using AccountingSystem.Infrastructure;
using Microsoft.EntityFrameworkCore;

internal sealed class LocalMaintenance(IServiceScopeFactory scopes, LocalBackup backup, ILogger<LocalMaintenance> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            try
            {
                await backup.SaveDaily(today, stoppingToken);
                await GenerateDueDrafts(today, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(error, "Local maintenance will retry on its next run.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task GenerateDueDrafts(DateOnly today, CancellationToken ct)
    {
        await using var lookup = scopes.CreateAsyncScope();
        var db = lookup.ServiceProvider.GetRequiredService<BooksDb>();
        var due = await db.RecurringExpenses.AsNoTracking().Where(row => row.Active && row.NextDate <= today)
            .Select(row => new { row.CompanyId, row.Id }).ToListAsync(ct);
        foreach (var item in due)
        {
            await using var scope = scopes.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<BookService>().GenerateRecurring(item.CompanyId, item.Id, today, ct);
            }
            catch (BusinessRuleException error)
            {
                logger.LogWarning("Schedule {ScheduleId} needs review. {Reason}", item.Id, error.Message);
            }
        }
    }
}
