using Murcex.Orbital.Audit;
using Murcex.Orbital.Logging;
using Murcex.Orbital.Scheduler;
using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Scheduler.Models;

var configurationPath = args.Length > 0
    ? args[0]
    : Path.Combine(AppContext.BaseDirectory, "Config.ini");

try
{
    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };

    if (args.Length > 0 &&
        string.Equals(args[0], "--home", StringComparison.OrdinalIgnoreCase))
    {
        if (args.Length != 2)
        {
            throw new ArgumentException(
                "Phase 3 mode requires exactly one home directory: --home <path>.");
        }

        await Phase3AuditRunner.RunAsync(args[1], cancellation.Token);
        return 0;
    }

    if (args.Length > 0 &&
        string.Equals(args[0], "--hub", StringComparison.OrdinalIgnoreCase))
    {
        if (args.Length != 3)
        {
            throw new ArgumentException(
                "Phase 4 mode requires a Hub root and device ID: --hub <root> <deviceId>.");
        }

        await Phase4HubAuditRunner.RunAsync(
            args[1],
            args[2],
            cancellation.Token);
        return 0;
    }

    if (args.Length > 0 &&
        string.Equals(args[0], "--agent", StringComparison.OrdinalIgnoreCase))
    {
        if (args.Length != 4)
        {
            throw new ArgumentException(
                "Phase 5 mode requires a Hub root, Agent home and device ID: " +
                "--agent <hubRoot> <agentHome> <deviceId>.");
        }

        await Phase5AgentAuditRunner.RunAsync(
            args[1],
            args[2],
            args[3],
            cancellation.Token);
        return 0;
    }

    var configuration = AuditConfiguration.Load(configurationPath);
    KManager.Configure(
        new LocalKLogOptions { DirectoryPath = configuration.LogDirectory },
        "Orbital-Audit");

    Console.WriteLine($"Local logs: {configuration.LogDirectory}");
    Console.WriteLine("Audit clock advances one scheduler minute per second.");
    Console.WriteLine("Press Ctrl+C to stop.");

    var clock = new AuditClock(DateTimeOffset.UtcNow);
    var scheduler = new OrbitalScheduler(
        [
            new ScheduledTaskDefinition("quick-task", "audit-module", TimeSpan.FromMinutes(1)),
            new ScheduledTaskDefinition("slow-task", "audit-module", TimeSpan.FromMinutes(1)),
            new ScheduledTaskDefinition("failing-task", "audit-module", TimeSpan.FromMinutes(1))
        ],
        new AuditTaskExecutor(),
        clock,
        new SchedulerKLogLogger());

    while (!cancellation.IsCancellationRequested)
    {
        clock.Advance(TimeSpan.FromMinutes(1));
        await scheduler.CheckDueTasksAsync(cancellation.Token);
        await Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token);
    }

    return 0;
}
catch (OperationCanceledException)
{
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Audit failed: {exception}");
    return 1;
}

internal sealed class AuditClock(DateTimeOffset utcNow) : IOrbitalClock
{
    public DateTimeOffset UtcNow { get; private set; } = utcNow;

    public void Advance(TimeSpan amount)
    {
        UtcNow = UtcNow.Add(amount);
    }
}
