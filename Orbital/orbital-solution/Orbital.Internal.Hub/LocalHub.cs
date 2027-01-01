using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Murcex.Orbital.Logging;

namespace Murcex.Orbital.Hub;

public sealed class LocalHub : IOrbitalHubClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private readonly HubOptions _options;
    private readonly HubDirectories _directories;
    private readonly HubLogger _logger;

    public LocalHub(HubOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        HubIdentifier.Require(options.TestDeviceId, "Test device ID");
        _directories = HubDirectories.Initialize(options.RootDirectory);
        _logger = new HubLogger(_directories.Log);
        _logger.Info($"Hub initialized device={options.TestDeviceId}");
    }

    public async Task<HubResult<HubHashCheckResult>> CheckMasterHashAsync(
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfiguredDevice(deviceId))
        {
            return HubResult<HubHashCheckResult>.UnknownDevice(
                $"Device '{deviceId}' is not configured for this local Hub.");
        }

        try
        {
            var uploads = Directory.EnumerateFiles(
                    _directories.Upload,
                    "*.zip",
                    SearchOption.TopDirectoryOnly)
                .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .ToArray();

            _logger.Info(
                $"Master hash check started device={deviceId} uploads={uploads.Length}");

            foreach (var upload in uploads)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ProcessUpload(upload);
            }

            var current = ReadCurrentManifestHash();
            _logger.Info(
                $"Master hash check completed device={deviceId} " +
                $"published={(current is not null)} hash={current ?? "none"}");
            return HubResult<HubHashCheckResult>.Success(
                new HubHashCheckResult(current, current is not null));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.Error($"Master hash check failed: {exception.Message}");
            return HubResult<HubHashCheckResult>.Failure(exception.Message);
        }
    }

    public HubResult<HubManifest> GetManifest(string deviceId, string masterHash)
    {
        if (!IsConfiguredDevice(deviceId))
        {
            return HubResult<HubManifest>.UnknownDevice(
                $"Device '{deviceId}' is not configured for this local Hub.");
        }

        if (!IsHash(masterHash))
        {
            return HubResult<HubManifest>.NotFound(
                $"Manifest hash '{masterHash}' is invalid.");
        }

        var document = ReadManifest(masterHash);
        if (document is null)
        {
            return HubResult<HubManifest>.NotFound(
                $"Manifest '{masterHash}' was not found.");
        }

        _logger.Info($"Manifest requested device={deviceId} hash={masterHash}");
        return HubResult<HubManifest>.Success(ToPublicManifest(document, masterHash));
    }

    public HubResult<HubFileContent> GetFile(
        string deviceId,
        string masterHash,
        string fileId)
    {
        var manifestResult = GetManifest(deviceId, masterHash);
        if (!manifestResult.IsSuccess || manifestResult.Value is null)
        {
            return new HubResult<HubFileContent>(
                manifestResult.Status,
                default,
                manifestResult.Error);
        }

        var file = manifestResult.Value.Modules
            .SelectMany(module => module.Files)
            .FirstOrDefault(candidate =>
                string.Equals(candidate.FileId, fileId, StringComparison.Ordinal));
        file ??= manifestResult.Value.Tasks
            .Select(task => new HubManifestFile(
                task.FileId,
                task.FileId,
                task.Sha256,
                task.Length))
            .FirstOrDefault(candidate =>
                string.Equals(candidate.FileId, fileId, StringComparison.Ordinal));

        if (file is null)
        {
            return HubResult<HubFileContent>.NotFound(
                $"File '{fileId}' was not found in manifest '{masterHash}'.");
        }

        var contentPath = Path.Combine(_directories.Content, file.Sha256);
        if (!File.Exists(contentPath))
        {
            return HubResult<HubFileContent>.Failure(
                $"Content for file '{fileId}' is missing from Hub storage.");
        }

        var content = File.ReadAllBytes(contentPath);
        _logger.Info(
            $"File requested device={deviceId} hash={masterHash} file={fileId}");
        return HubResult<HubFileContent>.Success(
            new HubFileContent(file.FileId, file.Sha256, content.LongLength, content));
    }

    private bool IsConfiguredDevice(string deviceId) =>
        string.Equals(deviceId, _options.TestDeviceId, StringComparison.OrdinalIgnoreCase);

    private void ProcessUpload(string uploadPath)
    {
        var uploadName = Path.GetFileName(uploadPath);
        _logger.Info($"Upload claimed file={uploadName}");

        bool committed;
        try
        {
            committed = ImportUpload(uploadPath);
        }
        catch (Exception exception)
        {
            var quarantineError = Quarantine(uploadPath, exception.Message);
            if (quarantineError is not null)
            {
                throw new InvalidOperationException(
                    $"Upload '{uploadName}' failed and could not be quarantined: " +
                    quarantineError.Message,
                    exception);
            }

            _logger.Error($"Upload rejected file={uploadName}: {exception.Message}");
            return;
        }

        try
        {
            File.Delete(uploadPath);
            _logger.Info($"Upload removed after commit file={uploadName}");
        }
        catch (Exception cleanupException)
        {
            _logger.Error(
                $"Upload committed but cleanup failed file={uploadName}: " +
                cleanupException.Message);
        }

        if (committed)
        {
            _logger.Info($"Upload published file={uploadName}");
        }
        else
        {
            _logger.Info($"Upload was an identical no-op file={uploadName}");
        }
    }

    private bool ImportUpload(string uploadPath)
    {
        var staging = Path.Combine(
            _directories.Staging,
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);

        try
        {
            ExtractZip(uploadPath, staging);
            var package = ReadPackage(staging);
            var current = ReadCurrentManifest() ??
                new HubManifestDocument(_options.TestDeviceId, [], []);
            var next = BuildNextManifest(package, current, staging);

            foreach (var file in package.AppFiles)
            {
                StoreContent(file.SourcePath, file.Sha256);
            }

            foreach (var task in package.Tasks)
            {
                StoreContent(task.ContentPath, task.Sha256);
            }

            var nextHash = ComputeMasterHash(next);
            var currentHash = ReadCurrentManifestHash();
            if (string.Equals(nextHash, currentHash, StringComparison.Ordinal))
            {
                return false;
            }

            Publish(next, nextHash);
            return true;
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, recursive: true);
                }
            }
            catch (Exception exception)
            {
                _logger.Error($"Staging cleanup failed: {exception.Message}");
            }
        }
    }

    private void ExtractZip(string uploadPath, string staging)
    {
        using var archive = ZipFile.OpenRead(uploadPath);
        if (archive.Entries.Count > _options.MaximumZipEntries)
        {
            throw new InvalidOperationException(
                $"ZIP contains {archive.Entries.Count} entries; maximum is " +
                $"{_options.MaximumZipEntries}.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        var hasPackage = false;

        foreach (var entry in archive.Entries)
        {
            var relativePath = NormalizeZipPath(entry.FullName);
            if (relativePath.Length == 0)
            {
                continue;
            }

            if (!seen.Add(relativePath))
            {
                throw new InvalidOperationException(
                    $"ZIP contains duplicate or case-colliding path '{relativePath}'.");
            }

            if (IsSymbolicLink(entry))
            {
                throw new InvalidOperationException(
                    $"ZIP entry '{relativePath}' is a link and is not allowed.");
            }

            var topLevel = relativePath.Split('/')[0];
            if (!string.Equals(relativePath, "package.json", StringComparison.OrdinalIgnoreCase) &&
                topLevel is not "app" and not "tasks")
            {
                throw new InvalidOperationException(
                    $"ZIP entry '{relativePath}' is outside package.json, app/, or tasks/.");
            }

            if (string.Equals(relativePath, "package.json", StringComparison.OrdinalIgnoreCase))
            {
                hasPackage = true;
            }

            if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
            {
                continue;
            }

            totalBytes = checked(totalBytes + entry.Length);
            if (totalBytes > _options.MaximumUncompressedBytes)
            {
                throw new InvalidOperationException(
                    $"ZIP exceeds the {_options.MaximumUncompressedBytes}-byte extraction limit.");
            }

            var destination = Path.GetFullPath(
                Path.Combine(staging, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            var stagingPrefix = Path.GetFullPath(staging) +
                Path.DirectorySeparatorChar;
            if (!destination.StartsWith(stagingPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"ZIP entry '{relativePath}' escapes the staging directory.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var source = entry.Open();
            using var target = new FileStream(
                destination,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None);
            source.CopyTo(target);
        }

        if (!hasPackage)
        {
            throw new InvalidOperationException("ZIP is missing root package.json.");
        }
    }

    private PackageData ReadPackage(string staging)
    {
        var packagePath = Path.Combine(staging, "package.json");
        var metadata = JsonSerializer.Deserialize<PackageMetadata>(
            File.ReadAllText(packagePath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (metadata is null)
        {
            throw new InvalidOperationException("package.json is empty or invalid.");
        }

        HubIdentifier.Require(metadata.Module, "Package module");
        var moduleId = metadata.Module!;
        var appPaths = Directory.Exists(Path.Combine(staging, "app"))
            ? Directory.EnumerateFiles(
                    Path.Combine(staging, "app"),
                    "*",
                    SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : [];
        var taskPaths = Directory.Exists(Path.Combine(staging, "tasks"))
            ? Directory.EnumerateFiles(
                    Path.Combine(staging, "tasks"),
                    "*",
                    SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : [];

        foreach (var path in taskPaths)
        {
            if (!string.Equals(Path.GetExtension(path), ".ini", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Task payload '{Path.GetFileName(path)}' is not an INI file.");
            }
        }

        var removeTasks = (metadata.RemoveTasks ?? [])
            .Select(task => task?.Trim())
            .ToArray();
        foreach (var taskId in removeTasks)
        {
            HubIdentifier.Require(taskId, "Removed task ID");
        }
        if (removeTasks.Distinct(StringComparer.OrdinalIgnoreCase).Count() !=
            removeTasks.Length)
        {
            throw new InvalidOperationException(
                "removeTasks contains duplicate or case-colliding task IDs.");
        }
        var validRemoveTasks = removeTasks.Select(task => task!).ToArray();

        var parsedTasks = new List<PackageTaskData>();
        var taskIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in taskPaths)
        {
            var parsed = HubTaskParser.Parse(path, moduleId);
            if (!taskIds.Add(parsed.Id))
            {
                throw new InvalidOperationException(
                    $"Task ID '{parsed.Id}' is duplicated in the package.");
            }

            parsedTasks.Add(new PackageTaskData(
                parsed.Id,
                parsed.ModuleId,
                parsed.Content,
                ComputeSha256(path),
                path));
        }

        if (appPaths.Length == 0 && parsedTasks.Count == 0 && removeTasks.Length == 0)
        {
            throw new InvalidOperationException(
                "Package must contain app files, task files, or removeTasks.");
        }

        PackageAppData? app = null;
        if (appPaths.Length > 0)
        {
            if (metadata.App is null)
            {
                throw new InvalidOperationException(
                    "App files require package.json app metadata.");
            }

            if (string.IsNullOrWhiteSpace(metadata.App.Version) ||
                string.IsNullOrWhiteSpace(metadata.App.Executable))
            {
                throw new InvalidOperationException(
                    "App metadata requires nonempty version and executable.");
            }

            var executable = NormalizeRelativePath(metadata.App.Executable);
            var executablePath = appPaths.FirstOrDefault(path =>
                string.Equals(
                    NormalizeRelativePath(Path.GetRelativePath(
                        Path.Combine(staging, "app"),
                        path)),
                    executable,
                    StringComparison.OrdinalIgnoreCase));
            if (executablePath is null)
            {
                throw new InvalidOperationException(
                    $"App executable '{metadata.App.Executable}' was not found under app/.");
            }

            var files = appPaths.Select(path =>
            {
                var relative = NormalizeRelativePath(Path.GetRelativePath(
                    Path.Combine(staging, "app"),
                    path));
                return new PackageFileData(
                    relative,
                    path,
                    ComputeSha256(path),
                    new FileInfo(path).Length);
            }).ToArray();

            app = new PackageAppData(
                metadata.App.Version,
                executable,
                files);
        }
        else if (metadata.App is not null)
        {
            throw new InvalidOperationException(
                "App metadata was supplied without app files.");
        }

        var removeSet = new HashSet<string>(
            validRemoveTasks,
            StringComparer.OrdinalIgnoreCase);
        if (parsedTasks.Any(task => removeSet.Contains(task.Id)))
        {
            throw new InvalidOperationException(
                "A task cannot be both upserted and removed in one package.");
        }

        return new PackageData(moduleId, app, parsedTasks, validRemoveTasks);
    }

    private HubManifestDocument BuildNextManifest(
        PackageData package,
        HubManifestDocument current,
        string staging)
    {
        var canonicalModuleId = current.Modules
            .FirstOrDefault(module =>
                string.Equals(module.Id, package.ModuleId, StringComparison.OrdinalIgnoreCase))
            ?.Id ?? package.ModuleId;
        var currentModule = current.Modules.FirstOrDefault(module =>
            string.Equals(module.Id, canonicalModuleId, StringComparison.OrdinalIgnoreCase));

        HubModuleDocument? selectedModule = currentModule;
        if (package.App is not null)
        {
            var candidate = CreateModuleDocument(
                canonicalModuleId,
                package.App,
                package.App.Files);
            var existing = FindModuleVersion(canonicalModuleId, package.App.Version);
            if (existing is not null)
            {
                if (!ModulesEqual(existing, candidate))
                {
                    throw new InvalidOperationException(
                        $"Module '{canonicalModuleId}' version '{package.App.Version}' " +
                        "already exists with different content.");
                }

                _logger.Info(
                    $"Identical module reimport is a no-op module={canonicalModuleId} " +
                    $"version={package.App.Version}");
            }
            else
            {
                selectedModule = candidate;
            }
        }
        else if (currentModule is null)
        {
            throw new InvalidOperationException(
                $"Tasks for module '{package.ModuleId}' cannot be imported before the module.");
        }

        var modules = current.Modules
            .Where(module => !string.Equals(
                module.Id,
                canonicalModuleId,
                StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (selectedModule is not null)
        {
            modules.Add(selectedModule);
        }

        var removeSet = new HashSet<string>(
            package.RemoveTasks,
            StringComparer.OrdinalIgnoreCase);
        var tasks = current.Tasks
            .Where(task => !removeSet.Contains(task.Id))
            .ToList();

        var existingTaskIds = new HashSet<string>(
            tasks.Select(task => task.Id),
            StringComparer.OrdinalIgnoreCase);
        foreach (var task in package.Tasks)
        {
            var existing = tasks.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, task.Id, StringComparison.OrdinalIgnoreCase));
            if (existing is not null &&
                !string.Equals(existing.ModuleId, canonicalModuleId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Task ID '{task.Id}' already belongs to module '{existing.ModuleId}'.");
            }

            var fileId = TaskFileId(canonicalModuleId, task.Id);
            var replacement = new HubTaskDocument(
                task.Id,
                canonicalModuleId,
                fileId,
                task.Sha256,
                task.Content.LongLength);
            tasks.RemoveAll(candidate =>
                string.Equals(candidate.Id, task.Id, StringComparison.OrdinalIgnoreCase));
            tasks.Add(replacement);
            existingTaskIds.Add(task.Id);
        }

        modules.Sort(CompareModule);
        tasks.Sort(CompareTask);
        return new HubManifestDocument(_options.TestDeviceId, modules, tasks);
    }

    private HubModuleDocument CreateModuleDocument(
        string moduleId,
        PackageAppData app,
        IReadOnlyList<PackageFileData> files)
    {
        var versionHash = ShortHash(app.Version);
        var manifestFiles = files
            .Select(file => new HubManifestFileDocument(
                $"modules/{moduleId}/{versionHash}/{file.RelativePath}",
                file.RelativePath,
                file.Sha256,
                file.Length))
            .OrderBy(file => file.FileId, StringComparer.Ordinal)
            .ToList();

        return new HubModuleDocument(
            moduleId,
            app.Version,
            app.Executable,
            manifestFiles);
    }

    private HubModuleDocument? FindModuleVersion(string moduleId, string version)
    {
        foreach (var snapshot in Directory.EnumerateFiles(
                     _directories.Snapshots,
                     "*.json",
                     SearchOption.TopDirectoryOnly))
        {
            var manifest = ReadManifest(Path.GetFileNameWithoutExtension(snapshot));
            var module = manifest?.Modules.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, moduleId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(candidate.Version, version, StringComparison.Ordinal));
            if (module is not null)
            {
                return module;
            }
        }

        return null;
    }

    private void StoreContent(string sourcePath, string sha256)
    {
        var destination = Path.Combine(_directories.Content, sha256);
        if (!File.Exists(destination))
        {
            File.Copy(sourcePath, destination);
        }
    }

    private void Publish(HubManifestDocument manifest, string masterHash)
    {
        var snapshotPath = Path.Combine(_directories.Snapshots, masterHash + ".json");
        if (!File.Exists(snapshotPath))
        {
            var temporarySnapshot = snapshotPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporarySnapshot, Serialize(manifest), Encoding.UTF8);
            File.Move(temporarySnapshot, snapshotPath);
        }

        var temporaryCurrent = _directories.Current + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temporaryCurrent, masterHash + Environment.NewLine, Encoding.UTF8);
        File.Move(temporaryCurrent, _directories.Current, overwrite: true);
    }

    private HubManifestDocument? ReadCurrentManifest() =>
        ReadCurrentManifestHash() is { } hash ? ReadManifest(hash) : null;

    private string? ReadCurrentManifestHash()
    {
        if (!File.Exists(_directories.Current))
        {
            return null;
        }

        var hash = File.ReadAllText(_directories.Current).Trim();
        return IsHash(hash) ? hash : null;
    }

    private HubManifestDocument? ReadManifest(string masterHash)
    {
        var path = Path.Combine(_directories.Snapshots, masterHash + ".json");
        if (!File.Exists(path))
        {
            return null;
        }

        return JsonSerializer.Deserialize<HubManifestDocument>(
            File.ReadAllText(path),
            JsonOptions);
    }

    private static HubManifest ToPublicManifest(
        HubManifestDocument document,
        string masterHash) =>
        new(
            document.DeviceId,
            masterHash,
            document.Modules
                .Select(module => new HubModule(
                    module.Id,
                    module.Version,
                    module.Executable,
                    module.Files
                        .Select(file => new HubManifestFile(
                            file.FileId,
                            file.RelativePath,
                            file.Sha256,
                            file.Length))
                        .ToArray()))
                .ToArray(),
            document.Tasks
                .Select(task => new HubTask(
                    task.Id,
                    task.ModuleId,
                    task.FileId,
                    task.Sha256,
                    task.Length))
                .ToArray());

    private static string ComputeMasterHash(HubManifestDocument manifest)
    {
        var bytes = Encoding.UTF8.GetBytes(Serialize(manifest));
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private static string Serialize(HubManifestDocument manifest) =>
        JsonSerializer.Serialize(manifest, JsonOptions);

    private static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string ShortHash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant()[..16];

    private static string TaskFileId(string moduleId, string taskId) =>
        $"tasks/{moduleId}/{taskId}.ini";

    private static bool ModulesEqual(HubModuleDocument left, HubModuleDocument right) =>
        string.Equals(left.Id, right.Id, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(left.Version, right.Version, StringComparison.Ordinal) &&
        string.Equals(left.Executable, right.Executable, StringComparison.Ordinal) &&
        left.Files.SequenceEqual(right.Files);

    private static int CompareModule(HubModuleDocument left, HubModuleDocument right) =>
        StringComparer.OrdinalIgnoreCase.Compare(left.Id, right.Id);

    private static int CompareTask(HubTaskDocument left, HubTaskDocument right) =>
        StringComparer.OrdinalIgnoreCase.Compare(left.Id, right.Id);

    private Exception? Quarantine(string uploadPath, string reason)
    {
        try
        {
            var token = $"{Path.GetFileNameWithoutExtension(uploadPath)}-" +
                        $"{DateTimeOffset.UtcNow:yyyyMMddTHHmmssfffZ}-" +
                        $"{Guid.NewGuid():N}";
            var errorPath = Path.Combine(_directories.Failed, token + ".error.txt");
            var zipPath = Path.Combine(_directories.Failed, token + ".zip");
            File.WriteAllText(errorPath, reason + Environment.NewLine, Encoding.UTF8);
            File.Move(uploadPath, zipPath);
            _logger.Info($"Upload quarantined zip={Path.GetFileName(zipPath)}");
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static bool IsHash(string? value) =>
        value is not null &&
        value.Length == 64 &&
        value.All(character => Uri.IsHexDigit(character));

    private static string NormalizeZipPath(string value)
    {
        var normalized = value.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) ||
            Path.IsPathRooted(normalized))
        {
            throw new InvalidOperationException(
                $"ZIP path '{value}' is absolute.");
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(part => part is "." or ".."))
        {
            throw new InvalidOperationException(
                $"ZIP path '{value}' contains traversal.");
        }

        return string.Join('/', parts);
    }

    private static string NormalizeRelativePath(string value)
    {
        var normalized = value.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) ||
            Path.IsPathRooted(normalized))
        {
            throw new InvalidOperationException(
                $"Relative path '{value}' is absolute.");
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(part => part is "." or ".."))
        {
            throw new InvalidOperationException(
                $"Relative path '{value}' contains traversal.");
        }

        return string.Join('/', parts);
    }

    private static bool IsSymbolicLink(ZipArchiveEntry entry)
    {
        var mode = (entry.ExternalAttributes >> 16) & 0xF000;
        return mode == 0xA000;
    }

    private sealed class HubLogger
    {
        public HubLogger(string directory)
        {
            KManager.Configure(
                new LocalKLogOptions { DirectoryPath = directory },
                "Orbital-Hub");
        }

        public void Info(string message)
        {
            using var log = KManager.NewInstance("Hub");
            log.Info(message);
        }

        public void Error(string message)
        {
            using var log = KManager.NewInstance("Hub");
            log.Error(message);
        }
    }

    private sealed record PackageData(
        string ModuleId,
        PackageAppData? App,
        IReadOnlyList<PackageTaskData> Tasks,
        IReadOnlyList<string> RemoveTasks)
    {
        public IReadOnlyList<PackageFileData> AppFiles =>
            App?.Files ?? Array.Empty<PackageFileData>();
    }

    private sealed record PackageAppData(
        string Version,
        string Executable,
        IReadOnlyList<PackageFileData> Files);

    private sealed record PackageFileData(
        string RelativePath,
        string SourcePath,
        string Sha256,
        long Length);

    private sealed record PackageTaskData(
        string Id,
        string ModuleId,
        byte[] Content,
        string Sha256,
        string ContentPath);

    private sealed class PackageMetadata
    {
        [JsonPropertyName("module")]
        public string? Module { get; set; }

        [JsonPropertyName("app")]
        public PackageAppMetadata? App { get; set; }

        [JsonPropertyName("removeTasks")]
        public List<string?>? RemoveTasks { get; set; }
    }

    private sealed class PackageAppMetadata
    {
        [JsonPropertyName("version")]
        public string? Version { get; set; }

        [JsonPropertyName("executable")]
        public string? Executable { get; set; }
    }

    private sealed record HubManifestDocument(
        string DeviceId,
        List<HubModuleDocument> Modules,
        List<HubTaskDocument> Tasks);

    private sealed record HubModuleDocument(
        string Id,
        string Version,
        string Executable,
        List<HubManifestFileDocument> Files);

    private sealed record HubManifestFileDocument(
        string FileId,
        string RelativePath,
        string Sha256,
        long Length);

    private sealed record HubTaskDocument(
        string Id,
        string ModuleId,
        string FileId,
        string Sha256,
        long Length);
}

public sealed class LocalHubClient(IOrbitalHubClient hub) : IOrbitalHubClient
{
    private readonly IOrbitalHubClient _hub = hub ?? throw new ArgumentNullException(nameof(hub));

    public Task<HubResult<HubHashCheckResult>> CheckMasterHashAsync(
        string deviceId,
        CancellationToken cancellationToken = default) =>
        _hub.CheckMasterHashAsync(deviceId, cancellationToken);

    public HubResult<HubManifest> GetManifest(string deviceId, string masterHash) =>
        _hub.GetManifest(deviceId, masterHash);

    public HubResult<HubFileContent> GetFile(
        string deviceId,
        string masterHash,
        string fileId) =>
        _hub.GetFile(deviceId, masterHash, fileId);
}
