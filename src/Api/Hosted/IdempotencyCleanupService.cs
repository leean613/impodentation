using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Hosted;

public class IdempotencyCleanupService : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<IdempotencyCleanupService> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromHours(6);

    public IdempotencyCleanupService(IServiceProvider sp, ILogger<IdempotencyCleanupService> logger)
    {
        _sp = sp;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = DateTime.UtcNow;
                var expired = db.IdempotencyRecords.Where(r => r.ExpiresAt <= now);
                var count = await expired.CountAsync(stoppingToken);
                if (count > 0)
                {
                    db.IdempotencyRecords.RemoveRange(expired);
                    await db.SaveChangesAsync(stoppingToken);
                    _logger.LogInformation("Cleaned up {count} idempotency records", count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cleaning idempotency records");
            }

            await Task.Delay(_interval, stoppingToken);
        }
    }
}
