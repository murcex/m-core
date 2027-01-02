using System.Globalization;
using Implements.Configuration;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Service;

public sealed class TaskDefinitionLoader
{
    private static readonly IReadOnlyDictionary<string, TimeSpan> SupportedCycles =
        new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase)
        {
            ["1m"] = TimeSpan.FromMinutes(1),
            ["10m"] = TimeSpan.FromMinutes(10),
            ["15m"] = TimeSpan.FromMinutes(15),
            ["30m"] = TimeSpan.FromMinutes(30),
            ["1h"] = TimeSpan.FromHours(1)
        };

    public IReadOnlyList<ScheduledTaskDefinition> Load(
        string tasksDirectory,
        ModuleCatalog modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        if (!Directory.Exists(tasksDirectory))
        {
            throw new InvalidOperationException(
                $"Tasks directory '{tasksDirectory}' does not exist.");
        }

        var definitions = new List<ScheduledTaskDefinition>();
        var sourceFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(tasksDirectory, "*.ini")
                     .OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                using var utility = new ConfigurationUtility();
                var configuration = utility.Deserialize(File.ReadAllLines(path).ToList());
                if (configuration.Count != 1)
                {
                    throw new InvalidOperationException(
                        "Each task file must contain exactly one section.");
                }

                var section = configuration.Single();
                var taskId = section.Key;
                if (string.IsNullOrWhiteSpace(taskId))
                {
                    throw new InvalidOperationException("The task ID cannot be empty.");
                }

                if (!sourceFiles.TryAdd(taskId, path))
                {
                    throw new InvalidOperationException(
                        $"Task ID '{taskId}' is duplicated in '{sourceFiles[taskId]}' " +
                        $"and '{path}'.");
                }

                var values = section.Value;
                if (!values.TryGetValue("module", out var module) ||
                    string.IsNullOrWhiteSpace(module))
                {
                    throw new InvalidOperationException(
                        $"Task '{taskId}' is missing module.");
                }

                var hasCycle = values.TryGetValue("cycle", out var cycle) &&
                    !string.IsNullOrWhiteSpace(cycle);
                var hasDaily = values.TryGetValue("at_utc", out var atUtc) &&
                    !string.IsNullOrWhiteSpace(atUtc);

                if (hasCycle == hasDaily)
                {
                    throw new InvalidOperationException(
                        $"Task '{taskId}' must define exactly one of cycle or at_utc.");
                }

                var definition = hasCycle
                    ? new ScheduledTaskDefinition(
                        taskId,
                        module,
                        ParseCycle(cycle!, taskId))
                    : new ScheduledTaskDefinition(
                        taskId,
                        module,
                        DailyUtcTime: DailyTime(atUtc!, taskId));

                modules.Resolve(module, taskId);
                definitions.Add(definition);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                throw new InvalidOperationException(
                    $"Task file '{path}' is invalid: {exception.Message}",
                    exception);
            }
        }

        try
        {
            return TaskDefinitionValidator.Validate(definitions);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Task definitions in '{tasksDirectory}' are invalid: {exception.Message}",
                exception);
        }
    }

    private static TimeSpan ParseCycle(string value, string taskId)
    {
        if (!SupportedCycles.TryGetValue(value.Trim(), out var cycle))
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' uses unsupported cycle '{value}'. " +
                "Supported cycles are 1m, 10m, 15m, 30m, and 1h.");
        }

        return cycle;
    }

    private static TimeOnly DailyTime(string value, string taskId)
    {
        if (!TimeOnly.TryParseExact(
                value.Trim(),
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var time))
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' has invalid at_utc '{value}'. " +
                "Use UTC time in HH:mm format.");
        }

        return time;
    }
}
