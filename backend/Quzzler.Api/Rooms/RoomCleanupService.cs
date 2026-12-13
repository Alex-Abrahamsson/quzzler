using Quzzler.Api.Firebase;

namespace Quzzler.Api.Rooms;

// Deletes abandoned rooms so the database does not grow forever.
public sealed class RoomCleanupService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<RoomCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(configuration.GetValue("RoomCleanup:IntervalMinutes", 30));
        var maxAge = TimeSpan.FromHours(configuration.GetValue("RoomCleanup:MaxAgeHours", 6));

        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await CleanupAsync(maxAge, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Room cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CleanupAsync(TimeSpan maxAge, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<RealtimeDatabaseClient>();
        var cutoff = DateTimeOffset.UtcNow.Subtract(maxAge).ToUnixTimeMilliseconds();

        var roomCodes = await database.GetKeysAsync("rooms", ct);
        var secretCodes = await database.GetKeysAsync("roomSecrets", ct);
        var updates = new Dictionary<string, object?>();
        var removed = 0;

        foreach (var code in roomCodes)
        {
            var createdAt = await database.GetAsync<long?>($"rooms/{code}/createdAt", ct);
            if (createdAt is null || createdAt < cutoff)
            {
                updates[$"rooms/{code}"] = null;
                updates[$"roomSecrets/{code}"] = null;
                removed++;
            }
        }

        // Secrets left behind without a public room.
        foreach (var code in secretCodes.Except(roomCodes))
        {
            updates[$"roomSecrets/{code}"] = null;
            removed++;
        }

        if (updates.Count > 0)
        {
            await database.UpdateAsync("", updates, ct);
        }

        logger.LogInformation(
            "Room cleanup removed {Count} room(s) older than {Hours} h",
            removed,
            maxAge.TotalHours);
    }
}
