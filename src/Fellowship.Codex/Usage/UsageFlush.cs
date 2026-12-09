namespace Fellowship.Codex.Usage;

/// <summary>
/// Writes the counts and the running minute's server peaks to SQLite every ten seconds, and deletes
/// counts past the retention each day. A killed process loses ten seconds at most. Each start is a row,
/// and a clean stop closes it, so a row with no stop and no process alive is a killed process.
/// </summary>
public sealed class UsageFlush(
    UsageCounter counter,
    UsageStore store,
    UsageSettings settings,
    ServerWatch server,
    TimeProvider time,
    ILogger<UsageFlush> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan PruneInterval = TimeSpan.FromDays(1);

    // Hourly counts are kept for the 24-hour and 7-day ranges, and the longer ranges read by day.
    private static readonly TimeSpan RollupAge = TimeSpan.FromDays(30);

    // Per-minute rows serve the last-hour and last-day charts alone.
    private static readonly TimeSpan MinuteAge = TimeSpan.FromDays(2);

    private DateTimeOffset pruned = DateTimeOffset.MinValue;

    private readonly long started = time.GetUtcNow().ToUnixTimeSeconds();

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        store.Started(started);

        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken)) Tick();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        Flush();
        store.Stopped(started, time.GetUtcNow().ToUnixTimeSeconds());
    }

    private void Tick()
    {
        Flush();
        Sample();

        var now = time.GetUtcNow();

        if (now - pruned < PruneInterval) return;

        pruned = now;

        try
        {
            store.Prune(
                now - TimeSpan.FromDays(settings.RetentionDays), now - RollupAge, now - MinuteAge,
                now - TimeSpan.FromDays(UsageRanges.LogDays));
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Pruning the usage counts failed.");
        }
    }

    private void Sample()
    {
        try
        {
            foreach (var sample in server.Tick()) store.Write(sample);

            store.Seen(started, time.GetUtcNow().ToUnixTimeSeconds());
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Writing the server sample failed.");
        }
    }

    private void Flush()
    {
        var batch = counter.Drain();

        if (batch.Unlogged > 0)
        {
            logger.LogWarning("{Unlogged} requests past the request log's capacity of {Capacity} were counted and not logged.",
                batch.Unlogged, UsageCounter.LogCapacity);
        }

        try
        {
            store.Write(batch);
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Writing {Requests} usage rows failed.", batch.Requests.Count);
        }
    }
}
