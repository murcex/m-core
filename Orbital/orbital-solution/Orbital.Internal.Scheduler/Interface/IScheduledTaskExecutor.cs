using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Scheduler.Interface;

public interface IScheduledTaskExecutor
{
    Task ExecuteAsync(ScheduledTaskDefinition definition, CancellationToken cancellationToken);
}
