namespace Murcex.Orbital.Scheduler.Models;

public sealed record ScheduledTaskDefinition(
    string? Id,
    string? ModuleReference,
    TimeSpan? Interval = null,
    TimeOnly? DailyUtcTime = null,
    IReadOnlyDictionary<string, string>? Arguments = null);
