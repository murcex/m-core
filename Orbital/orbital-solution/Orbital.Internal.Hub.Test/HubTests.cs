using System.IO.Compression;
using System.Text;
using Murcex.Orbital.Hub;

namespace Murcex.Orbital.Hub.Test;

[TestClass]
public sealed class HubTests
{
    [TestMethod]
    public async Task CombinedPackagePublishesManifestAndServesFiles()
    {
        using var directory = TemporaryDirectory.Create();
        var hub = CreateHub(directory.Path);
        CreatePackage(
            directory.Path,
            "arbitrary-name.zip",
            [
                ("package.json", """
                {
                  "module": "DummyModule",
                  "app": { "version": "1.0.0", "executable": "DummyModule.exe" }
                }
                """),
                ("app/DummyModule.exe", "exe-content"),
                ("app/Config.ini", "[application]\noutput_directory=C:\\Output"),
                ("tasks/morning.ini", "[morning]\nmodule=DummyModule\ncycle=1m")
            ]);

        var check = await hub.CheckMasterHashAsync("device-1");

        Assert.IsTrue(check.IsSuccess);
        Assert.IsNotNull(check.Value);
        Assert.IsTrue(check.Value!.HasPublication);
        Assert.AreEqual(0, Directory.GetFiles(
            Path.Combine(directory.Path, "upload"),
            "*.zip").Length);

        var manifestResult = hub.GetManifest("device-1", check.Value.MasterHash!);
        Assert.IsTrue(manifestResult.IsSuccess);
        Assert.AreEqual(1, manifestResult.Value!.Modules.Count);
        Assert.AreEqual(1, manifestResult.Value.Tasks.Count);

        var appFile = manifestResult.Value.Modules[0].Files
            .Single(file => file.RelativePath == "DummyModule.exe");
        var appResult = hub.GetFile(
            "device-1",
            check.Value.MasterHash!,
            appFile.FileId);
        Assert.IsTrue(appResult.IsSuccess);
        Assert.AreEqual("exe-content", Encoding.UTF8.GetString(appResult.Value!.Content));

        var taskResult = hub.GetFile(
            "device-1",
            check.Value.MasterHash!,
            manifestResult.Value.Tasks[0].FileId);
        Assert.IsTrue(taskResult.IsSuccess);
        StringAssert.Contains(
            Encoding.UTF8.GetString(taskResult.Value!.Content),
            "morning");
        Assert.IsTrue(Directory.GetFiles(
            Path.Combine(directory.Path, "log"),
            "*.txt").Length > 0);
    }

    [TestMethod]
    public async Task TaskUpsertRemovalAndOldSnapshotRemainAvailable()
    {
        using var directory = TemporaryDirectory.Create();
        var hub = CreateHub(directory.Path);
        CreatePackage(
            directory.Path,
            "initial.zip",
            [
                ("package.json", AppPackage("DummyModule", "1.0.0")),
                ("app/DummyModule.exe", "exe"),
                ("tasks/one.ini", "[one]\nmodule=DummyModule\ncycle=1m"),
                ("tasks/two.ini", "[two]\nmodule=DummyModule\ncycle=10m")
            ]);
        var first = await hub.CheckMasterHashAsync("device-1");
        var firstHash = first.Value!.MasterHash!;

        CreatePackage(
            directory.Path,
            "tasks-only.zip",
            [
                ("package.json", """{"module":"DummyModule"}"""),
                ("tasks/three.ini", "[three]\nmodule=DummyModule\ncycle=15m")
            ]);
        var second = await hub.CheckMasterHashAsync("device-1");
        var secondHash = second.Value!.MasterHash!;
        Assert.AreNotEqual(firstHash, secondHash);
        Assert.AreEqual(
            3,
            hub.GetManifest("device-1", secondHash).Value!.Tasks.Count);

        CreatePackage(
            directory.Path,
            "remove.zip",
            [
                ("package.json", """{"module":"DummyModule","removeTasks":["two"]}""")
            ]);
        var third = await hub.CheckMasterHashAsync("device-1");
        var thirdHash = third.Value!.MasterHash!;
        var thirdManifest = hub.GetManifest("device-1", thirdHash).Value!;
        Assert.AreEqual(2, thirdManifest.Tasks.Count);
        Assert.IsFalse(thirdManifest.Tasks.Any(task => task.Id == "two"));

        var oldManifest = hub.GetManifest("device-1", firstHash);
        Assert.IsTrue(oldManifest.IsSuccess);
        Assert.AreEqual(2, oldManifest.Value!.Tasks.Count);
        Assert.IsTrue(hub.GetFile(
            "device-1",
            firstHash,
            oldManifest.Value.Tasks[1].FileId).IsSuccess);
        Assert.AreEqual(
            4,
            Directory.GetFiles(
                Path.Combine(directory.Path, "inventory", "content")).Length);
    }

