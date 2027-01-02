using Murcex.Orbital.Agent;
using Murcex.Orbital.Hub;
using Murcex.Orbital.Logging;
using Murcex.Orbital.Scheduler;
using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Service;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

try
{
    if (args.Length != 4 ||
        !string.Equals(args[0], "--root", StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(args[2], "--device-id", StringComparison.OrdinalIgnoreCase))
    {
        throw new ArgumentException(
            "Usage: Orbital.Agent.exe --root <path> --device-id <id>.");
    }

    var layout = ServiceLayout.FromRoot(args[1]);
    var deviceId = args[3];
    if (string.IsNullOrWhiteSpace(deviceId))
    {
        throw new ArgumentException("A device ID is required.", nameof(args));
    }

    if (!layout.IsInitialized())
    {
        layout.Initialize(deviceId);
        Console.WriteLine(
            $"Initialized service root at {layout.RootDirectory}. " +
            "Run Orbital.Agent.exe again to start.");
        return 0;
    }

    var hub = new LocalHub(new HubOptions(layout.HubRoot, deviceId));
    var client = new LocalHubClient(hub);
    var clock = new ServiceClock(DateTimeOffset.UtcNow);
    var agent = new AgentManager(
        client,
        new AgentOptions(layout.AgentRoot, deviceId),
        clock);

    await agent.InitializeAsync(cancellation.Token).ConfigureAwait(false);
    var scheduler = agent.CreateScheduler(new SchedulerKLogLogger());

    Console.WriteLine($"Service root: {layout.RootDirectory}");
    Console.WriteLine($"Agent root: {layout.AgentRoot}");
    Console.WriteLine($"Hub root: {layout.HubRoot}");
    Console.WriteLine($"Device: {deviceId}");
    Console.WriteLine($"Dispatch blocked: {agent.DispatchBlocked}");
    Console.WriteLine("Service clock advances one scheduler minute per second.");
    Console.WriteLine("Press Ctrl+C to stop.");

    while (!cancellation.IsCancellationRequested)
    {
        clock.Advance(TimeSpan.FromMinutes(1));
        await scheduler.CheckDueTasksAsync(cancellation.Token)
            .ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token)
            .ConfigureAwait(false);
    }

    return 0;
}
catch (OperationCanceledException)
{
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Service failed: {exception}");
    return 1;
}

internal sealed class ServiceClock(DateTimeOffset utcNow) : IOrbitalClock
{
    public DateTimeOffset UtcNow { get; private set; } = utcNow;

    public void Advance(TimeSpan amount)
    {
        UtcNow = UtcNow.Add(amount);
    }
}
