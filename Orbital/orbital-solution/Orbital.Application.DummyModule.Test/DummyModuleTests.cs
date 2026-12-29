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
}
