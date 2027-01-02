using Murcex.Orbital.Service;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Service.Test;

[TestClass]
public sealed class Phase3Tests
{
    [TestMethod]
    public void ServiceLayoutInitializesSeparateAgentAndHubRoots()
    {
        using var directory = TemporaryDirectory.Create();
        var root = Path.Combine(directory.Path, "orbital");
        var layout = ServiceLayout.FromRoot(root);

        Assert.IsFalse(layout.IsInitialized());
        layout.Initialize("device-1");

        Assert.IsTrue(layout.IsInitialized());
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "agent", "managed")));
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "hub", "upload")));
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "hub", "inventory")));
    }

    [TestMethod]
    public void HomeInitializationIsRepeatableAndPreservesFiles()
    {
        using var directory = TemporaryDirectory.Create();
        var homePath = Path.Combine(directory.Path, "home");

        var home = ServiceHome.Initialize(homePath);
        var marker = Path.Combine(home.TasksDirectory, "keep.txt");
        File.WriteAllText(marker, "preserve");

        var repeated = ServiceHome.Initialize(homePath);

        Assert.AreEqual(home.RootDirectory, repeated.RootDirectory);
        Assert.AreEqual("preserve", File.ReadAllText(marker));
        Assert.IsTrue(Directory.Exists(repeated.SystemDirectory));
        Assert.IsTrue(Directory.Exists(repeated.ModulesDirectory));
        Assert.IsTrue(Directory.Exists(repeated.TasksDirectory));
        Assert.IsTrue(Directory.Exists(repeated.LogsDirectory));
    }

    [TestMethod]
    public void TaskLoaderLoadsCycleAndDailyTasks()
    {
        using var directory = TemporaryDirectory.Create();
        var home = ServiceHome.Initialize(Path.Combine(directory.Path, "home"));
        CreateModule(home, "DummyModule");
        File.WriteAllText(
            Path.Combine(home.TasksDirectory, "cycle.ini"),
            "[cycle-task]\nmodule=DummyModule\ncycle=1m");
        File.WriteAllText(
            Path.Combine(home.TasksDirectory, "daily.ini"),
            "[daily-task]\nmodule=DummyModule\nat_utc=01:00");

        var definitions = new TaskDefinitionLoader().Load(
            home.TasksDirectory,
            ModuleCatalog.Create(home.ModulesDirectory));

        Assert.AreEqual(2, definitions.Count);
        Assert.AreEqual(TimeSpan.FromMinutes(1), definitions[0].Interval);
        Assert.AreEqual(new TimeOnly(1, 0), definitions[1].DailyUtcTime);
    }

    [TestMethod]
    public void EmptyTaskDirectoryLoadsNoTasks()
    {
        using var directory = TemporaryDirectory.Create();
        var home = ServiceHome.Initialize(Path.Combine(directory.Path, "home"));

        var definitions = new TaskDefinitionLoader().Load(
            home.TasksDirectory,
            ModuleCatalog.Create(home.ModulesDirectory));

        Assert.AreEqual(0, definitions.Count);
    }

    [TestMethod]
    public void TaskLoaderRejectsDuplicateAndMissingModules()
    {
        using var directory = TemporaryDirectory.Create();
        var home = ServiceHome.Initialize(Path.Combine(directory.Path, "home"));
        File.WriteAllText(
            Path.Combine(home.TasksDirectory, "missing.ini"),
            "[missing-task]\nmodule=Missing\ncycle=1m");

        var exception = Assert.Throws<InvalidOperationException>(
            () => new TaskDefinitionLoader().Load(
                home.TasksDirectory,
                ModuleCatalog.Create(home.ModulesDirectory)));

        StringAssert.Contains(exception.Message, "missing.ini");
        StringAssert.Contains(exception.Message, "Missing");
    }

    [TestMethod]
    public void TaskLoaderRejectsMalformedSchedule()
    {
        using var directory = TemporaryDirectory.Create();
        var home = ServiceHome.Initialize(Path.Combine(directory.Path, "home"));
        CreateModule(home, "DummyModule");
        var path = Path.Combine(home.TasksDirectory, "invalid.ini");
        File.WriteAllText(
            path,
            "[invalid-task]\nmodule=DummyModule\ncycle=2m");

        var exception = Assert.Throws<InvalidOperationException>(
            () => new TaskDefinitionLoader().Load(
                home.TasksDirectory,
                ModuleCatalog.Create(home.ModulesDirectory)));

        StringAssert.Contains(exception.Message, "2m");
        StringAssert.Contains(exception.Message, "invalid.ini");
    }

    [TestMethod]
    public async Task ProcessExecutorMapsSuccessfulAndFailedResults()
    {
        using var directory = TemporaryDirectory.Create();
        var home = ServiceHome.Initialize(Path.Combine(directory.Path, "home"));
        CreateModule(home, "DummyModule");
        var catalog = ModuleCatalog.Create(home.ModulesDirectory);
        var output = new List<string>();
        var runner = new StubProcessRunner(
            new ModuleProcessResult(0, "hello", string.Empty));
        var executor = new ProcessTaskExecutor(catalog, runner, output.Add);
        var definition = new ScheduledTaskDefinition(
            "task-a",
            "DummyModule",
            TimeSpan.FromMinutes(1));

        await executor.ExecuteAsync(definition, CancellationToken.None);

        Assert.IsTrue(output.Any(line => line.Contains("hello")));
        Assert.IsTrue(output.Any(line => line.Contains("completed")));

        runner.Result = new ModuleProcessResult(7, string.Empty, "bad");
        var failure = await Assert.ThrowsAsync<ModuleExecutionException>(
            () => executor.ExecuteAsync(definition, CancellationToken.None));
        StringAssert.Contains(failure.Message, "code 7");
        StringAssert.Contains(failure.Message, "bad");
    }

    [TestMethod]
    public async Task WindowsRunnerCapturesOutputAndExitCode()
    {
        var command = Environment.GetEnvironmentVariable("ComSpec");
        Assert.IsFalse(string.IsNullOrWhiteSpace(command));
        var module = new ModuleInstallation(
            "cmd",
            Path.GetDirectoryName(command!)!,
            command!,
            "/c \"echo hello\"");

        var result = await new WindowsModuleProcessRunner()
            .RunAsync(module, CancellationToken.None);

        Assert.AreEqual(0, result.ExitCode);
        StringAssert.Contains(result.StandardOutput, "hello");
    }

    [TestMethod]
    public async Task WindowsRunnerTerminatesProcessTreeOnCancellation()
    {
        var command = Environment.GetEnvironmentVariable("ComSpec");
        Assert.IsFalse(string.IsNullOrWhiteSpace(command));
        var module = new ModuleInstallation(
            "cmd",
            Path.GetDirectoryName(command!)!,
            command!,
            "/c \"ping 127.0.0.1 -t > nul\"");
        using var cancellation = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(250));

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => new WindowsModuleProcessRunner()
                .RunAsync(module, cancellation.Token));
    }

    [TestMethod]
    public void ModuleCatalogRejectsTraversalAndMissingExecutables()
    {
        using var directory = TemporaryDirectory.Create();
        var home = ServiceHome.Initialize(Path.Combine(directory.Path, "home"));
        var catalog = ModuleCatalog.Create(home.ModulesDirectory);

        var traversal = Assert.Throws<InvalidOperationException>(
            () => catalog.Resolve("..\\outside", "task-a"));
        StringAssert.Contains(traversal.Message, "simple module name");

        Directory.CreateDirectory(Path.Combine(home.ModulesDirectory, "Missing"));
        catalog = ModuleCatalog.Create(home.ModulesDirectory);
        var missing = Assert.Throws<InvalidOperationException>(
            () => catalog.Resolve("Missing", "task-a"));
        StringAssert.Contains(missing.Message, "missing its executable");
    }

    private static void CreateModule(ServiceHome home, string name)
    {
        var directory = Path.Combine(home.ModulesDirectory, name);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, name + ".exe"), "test");
    }

    private sealed class StubProcessRunner(ModuleProcessResult result) : IModuleProcessRunner
    {
        public ModuleProcessResult Result { get; set; } = result;

        public Task<ModuleProcessResult> RunAsync(
            ModuleInstallation module,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(Result);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private TemporaryDirectory(string path)
        {
            Path = path;
        }

        public string Path { get; }

        public static TemporaryDirectory Create()
        {
            var path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"orbital-audit-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            return new TemporaryDirectory(path);
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
