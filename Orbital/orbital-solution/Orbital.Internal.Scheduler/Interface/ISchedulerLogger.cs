using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Scheduler.Interface;

public interface ISchedulerLogger
{
    void Log(SchedulerLogEvent logEvent);
}
