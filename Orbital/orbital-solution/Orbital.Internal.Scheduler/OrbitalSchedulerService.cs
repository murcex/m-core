using Microsoft.Extensions.Hosting;

namespace Murcex.Orbital.Scheduler;

public sealed class OrbitalSchedulerService(
    OrbitalScheduler scheduler,
    TimeSpan pollingInterval) : BackgroundService
{
    private readonly OrbitalScheduler _scheduler =
        scheduler ?? throw new ArgumentNullException(nameof(scheduler));

    private readonly TimeSpan _pollingInterval =
        pollingInterval > TimeSpan.Zero
            ? pollingInterval
            : throw new ArgumentOutOfRangeException(nameof(pollingInterval));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _scheduler.CheckDueTasksAsync(stoppingToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(_pollingInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await _scheduler.CheckDueTasksAsync(stoppingToken).ConfigureAwait(false);
        }
    }
}
