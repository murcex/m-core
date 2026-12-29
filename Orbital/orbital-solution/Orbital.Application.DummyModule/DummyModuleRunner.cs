namespace Murcex.Orbital.DummyModule;

public static class DummyModuleRunner
{
    public static void Run(DummyModuleConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var fileName = $"dummy-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}.txt";
        var path = Path.Combine(configuration.OutputDirectory, fileName);
        File.WriteAllText(
            path,
            $"Dummy module ran at {DateTimeOffset.UtcNow:O} (PID {Environment.ProcessId}).{Environment.NewLine}");
        Console.WriteLine($"dummy-output={path}");
    }
}
