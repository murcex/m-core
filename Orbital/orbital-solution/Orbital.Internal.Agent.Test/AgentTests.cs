using System.Security.Cryptography;
using System.Text;
using Murcex.Orbital.Agent;
using Murcex.Orbital.Hub;
using Murcex.Orbital.Scheduler;
using Murcex.Orbital.Scheduler.Interface;

namespace Murcex.Orbital.Agent.Test;

[TestClass]
public sealed class AgentTests
{
    [TestMethod]
    public async Task StartupPersistsAndAuditsManagedStateOnUnchangedHash()
    {
        var root = CreateTempDirectory();
        try
        {
            var moduleContent = "module-v1";
            var taskContent = "[task]\nmodule=module\ncycle=5m\n";
            var hub = new FakeHub(CreateManifest(moduleContent, taskContent));
            var agent = new AgentManager(
                hub,
                new AgentOptions(Path.Combine(root, "agent"), "device"),
                new TestClock(DateTimeOffset.UtcNow));

            await agent.InitializeAsync();
            Assert.IsFalse(agent.DispatchBlocked);
            Assert.AreEqual(2, hub.FileRequests);

            var taskPath = Directory.GetFiles(
                Path.Combine(root, "agent", "managed", "tasks")).Single();
            File.WriteAllText(taskPath, "corrupted");

            var second = new AgentManager(
                hub,
                new AgentOptions(Path.Combine(root, "agent"), "device"),
                new TestClock(DateTimeOffset.UtcNow));
            await second.InitializeAsync();

            Assert.IsFalse(second.DispatchBlocked);
            Assert.AreEqual(taskContent, File.ReadAllText(taskPath));
            Assert.AreEqual(3, hub.FileRequests);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public async Task InvalidUpdateBlocksDispatchAndLeavesAppliedState()
    {
        var root = CreateTempDirectory();
        try
        {
            var first = CreateManifest("module-v1", "[task]\nmodule=module\ncycle=1m\n");
            var hub = new FakeHub(first);
            var agent = new AgentManager(
                hub,
                new AgentOptions(Path.Combine(root, "agent"), "device"),
                new TestClock(DateTimeOffset.UtcNow));
            await agent.InitializeAsync();

            hub.Manifest = CreateManifest(
                "module-v2",
                "[task]\nmodule=module\ncycle=unsupported\n");
            await agent.RunHubCheckAsync(CancellationToken.None);

            Assert.IsTrue(agent.DispatchBlocked);
            Assert.AreEqual(first.MasterHash, hub.LastAppliedHash(
                Path.Combine(root, "agent")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public async Task RemovedModuleStorageIsDeletedAfterRetiredVersionCleanup()
    {
        var root = CreateTempDirectory();
        try
        {
            var hub = new FakeHub(
                CreateManifest("module-v1", "[task]\nmodule=module\ncycle=1m\n"));
            var agent = new AgentManager(
                hub,
                new AgentOptions(Path.Combine(root, "agent"), "device"),
                new TestClock(DateTimeOffset.UtcNow));
            await agent.InitializeAsync();

            var storage = Path.Combine(root, "agent", "storage", "module");
            File.WriteAllText(Path.Combine(storage, "state.txt"), "runtime state");
            hub.Manifest = new HubManifest("device", Guid.NewGuid().ToString("N"), [], []);

            await agent.RunHubCheckAsync(CancellationToken.None);
            await agent.RunCleanupAsync(CancellationToken.None);

            Assert.IsFalse(Directory.Exists(storage));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static HubManifest CreateManifest(string moduleText, string taskText)
    {
        var module = Encoding.UTF8.GetBytes(moduleText);
        var task = Encoding.UTF8.GetBytes(taskText);
        return new HubManifest(
            "device",
            Guid.NewGuid().ToString("N"),
            [
                new HubModule(
                    "module",
                    moduleText,
                    "module.exe",
                    [new HubManifestFile("module-file", "module.exe", Hash(module), module.Length)])
            ],
            [
                new HubTask("task", "module", "task-file", Hash(task), task.Length)
            ]);
    }

    private static string Hash(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    private static string CreateTempDirectory() =>
        Path.Combine(Path.GetTempPath(), "orbital-agent-" + Guid.NewGuid().ToString("N"));

    private sealed class FakeHub(HubManifest initial) : IOrbitalHubClient
    {
        public HubManifest Manifest { get; set; } = initial;
        public int FileRequests { get; private set; }

        public Task<HubResult<HubHashCheckResult>> CheckMasterHashAsync(
            string deviceId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(HubResult<HubHashCheckResult>.Success(
                new HubHashCheckResult(Manifest.MasterHash, true)));

        public HubResult<HubManifest> GetManifest(string deviceId, string masterHash) =>
            HubResult<HubManifest>.Success(Manifest);

        public HubResult<HubFileContent> GetFile(
            string deviceId,
            string masterHash,
            string fileId)
        {
            FileRequests++;
            var bytes = fileId == "module-file"
                ? Encoding.UTF8.GetBytes(Manifest.Modules.Single().Version)
                : Encoding.UTF8.GetBytes(Manifest.Tasks.Single().Sha256 switch
                {
                    var hash when hash == Hash(
                        Encoding.UTF8.GetBytes("[task]\nmodule=module\ncycle=1m\n"))
                        => "[task]\nmodule=module\ncycle=1m\n",
                    var hash when hash == Hash(
                        Encoding.UTF8.GetBytes("[task]\nmodule=module\ncycle=5m\n"))
                        => "[task]\nmodule=module\ncycle=5m\n",
                    _ => "[task]\nmodule=module\ncycle=unsupported\n"
                });
            return HubResult<HubFileContent>.Success(
                new HubFileContent(fileId, Hash(bytes), bytes.Length, bytes));
        }

        public string LastAppliedHash(string home) =>
            File.ReadAllText(Path.Combine(home, "state", "applied.hash")).Trim();
    }

    private sealed class TestClock(DateTimeOffset now) : IOrbitalClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }
}
