using Murcex.Orbital.Logging;
using Murcex.Orbital.Scheduler;

namespace Murcex.Orbital.Service;

public static class Phase3ServiceRunner
{
    public static async Task RunAsync(
        string homePath,
        CancellationToken cancellationToken)
    {
        var home = ServiceHome.Initialize(homePath);
        var modules = ModuleCatalog.Create(home.ModulesDirectory);
        var definitions = new TaskDefinitionLoader().Load(home.TasksDirectory, modules);

        KManager.Configure(
            new LocalKLogOptions { DirectoryPath = home.LogsDirectory },
            "Orbital-Service");

        Console.WriteLine($"Service home: {home.RootDirectory}");
        Console.WriteLine($"Local logs: {home.LogsDirectory}");
        Console.WriteLine($"Loaded tasks: {definitions.Count}");
        Console.WriteLine("Service clock advances one scheduler minute per second.");
        Console.WriteLine("Press Ctrl+C to stop.");

        var clock = new ServiceClock(DateTimeOffset.UtcNow);
        var scheduler = new OrbitalScheduler(
            definitions,
            new ProcessTaskExecutor(modules),
            clock,
            new SchedulerKLogLogger());

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                clock.Advance(TimeSpan.FromMinutes(1));
                await scheduler.CheckDueTasksAsync(cancellationToken).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            await scheduler.WaitForActiveRunsAsync().ConfigureAwait(false);
        }
    }
}
