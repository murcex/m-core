using Murcex.Orbital.Agent;
using Murcex.Orbital.Hub;
using Murcex.Orbital.Scheduler;
using Murcex.Orbital.Scheduler.Interface;

namespace Murcex.Orbital.Service;

public static class Phase5AgentRunner
{
    public static async Task RunAsync(
        string hubRoot,
        string agentHome,
        string deviceId,
        CancellationToken cancellationToken)
    {
        var client = new LocalHubClient(
            new LocalHub(new HubOptions(hubRoot, deviceId)));
        var clock = new ServiceClock(DateTimeOffset.UtcNow);
        var agent = new AgentManager(
            client,
            new AgentOptions(agentHome, deviceId),
            clock);

        await agent.InitializeAsync(cancellationToken).ConfigureAwait(false);
        var scheduler = agent.CreateScheduler(new SchedulerKLogLogger());

        Console.WriteLine($"Hub root: {Path.GetFullPath(hubRoot)}");
        Console.WriteLine($"Agent home: {agent.Home.RootDirectory}");
        Console.WriteLine($"Device: {deviceId}");
        Console.WriteLine($"Dispatch blocked: {agent.DispatchBlocked}");
        Console.WriteLine("Service clock advances one scheduler minute per second.");
        Console.WriteLine("Press Ctrl+C to stop.");

        while (!cancellationToken.IsCancellationRequested)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            await scheduler.CheckDueTasksAsync(cancellationToken)
                .ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
