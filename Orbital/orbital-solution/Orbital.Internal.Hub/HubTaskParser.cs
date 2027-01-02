using System.Globalization;
using Implements.Configuration;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Hub;

internal sealed record ParsedHubTask(
    string Id,
    string ModuleId,
    string RawFile,
    byte[] Content);

internal static class HubTaskParser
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

    public static ParsedHubTask Parse(string path, string moduleId)
    {
        var content = File.ReadAllBytes(path);
        using var utility = new ConfigurationUtility();
        var configuration = utility.Deserialize(File.ReadAllLines(path).ToList());
        if (configuration.Count != 1)
        {
            throw new InvalidOperationException(
                "Each task file must contain exactly one section.");
        }

        var section = configuration.Single();
        var taskId = section.Key.Trim();
        HubIdentifier.Require(taskId, "Task ID");

        if (!section.Value.TryGetValue("module", out var taskModule) ||
            string.IsNullOrWhiteSpace(taskModule) ||
            !string.Equals(taskModule.Trim(), moduleId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' must reference package module '{moduleId}'.");
        }

        var hasCycle = section.Value.TryGetValue("cycle", out var cycle) &&
            !string.IsNullOrWhiteSpace(cycle);
        var hasDaily = section.Value.TryGetValue("at_utc", out var atUtc) &&
            !string.IsNullOrWhiteSpace(atUtc);
        if (hasCycle == hasDaily)
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' must define exactly one of cycle or at_utc.");
        }

        var definition = hasCycle
            ? new ScheduledTaskDefinition(taskId, moduleId, ParseCycle(cycle!, taskId))
            : new ScheduledTaskDefinition(
                taskId,
                moduleId,
                DailyUtcTime: DailyTime(atUtc!, taskId));
        TaskDefinitionValidator.Validate([definition]);

        return new ParsedHubTask(taskId, moduleId, path, content);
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
                $"Task '{taskId}' has invalid at_utc '{value}'. Use HH:mm UTC format.");
        }

        return time;
    }
}
