namespace Murcex.Orbital.DummyModule;

public static class DummyModuleRunner
{
    public static void Run(DummyModuleConfiguration configuration)
        => RunAsync(configuration, DummyModuleArguments.Default)
            .GetAwaiter()
            .GetResult();

    public static async Task RunAsync(
        DummyModuleConfiguration configuration,
        DummyModuleArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.DurationSeconds > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(arguments.DurationSeconds))
                .ConfigureAwait(false);
        }

        var fileName = $"dummy-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}.txt";
        var path = Path.Combine(configuration.OutputDirectory, fileName);
        File.WriteAllText(
            path,
            $"Dummy module ran at {DateTimeOffset.UtcNow:O} " +
            $"(PID {Environment.ProcessId}, task={arguments.TaskId ?? "unknown"}, " +
            $"sensor={arguments.SensorId ?? "none"}, unit={arguments.Unit ?? "none"})." +
            Environment.NewLine);
        Console.WriteLine($"dummy-output={path}");

        var storageDirectory = Environment.GetEnvironmentVariable(
            "ORBITAL_MODULE_STORAGE");
        if (string.IsNullOrWhiteSpace(storageDirectory))
        {
            return;
        }

        var taskDirectory = Path.Combine(
            storageDirectory,
            "tasks",
            arguments.TaskId ?? "unknown");
        Directory.CreateDirectory(taskDirectory);
        var storagePath = arguments.StorageAction == "write"
            ? Path.Combine(
                taskDirectory,
                $"run-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}.txt")
            : Path.Combine(taskDirectory, "runs.log");
        var storageContent =
            $"run={DateTimeOffset.UtcNow:O};task={arguments.TaskId ?? "unknown"};" +
            $"sensor={arguments.SensorId ?? "none"};unit={arguments.Unit ?? "none"}" +
            Environment.NewLine;
        if (arguments.StorageAction == "write")
        {
            File.WriteAllText(storagePath, storageContent);
        }
        else
        {
            File.AppendAllText(storagePath, storageContent);
        }

        Console.WriteLine($"dummy-storage={storagePath}");
    }
}
