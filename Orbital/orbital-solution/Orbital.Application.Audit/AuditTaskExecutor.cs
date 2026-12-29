using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Audit;

public sealed class AuditTaskExecutor : IScheduledTaskExecutor
{
    private readonly Action<string> _writeConsole;

    public AuditTaskExecutor(Action<string>? writeConsole = null)
    {
        _writeConsole = writeConsole ?? Console.WriteLine;
    }

    public async Task ExecuteAsync(
        ScheduledTaskDefinition definition,
        CancellationToken cancellationToken)
    {
        _writeConsole($"[EXECUTOR] started task={definition.Id}");

        if (string.Equals(definition.Id, "failing-task", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Intentional Audit failure.");
        }

        var duration = string.Equals(
            definition.Id,
            "slow-task",
            StringComparison.OrdinalIgnoreCase)
            ? TimeSpan.FromSeconds(3)
            : TimeSpan.FromMilliseconds(500);

        await Task.Delay(duration, cancellationToken).ConfigureAwait(false);
        _writeConsole($"[EXECUTOR] completed task={definition.Id}");
    }
}
