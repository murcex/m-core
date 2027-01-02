namespace Murcex.Orbital.Scheduler.Models;

public enum SchedulerLogEventKind
{
    CycleSummary,
    Dispatch,
    SkippedOverlap,
    Completed,
    Failed,
    Cancelled
}

public sealed record SchedulerLogEvent(
    SchedulerLogEventKind Kind,
    string TaskId,
    string? Message = null,
    Exception? Exception = null);
