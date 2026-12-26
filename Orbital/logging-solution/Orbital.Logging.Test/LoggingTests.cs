using Murcex.Orbital.Logging;

namespace Murcex.Orbital.Logging.Test;

[TestClass]
public sealed class LoggingTests
{
    [TestMethod]
    public void DisposingLogWritesKLogRecordsToAUniqueLocalFile()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(new LocalKLogOptions { DirectoryPath = directory.Path }, "Orbital");

        using (var log = KManager.NewInstance("Scheduler"))
        {
            log.Info("started");
            log.Trace("details");
        }

        var file = GetOnlyLogFile(directory.Path);
        var contents = File.ReadAllText(file);

        StringAssert.Contains(contents, ",I,Orbital$Scheduler");
        StringAssert.Contains(contents, ",T,started");
        StringAssert.Contains(contents, ",T,details");
        StringAssert.Contains(contents, ",SI,0");
        Assert.IsTrue(
            System.Text.RegularExpressions.Regex.IsMatch(
                Path.GetFileName(file),
                @"^[0-9a-f]{32}-\d{8}T\d{9}Z\.txt$"));
    }

    [TestMethod]
    public void ErrorAndBlockRecordsAreWrittenWithFailureResult()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(new LocalKLogOptions { DirectoryPath = directory.Path }, "Orbital");

        using (var log = KManager.NewInstance("Scheduler"))
        {
            using (var block = log.NewBlock("Dispatch"))
            {
                log.Error("failed");
                block.Stop();
                block.Stop();
            }
        }

        var contents = File.ReadAllText(GetOnlyLogFile(directory.Path));
        StringAssert.Contains(contents, ",B,");
        StringAssert.Contains(contents, ",SB,");
        StringAssert.Contains(contents, ",E,failed");
        StringAssert.Contains(contents, ",SI,1");
        Assert.AreEqual(
            1,
            contents.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                .Count(line => line.Contains(",SB,")));
    }

    [TestMethod]
    public void MetricsAndTraceDataFollowKLogValidationRules()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(new LocalKLogOptions { DirectoryPath = directory.Path }, "Orbital");

        using (var log = KManager.NewInstance("Metrics"))
        {
            log.Metric("count", 3);
            log.Metric("ratio", 1.5d);
            log.Metric("enabled", true);
            log.Metric("label", string.Empty);
            log.Trace("line one\nline two");

            AssertArgumentException(() => log.Metric("bad$key", 1));
        }

        var contents = File.ReadAllText(GetOnlyLogFile(directory.Path));
        StringAssert.Contains(contents, ",M,1$count$3");
        StringAssert.Contains(contents, ",M,2$ratio$1.5");
        StringAssert.Contains(contents, ",M,4$enabled$True");
        StringAssert.Contains(contents, ",M,5$label$Value is IsNullOrEmpty");
        StringAssert.Contains(contents, ",T,line oneline two");
    }

    [TestMethod]
    public void CriticalWritesAStandaloneLocalRecord()
    {
        using var directory = TemporaryDirectory.Create();
        KManager.Configure(new LocalKLogOptions { DirectoryPath = directory.Path }, "Orbital");

        KManager.Critical("startup failure");

        var contents = File.ReadAllText(GetOnlyLogFile(directory.Path));
        StringAssert.Contains(contents, ",C,Orbital$startup failure");
    }

    [TestMethod]
    public void InvalidConfigurationIsRejected()
    {
        AssertArgumentException(() =>
            KManager.Configure(new LocalKLogOptions { DirectoryPath = " " }, "Orbital"));
        AssertArgumentException(() =>
            KManager.Configure(new LocalKLogOptions { DirectoryPath = Path.GetTempPath() }, ""));
    }

    private static string GetOnlyLogFile(string directoryPath)
    {
        var files = Directory.GetFiles(directoryPath, "*.txt");
        Assert.AreEqual(1, files.Length);
        return files[0];
    }

    private static void AssertArgumentException(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }

        Assert.Fail("Expected an ArgumentException.");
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
                $"orbital-logging-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            return new TemporaryDirectory(path);
        }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
