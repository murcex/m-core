using Murcex.Orbital.Logging;
using Murcex.Orbital.Scheduler;

namespace Murcex.Orbital.Audit;

public static class Phase3AuditRunner
{
    public static async Task RunAsync(
        string homePath,
        CancellationToken cancellationToken)
    {
        var home = AuditHome.Initialize(homePath);
        var modules = ModuleCatalog.Create(home.ModulesDirectory);
        var definitions = new TaskDefinitionLoader().Load(home.TasksDirectory, modules);

        KManager.Configure(
            new LocalKLogOptions { DirectoryPath = home.LogsDirectory },
            "Orbital-Audit");

        Console.WriteLine($"Audit home: {home.RootDirectory}");
        Console.WriteLine($"Local logs: {home.LogsDirectory}");
        Console.WriteLine($"Loaded tasks: {definitions.Count}");
        Console.WriteLine("Audit clock advances one scheduler minute per second.");
        Console.WriteLine("Press Ctrl+C to stop.");

        var clock = new AuditClock(DateTimeOffset.UtcNow);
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
