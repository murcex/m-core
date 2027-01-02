using Murcex.Orbital.Service;
using Murcex.Orbital.Logging;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Service.Test;

[TestClass]
public sealed class ServiceTests
{
    [TestMethod]
    public void ConfigurationResolvesRelativeLogDirectory()
    {
        using var directory = TemporaryDirectory.Create();
        var configurationPath = Path.Combine(directory.Path, "Config.ini");
        File.WriteAllText(
            configurationPath,
            """
            [application]
            log_directory=logs
            """);

        var configuration = ServiceConfiguration.Load(configurationPath);

        Assert.AreEqual(
            Path.Combine(directory.Path, "logs"),
            configuration.LogDirectory);
    }

    [TestMethod]
    public void MissingOrInvalidConfigurationIsRejected()
    {
        using var directory = TemporaryDirectory.Create();

        AssertFileNotFound(() =>
            ServiceConfiguration.Load(Path.Combine(directory.Path, "missing.ini")));

        var missingKey = Path.Combine(directory.Path, "missing-key.ini");
        File.WriteAllText(missingKey, "[application]\n");
        AssertInvalidOperation(() => ServiceConfiguration.Load(missingKey));

        var filePath = Path.Combine(directory.Path, "not-a-directory");
        File.WriteAllText(filePath, "file");
        var invalidPath = Path.Combine(directory.Path, "invalid.ini");
        File.WriteAllText(
            invalidPath,
            $"[application]{Environment.NewLine}log_directory={filePath}");
        AssertInvalidOperation(() => ServiceConfiguration.Load(invalidPath));
    }

    [TestMethod]
    public void AdapterMapsLifecycleEventsToConsoleAndLocalFile()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(
            new LocalKLogOptions { DirectoryPath = directory.Path },
            "Orbital-Service-Test");
        var console = new List<string>();
        var adapter = new SchedulerKLogLogger(console.Add);

        adapter.Log(new(SchedulerLogEventKind.Dispatch, "task-a", "dispatching"));
        adapter.Log(new(SchedulerLogEventKind.SkippedOverlap, "task-a", "already active"));
        adapter.Log(new(SchedulerLogEventKind.Completed, "task-a", "completed"));

        Assert.AreEqual(3, console.Count);
        var contents = File.ReadAllText(GetOnlyLogFile(directory.Path));
        StringAssert.Contains(contents, "task-a");
        StringAssert.Contains(contents, "Skipped overlap");
        StringAssert.Contains(contents, "Completed");
        StringAssert.Contains(contents, ",SI,0");
    }

    [TestMethod]
    public void AdapterMapsFailuresAndCancellationAsFailedLogInstances()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(
            new LocalKLogOptions { DirectoryPath = directory.Path },
            "Orbital-Service-Test");
        var adapter = new SchedulerKLogLogger(_ => { });

        adapter.Log(new(SchedulerLogEventKind.Dispatch, "failed-task"));
        adapter.Log(new(
            SchedulerLogEventKind.Failed,
            "failed-task",
            "executor failed",
            new InvalidOperationException("expected")));
        adapter.Log(new(SchedulerLogEventKind.Dispatch, "cancelled-task"));
        adapter.Log(new(SchedulerLogEventKind.Cancelled, "cancelled-task", "cancelled"));

        var files = Directory.GetFiles(directory.Path, "*.txt");
        Assert.AreEqual(2, files.Length);
        foreach (var file in files)
        {
            var contents = File.ReadAllText(file);
            StringAssert.Contains(contents, ",E,");
            StringAssert.Contains(contents, ",SI,1");
        }
    }

    [TestMethod]
    public async Task AdapterKeepsConcurrentTaskLogsSeparate()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(
            new LocalKLogOptions { DirectoryPath = directory.Path },
            "Orbital-Service-Test");
        var adapter = new SchedulerKLogLogger(_ => { });

        adapter.Log(new(SchedulerLogEventKind.Dispatch, "task-a"));
        adapter.Log(new(SchedulerLogEventKind.Dispatch, "task-b"));
        await Task.WhenAll(
            Task.Run(() => adapter.Log(new(SchedulerLogEventKind.Completed, "task-a"))),
            Task.Run(() => adapter.Log(new(SchedulerLogEventKind.Completed, "task-b"))));

        var files = Directory.GetFiles(directory.Path, "*.txt");
        Assert.AreEqual(2, files.Length);
        foreach (var file in files)
        {
            var contents = File.ReadAllText(file);
            var taskIds = new[] { "task-a", "task-b" }
                .Where(contents.Contains)
                .ToArray();
            Assert.AreEqual(1, taskIds.Length);
        }
    }

    [TestMethod]
    public void AdapterSurfacesLocalWriteFailures()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(
            new LocalKLogOptions { DirectoryPath = directory.Path },
            "Orbital-Service-Test");
        var console = new List<string>();
        var adapter = new SchedulerKLogLogger(console.Add);
        adapter.Log(new(SchedulerLogEventKind.Dispatch, "task-a"));
        Directory.Delete(directory.Path, recursive: true);

        AssertAnyException(() =>
            adapter.Log(new(SchedulerLogEventKind.Completed, "task-a")));
        Assert.IsTrue(console.Any(line => line.Contains("[LOGGER FAILURE]")));
    }

    private static string GetOnlyLogFile(string directoryPath)
    {
        var files = Directory.GetFiles(directoryPath, "*.txt");
        Assert.AreEqual(1, files.Length);
        return files[0];
    }

    private static void AssertFileNotFound(Action action)
    {
        try
        {
            action();
        }
        catch (FileNotFoundException)
        {
            return;
        }

        Assert.Fail("Expected a FileNotFoundException.");
    }

    private static void AssertInvalidOperation(Action action)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        Assert.Fail("Expected an InvalidOperationException.");
    }

    private static void AssertAnyException(Action action)
    {
        try
        {
            action();
        }
        catch (Exception)
        {
            return;
        }

        Assert.Fail("Expected an exception.");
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
