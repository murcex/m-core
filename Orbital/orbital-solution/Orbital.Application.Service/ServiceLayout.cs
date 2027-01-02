using Murcex.Orbital.Agent;
using Murcex.Orbital.Hub;
using Murcex.Orbital.Logging;

namespace Murcex.Orbital.Service;

public sealed record ServiceLayout(
    string RootDirectory,
    string AgentRoot,
    string HubRoot)
{
    public static ServiceLayout FromRoot(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            throw new ArgumentException(
                "A service root directory is required.",
                nameof(rootDirectory));
        }

        try
        {
            var root = Path.GetFullPath(rootDirectory);
            return new ServiceLayout(
                root,
                Path.Combine(root, "agent"),
                Path.Combine(root, "hub"));
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                $"Service root path '{rootDirectory}' is invalid.",
                exception);
        }
        catch (NotSupportedException exception)
        {
            throw new InvalidOperationException(
                $"Service root path '{rootDirectory}' is invalid.",
                exception);
        }
    }

    public bool IsInitialized() =>
        RequiredDirectories().All(Directory.Exists);

    public void Initialize(string deviceId)
    {
        _ = AgentHome.Initialize(AgentRoot);
        _ = new LocalHub(new HubOptions(HubRoot, deviceId));
        KManager.Configure(
            new LocalKLogOptions { DirectoryPath = Path.Combine(AgentRoot, "logs") },
            "Orbital-Service");
        using var log = KManager.NewInstance("Service");
        log.Info($"Service root initialized root={RootDirectory} device={deviceId}");
    }

    private IEnumerable<string> RequiredDirectories()
    {
        yield return RootDirectory;
        yield return Path.Combine(AgentRoot, "managed", "modules");
        yield return Path.Combine(AgentRoot, "managed", "tasks");
        yield return Path.Combine(AgentRoot, "storage");
        yield return Path.Combine(AgentRoot, "logs");
        yield return Path.Combine(AgentRoot, "state");
        yield return Path.Combine(AgentRoot, "staging");
        yield return Path.Combine(HubRoot, "upload");
        yield return Path.Combine(HubRoot, "failed");
        yield return Path.Combine(HubRoot, "log");
        yield return Path.Combine(HubRoot, "inventory", "content");
        yield return Path.Combine(HubRoot, "inventory", "snapshots");
        yield return Path.Combine(HubRoot, "inventory", "staging");
    }
}
