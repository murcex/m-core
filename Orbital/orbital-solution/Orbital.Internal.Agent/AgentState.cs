using System.Text;
using System.Text.Json;
using Murcex.Orbital.Hub;

namespace Murcex.Orbital.Agent;

internal sealed class AgentStateStore
{
    private readonly AgentHome _home;

    public AgentStateStore(AgentHome home)
    {
        _home = home;
    }

    public string? AppliedHash =>
        ReadText(Path.Combine(_home.StateDirectory, "applied.hash"));

    public string? PendingHash =>
        ReadText(Path.Combine(_home.StateDirectory, "pending.hash"));

    public HubManifest? AppliedManifest
    {
        get
        {
            var path = Path.Combine(_home.StateDirectory, "applied.json");
            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<HubManifest>(File.ReadAllText(path));
        }
    }

    public HubManifest? DesiredManifest
    {
        get
        {
            var path = Path.Combine(_home.StateDirectory, "desired.json");
            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<HubManifest>(File.ReadAllText(path));
        }
    }

    public void SaveDesired(HubManifest manifest)
    {
        WriteAtomic(
            Path.Combine(_home.StateDirectory, "desired.json"),
            JsonSerializer.Serialize(manifest));
    }

    public void SavePending(string hash) =>
        WriteAtomic(
            Path.Combine(_home.StateDirectory, "pending.hash"),
            hash + Environment.NewLine);

    public void SaveApplied(HubManifest manifest)
    {
        WriteAtomic(
            Path.Combine(_home.StateDirectory, "applied.hash"),
            manifest.MasterHash + Environment.NewLine);
        WriteAtomic(
            Path.Combine(_home.StateDirectory, "applied.json"),
            JsonSerializer.Serialize(manifest));
        var pending = Path.Combine(_home.StateDirectory, "pending.hash");
        if (File.Exists(pending))
        {
            File.Delete(pending);
        }
    }

    private static string? ReadText(string path) =>
        File.Exists(path) ? File.ReadAllText(path).Trim() : null;

    private static void WriteAtomic(string path, string content)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temporary, content, Encoding.UTF8);
        File.Move(temporary, path, overwrite: true);
    }
}
