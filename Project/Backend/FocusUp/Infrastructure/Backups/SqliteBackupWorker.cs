namespace FocusUp.Infrastructure.Backups;

/// <summary>Schedules verified snapshots without starting any external service.</summary>
public sealed class SqliteBackupWorker(SqliteBackupStore store, TimeProvider time,
    ILogger<SqliteBackupWorker> logger) : BackgroundService
{
    // Check every 15 minutes; begin the next attempt before the 24-hour RPO target.
    private static readonly TimeSpan Interval = TimeSpan.FromHours(23);
    private static readonly TimeSpan Poll = TimeSpan.FromMinutes(15);
    private static readonly Action<ILogger, DateTimeOffset, Exception?> BackupCreated =
        LoggerMessage.Define<DateTimeOffset>(LogLevel.Information, new EventId(0),
            "FocusUp SQLite encrypted backup created and restored successfully at {CapturedUtc}.");
    private static readonly Action<ILogger, int, Exception?> RetentionCompleted =
        LoggerMessage.Define<int>(LogLevel.Information, new EventId(0),
            "SQLite backup retention removed {ExpiredCount} expired files.");
    private DateTimeOffset? _lastVerified;

    public static bool IsDue(DateTimeOffset? previous, DateTimeOffset now) =>
        previous is null || previous > now || now - previous >= Interval;

    public bool CheckOnce(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var now = time.GetUtcNow();
        if (_lastVerified is null)
            RecoverPreviousVerification(now, token);

        if (!IsDue(_lastVerified, now))
            return false;

        var result = store.Create(now, token: token);
        _lastVerified = result.Artifact.CapturedAt;
        BackupCreated(logger, result.Artifact.CapturedAt, null);
        if (!result.RetentionSucceeded)
            logger.LogError("SQLite backup retention cleanup failed; investigate protected backup storage.");
        else
            RetentionCompleted(logger, result.ExpiredFilesRemoved, null);
        return true;
    }

    private void RecoverPreviousVerification(DateTimeOffset now, CancellationToken token)
    {
        var latest = store.LatestAt(now);
        if (latest is null || IsDue(latest.CapturedAt, now))
            return;
        try
        {
            store.Verify(latest, token);
            _lastVerified = latest.CapturedAt;
            logger.LogInformation("Recent SQLite backup successfully restored and checked at startup.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogWarning("Recent SQLite backup verification failed ({ErrorType}); creating a fresh backup.",
                exception.GetType().Name);
        }
    }

    protected override async System.Threading.Tasks.Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                CheckOnce(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                // Do not expose connection strings, file paths, keys or query data.
                // The live database remains available and the next check retries.
                logger.LogError("SQLite backup attempt failed ({ErrorType}); investigate immediately.",
                    exception.GetType().Name);
            }
            await System.Threading.Tasks.Task.Delay(Poll, stoppingToken);
        }
    }
}
