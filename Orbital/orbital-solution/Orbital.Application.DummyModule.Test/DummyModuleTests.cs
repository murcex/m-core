using Murcex.Orbital.DummyModule;

namespace Murcex.Orbital.DummyModule.Test;

[TestClass]
public sealed class DummyModuleTests
{
    [TestMethod]
    public void RunnerCreatesUniqueOutputFiles()
    {
        var root = Directory.CreateTempSubdirectory("orbital-dummy-test");
        try
        {
            var configurationPath = Path.Combine(root.FullName, "Config.ini");
            var output = Path.Combine(root.FullName, "output");
            File.WriteAllText(
                configurationPath,
                $"[application]{Environment.NewLine}output_directory={output}");

            var configuration = DummyModuleConfiguration.Load(configurationPath);
            DummyModuleRunner.Run(configuration);
            DummyModuleRunner.Run(configuration);

            Assert.AreEqual(2, Directory.GetFiles(output, "*.txt").Length);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void MissingOutputDirectoryIsRejected()
    {
        var root = Directory.CreateTempSubdirectory("orbital-dummy-test");
        try
        {
            var path = Path.Combine(root.FullName, "Config.ini");
            File.WriteAllText(path, "[application]\noutput_directory=");

            var exception = Assert.Throws<InvalidOperationException>(
                () => DummyModuleConfiguration.Load(path));

            StringAssert.Contains(exception.Message, "output_directory");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [TestMethod]
    public async Task ArgumentsWriteTaskSpecificStorageState()
    {
        var root = Directory.CreateTempSubdirectory("orbital-dummy-test");
        var previousStorage = Environment.GetEnvironmentVariable(
            "ORBITAL_MODULE_STORAGE");
        var previousTask = Environment.GetEnvironmentVariable("ORBITAL_TASK_ID");
        try
        {
            var configurationPath = Path.Combine(root.FullName, "Config.ini");
            var output = Path.Combine(root.FullName, "output");
            var storage = Path.Combine(root.FullName, "storage");
            File.WriteAllText(
                configurationPath,
                $"[application]{Environment.NewLine}output_directory={output}");
            Environment.SetEnvironmentVariable("ORBITAL_MODULE_STORAGE", storage);
            Environment.SetEnvironmentVariable("ORBITAL_TASK_ID", "slow-task");

            var configuration = DummyModuleConfiguration.Load(configurationPath);
            var arguments = DummyModuleArguments.Parse(
                ["--sensor-id", "outside-01", "--unit", "celsius",
                 "--duration-seconds", "0", "--storage-action", "append"]);
            await DummyModuleRunner.RunAsync(configuration, arguments);

            var storageLog = Path.Combine(storage, "tasks", "slow-task", "runs.log");
            Assert.IsTrue(File.Exists(storageLog));
            StringAssert.Contains(File.ReadAllText(storageLog), "sensor=outside-01");
            StringAssert.Contains(File.ReadAllText(storageLog), "unit=celsius");
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                "ORBITAL_MODULE_STORAGE",
                previousStorage);
            Environment.SetEnvironmentVariable("ORBITAL_TASK_ID", previousTask);
            root.Delete(recursive: true);
        }
    }
}
