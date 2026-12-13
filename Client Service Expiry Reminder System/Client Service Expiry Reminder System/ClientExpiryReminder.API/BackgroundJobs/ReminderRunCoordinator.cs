using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services;

namespace ClientExpiryReminder.API.BackgroundJobs;

/// <summary>
/// Singleton that lets only one reminder pass or retry sweep run at a time in this process
/// (the daily job and "Run now" share it), and remembers the last result for the Settings page.
/// Across processes (e.g. an IIS overlapping recycle) the unique index on NotificationLogs is the guard.
/// </summary>
public sealed class ReminderRunCoordinator(IServiceScopeFactory scopeFactory, IClock clock)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ReminderRunResultDto? LastRun { get; private set; }

    /// <summary>
    /// Runs a reminder pass in its own DI scope. Returns null when another pass or sweep is already
    /// running and <paramref name="waitIfBusy"/> is false.
    /// </summary>
    public async Task<ReminderRunResultDto?> RunAsync(ReminderTrigger trigger, bool waitIfBusy, CancellationToken cancellationToken)
    {
        if (!await EnterAsync(waitIfBusy, cancellationToken))
            return null;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<IReminderService>().RunAsync(trigger, cancellationToken);
            LastRun = result;
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastRun = new ReminderRunResultDto
            {
                Trigger = trigger.ToString(),
                RunDate = clock.Today,
                StartedAt = clock.UtcNow,
                FinishedAt = clock.UtcNow,
                Error = ex.Message
            };
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Runs a retry sweep; skipped (null) when a pass is running.</summary>
    public async Task<RetrySweepResult?> RetryFailedAsync(CancellationToken cancellationToken)
    {
        if (!await EnterAsync(waitIfBusy: false, cancellationToken))
            return null;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IReminderService>().RetryFailedAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private Task<bool> EnterAsync(bool waitIfBusy, CancellationToken cancellationToken) =>
        waitIfBusy
            ? _gate.WaitAsync(TimeSpan.FromMinutes(5), cancellationToken)
            : _gate.WaitAsync(TimeSpan.Zero, cancellationToken);
}
