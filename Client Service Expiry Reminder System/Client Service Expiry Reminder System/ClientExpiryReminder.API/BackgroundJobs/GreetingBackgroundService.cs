using ClientExpiryReminder.API.Services;

namespace ClientExpiryReminder.API.BackgroundJobs;

/// <summary>Wakes <see cref="GreetingBackgroundService"/> as soon as someone presses Send, instead of on its next check.</summary>
public sealed class GreetingQueueSignal : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Wake()
    {
        try { _signal.Release(); }
        catch (SemaphoreFullException) { /* already awake */ }
    }

    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);

    public void Dispose() => _signal.Dispose();
}

/// <summary>
/// Sends greeting emails one at a time, so a long client list never holds up the page, and queues automatic
/// greetings on their date. Every error is caught and logged so the service keeps running.
/// </summary>
public sealed class GreetingBackgroundService(
    GreetingQueueSignal signal,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<GreetingBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ErrorBackoff = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let start-up (migrations, first requests) settle before the first check.
            await Task.Delay(TimeSpan.FromSeconds(10), timeProvider, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                var wait = CheckInterval;
                try
                {
                    await InScopeAsync(async s => { await s.CloseInterruptedAsync(stoppingToken); return true; });
                    await InScopeAsync(async s => { await s.QueueDueAsync(stoppingToken); return true; });
                    while (await InScopeAsync(s => s.SendNextAsync(stoppingToken)))
                    {
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    wait = ErrorBackoff;
                    logger.LogError(ex, "Greeting check failed; it will try again in {Minutes} minutes", wait.TotalMinutes);
                }
                await signal.WaitAsync(wait, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary>A fresh database context for each step, so one failure never affects the next email.</summary>
    private async Task<bool> InScopeAsync(Func<IGreetingDeliveryService, Task<bool>> step)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<IGreetingDeliveryService>());
    }
}
