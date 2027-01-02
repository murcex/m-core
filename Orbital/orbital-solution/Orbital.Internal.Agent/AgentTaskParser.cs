using System.Globalization;
using Implements.Configuration;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Agent;

internal static class AgentTaskParser
{
    private static readonly IReadOnlyDictionary<string, TimeSpan> SupportedCycles =
        new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase)
        {
            ["1m"] = TimeSpan.FromMinutes(1),
            ["5m"] = TimeSpan.FromMinutes(5),
            ["10m"] = TimeSpan.FromMinutes(10),
            ["15m"] = TimeSpan.FromMinutes(15),
            ["30m"] = TimeSpan.FromMinutes(30),
            ["1h"] = TimeSpan.FromHours(1)
        };

    public static ScheduledTaskDefinition Parse(
        string taskId,
        string moduleId,
        byte[] content)
    {
        using var utility = new ConfigurationUtility();
        var configuration = utility.Deserialize(
            System.Text.Encoding.UTF8.GetString(content));
        if (configuration.Count != 1)
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' must contain exactly one section.");
        }

        var section = configuration.Single();
        if (!string.Equals(section.Key, taskId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Task manifest ID '{taskId}' does not match its INI section.");
        }

        if (!section.Value.TryGetValue("module", out var taskModule) ||
            !string.Equals(taskModule, moduleId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' does not reference module '{moduleId}'.");
        }

        var hasCycle = section.Value.TryGetValue("cycle", out var cycle) &&
            !string.IsNullOrWhiteSpace(cycle);
        var hasDaily = section.Value.TryGetValue("at_utc", out var atUtc) &&
            !string.IsNullOrWhiteSpace(atUtc);
        if (hasCycle == hasDaily)
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' must define exactly one schedule.");
        }

        var arguments = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var entry in section.Value)
        {
            const string prefix = "argument.";
            if (!entry.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = entry.Key[prefix.Length..].Trim();
            if (string.IsNullOrWhiteSpace(name) ||
                name.Any(character =>
                    !char.IsLetterOrDigit(character) &&
                    character is not '_' and not '-'))
            {
                throw new InvalidOperationException(
                    $"Task '{taskId}' has invalid argument name '{entry.Key}'.");
            }

            if (!arguments.TryAdd(name, entry.Value))
            {
                throw new InvalidOperationException(
                    $"Task '{taskId}' defines duplicate argument '{name}'.");
            }
        }

        var definition = hasCycle
            ? new ScheduledTaskDefinition(
                taskId,
                moduleId,
                ParseCycle(cycle!, taskId),
                Arguments: arguments)
            : new ScheduledTaskDefinition(
                taskId,
                moduleId,
                DailyUtcTime: DailyTime(atUtc!, taskId),
                Arguments: arguments);
        return TaskDefinitionValidator.Validate([definition]).Single();
    }

    private static TimeSpan ParseCycle(string value, string taskId)
    {
        if (!SupportedCycles.TryGetValue(value.Trim(), out var cycle))
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' uses unsupported cycle '{value}'.");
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
                $"Task '{taskId}' has invalid at_utc '{value}'.");
        }

        return time;
    }
}
