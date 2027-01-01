namespace Murcex.Orbital.Scheduler.Models;

public static class TaskDefinitionValidator
{
    private static readonly HashSet<TimeSpan> SupportedIntervals =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1)
    ];

    public static IReadOnlyList<ScheduledTaskDefinition> Validate(
        IEnumerable<ScheduledTaskDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var materialized = definitions.ToArray();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var definition in materialized)
        {
            if (string.IsNullOrWhiteSpace(definition.Id))
            {
                throw new ArgumentException("A task ID is required.", nameof(definitions));
            }

            if (!ids.Add(definition.Id))
            {
                throw new ArgumentException(
                    $"Task ID '{definition.Id}' is duplicated.",
                    nameof(definitions));
            }

            if (string.IsNullOrWhiteSpace(definition.ModuleReference))
            {
                throw new ArgumentException(
                    $"Task '{definition.Id}' requires a module reference.",
                    nameof(definitions));
            }

            var hasInterval = definition.Interval.HasValue;
            var hasDailyTime = definition.DailyUtcTime.HasValue;

            if (hasInterval == hasDailyTime)
            {
                throw new ArgumentException(
                    $"Task '{definition.Id}' must define exactly one schedule.",
                    nameof(definitions));
            }

            if (hasInterval && !SupportedIntervals.Contains(definition.Interval!.Value))
            {
                throw new ArgumentException(
                    $"Task '{definition.Id}' uses an unsupported interval.",
                    nameof(definitions));
            }

            if (hasDailyTime &&
                definition.DailyUtcTime!.Value.Ticks % TimeSpan.TicksPerMinute != 0)
            {
                throw new ArgumentException(
                    $"Task '{definition.Id}' must use whole-minute daily precision.",
                    nameof(definitions));
            }
        }

        return materialized;
    }
}