    [TestMethod]
    public async Task IdenticalReimportIsNoOpAndChangedVersionContentIsRejected()
    {
        using var directory = TemporaryDirectory.Create();
        var hub = CreateHub(directory.Path);
        CreatePackage(
            directory.Path,
            "first.zip",
            [
                ("package.json", AppPackage("DummyModule", "1.0.0")),
                ("app/DummyModule.exe", "exe")
            ]);
        var first = await hub.CheckMasterHashAsync("device-1");
        var firstHash = first.Value!.MasterHash!;
        var firstContentCount = Directory.GetFiles(
            Path.Combine(directory.Path, "inventory", "content")).Length;

        CreatePackage(
            directory.Path,
            "same-version.zip",
            [
                ("app/DummyModule.exe", "exe"),
                ("package.json", AppPackage("DummyModule", "1.0.0"))
            ]);
        var same = await hub.CheckMasterHashAsync("device-1");
        Assert.AreEqual(firstHash, same.Value!.MasterHash);
        Assert.AreEqual(
            firstContentCount,
            Directory.GetFiles(
                Path.Combine(directory.Path, "inventory", "content")).Length);

        CreatePackage(
            directory.Path,
            "changed-version-content.zip",
            [
                ("package.json", AppPackage("DummyModule", "1.0.0")),
                ("app/DummyModule.exe", "changed")
            ]);
        var rejected = await hub.CheckMasterHashAsync("device-1");
        Assert.AreEqual(firstHash, rejected.Value!.MasterHash);
        Assert.AreEqual(
            1,
            Directory.GetFiles(Path.Combine(directory.Path, "failed"), "*.zip").Length);
        Assert.AreEqual(
            firstHash,
            (await hub.CheckMasterHashAsync("device-1")).Value!.MasterHash);
    }

    [TestMethod]
    public async Task UnsafePackageIsQuarantinedAndUnknownDeviceDoesNotProcess()
    {
        using var directory = TemporaryDirectory.Create();
        var hub = CreateHub(directory.Path);
        CreatePackage(
            directory.Path,
            "unsafe.zip",
            [
                ("package.json", AppPackage("DummyModule", "1.0.0")),
                ("app/../escape.exe", "bad")
            ]);

        var unknown = await hub.CheckMasterHashAsync("other-device");
        Assert.AreEqual(HubResultStatus.UnknownDevice, unknown.Status);
        Assert.AreEqual(
            1,
            Directory.GetFiles(Path.Combine(directory.Path, "upload"), "*.zip").Length);

        var result = await hub.CheckMasterHashAsync("device-1");
        Assert.IsTrue(result.IsSuccess);
        Assert.IsFalse(result.Value!.HasPublication);
        Assert.AreEqual(
            1,
            Directory.GetFiles(Path.Combine(directory.Path, "failed"), "*.zip").Length);
        Assert.AreEqual(
            1,
            Directory.GetFiles(Path.Combine(directory.Path, "failed"), "*.error.txt").Length);
    }

    [TestMethod]
    public async Task LogicalContentProducesSameHashDespiteZipEntryOrder()
    {
        using var firstDirectory = TemporaryDirectory.Create();
        using var secondDirectory = TemporaryDirectory.Create();
        var firstHub = CreateHub(firstDirectory.Path);
        var secondHub = CreateHub(secondDirectory.Path);
        var entries =
            new[]
            {
                ("package.json", AppPackage("DummyModule", "1.0.0")),
                ("app/DummyModule.exe", "exe"),
                ("app/Config.ini", "config"),
                ("tasks/task.ini", "[task]\nmodule=DummyModule\ncycle=1m")
            };

        CreatePackage(firstDirectory.Path, "one.zip", entries);
        CreatePackage(secondDirectory.Path, "two.zip", entries.Reverse().ToArray());

        var first = await firstHub.CheckMasterHashAsync("device-1");
        var second = await secondHub.CheckMasterHashAsync("device-1");

        Assert.AreEqual(first.Value!.MasterHash, second.Value!.MasterHash);
    }

    [TestMethod]
    public void FileValuedHubRootIsRejected()
    {
        using var directory = TemporaryDirectory.Create();
        var filePath = Path.Combine(directory.Path, "hub-root");
        File.WriteAllText(filePath, "not a directory");

        Assert.Throws<InvalidOperationException>(
            () => new LocalHub(new HubOptions(filePath, "device-1")));
    }

    [TestMethod]
    public async Task MissingVersionAndExtractionLimitAreRejected()
    {
        using var directory = TemporaryDirectory.Create();
        var hub = new LocalHub(new HubOptions(
            directory.Path,
            "device-1",
            MaximumUncompressedBytes: 4));
        CreatePackage(
            directory.Path,
            "invalid-version.zip",
            [
                ("package.json", AppPackage("DummyModule", "")),
                ("app/DummyModule.exe", "tiny")
            ]);
        CreatePackage(
            directory.Path,
            "too-large.zip",
            [
                ("package.json", AppPackage("DummyModule", "1.0.0")),
                ("app/DummyModule.exe", "too-large")
            ]);

        var result = await hub.CheckMasterHashAsync("device-1");

        Assert.IsTrue(result.IsSuccess);
        Assert.IsFalse(result.Value!.HasPublication);
        Assert.AreEqual(
            2,
            Directory.GetFiles(Path.Combine(directory.Path, "failed"), "*.zip").Length);
    }

    private static LocalHub CreateHub(string root) =>
        new(new HubOptions(root, "device-1"));

    private static string AppPackage(string module, string version) =>
        $"{{\"module\":\"{module}\",\"app\":{{\"version\":\"{version}\",\"executable\":\"DummyModule.exe\"}}}}";

    private static void CreatePackage(
        string root,
        string name,
        IReadOnlyList<(string Path, string Content)> entries)
    {
        var upload = Path.Combine(root, "upload");
        Directory.CreateDirectory(upload);
        var path = Path.Combine(upload, name);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            var zipEntry = archive.CreateEntry(entry.Path);
            using var stream = zipEntry.Open();
            var content = Encoding.UTF8.GetBytes(entry.Content);
            stream.Write(content);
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
                $"orbital-hub-{Guid.NewGuid():N}");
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
