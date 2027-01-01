using Murcex.Orbital.Hub;

namespace Murcex.Orbital.Audit;

public static class Phase4HubAuditRunner
{
    public static async Task RunAsync(
        string hubRoot,
        string deviceId,
        CancellationToken cancellationToken)
    {
        var client = new LocalHubClient(
            new LocalHub(new HubOptions(hubRoot, deviceId)));
        var result = await client
            .CheckMasterHashAsync(deviceId, cancellationToken)
            .ConfigureAwait(false);

        Console.WriteLine($"Hub root: {Path.GetFullPath(hubRoot)}");
        Console.WriteLine($"Device: {deviceId}");
        Console.WriteLine($"Hash check: {result.Status}");

        if (!result.IsSuccess || result.Value is null)
        {
            throw new InvalidOperationException(result.Error ?? "Hub hash check failed.");
        }

        Console.WriteLine(
            result.Value.HasPublication
                ? $"Master hash: {result.Value.MasterHash}"
                : "Master hash: no publication");
        Console.WriteLine("Hub pass complete. No scheduled work was started.");
    }
}
