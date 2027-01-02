namespace Murcex.Orbital.DummyModule;

public sealed record DummyModuleArguments(
    string? TaskId,
    string? SensorId,
    string? Unit,
    int DurationSeconds,
    string StorageAction)
{
    public static DummyModuleArguments Default { get; } =
        new(null, null, null, 0, "append");

    public static DummyModuleArguments Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? taskId = Environment.GetEnvironmentVariable("ORBITAL_TASK_ID");
        string? sensorId = null;
        string? unit = null;
        var durationSeconds = 0;
        var storageAction = "append";

        for (var index = 0; index < args.Count; index++)
        {
            var name = args[index];
            if (!name.StartsWith("--", StringComparison.Ordinal) ||
                index + 1 >= args.Count)
            {
                throw new ArgumentException(
                    $"Argument '{name}' must be followed by a value.");
            }

            var value = args[++index];
            switch (name)
            {
                case "--task-id":
                    taskId = RequireValue(name, value);
                    break;
                case "--sensor-id":
                    sensorId = RequireValue(name, value);
                    break;
                case "--unit":
                    unit = RequireValue(name, value);
                    break;
                case "--duration-seconds":
                    if (!int.TryParse(value, out durationSeconds) ||
                        durationSeconds < 0)
                    {
                        throw new ArgumentException(
                            $"Argument '{name}' must be a non-negative integer.");
                    }

                    break;
                case "--storage-action":
                    storageAction = RequireValue(name, value).ToLowerInvariant();
                    if (storageAction is not ("append" or "write"))
                    {
                        throw new ArgumentException(
                            "Argument '--storage-action' must be 'append' or 'write'.");
                    }

                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{name}'.");
            }
        }

        return new DummyModuleArguments(
            taskId,
            sensorId,
            unit,
            durationSeconds,
            storageAction);
    }

    private static string RequireValue(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException(
                $"Argument '{name}' requires a non-empty value.");
        }

        return value;
    }
}
