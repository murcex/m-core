using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Murcex.Orbital.Hub;
using Murcex.Orbital.Logging;
using Murcex.Orbital.Scheduler;
using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Agent;

public sealed record AgentOptions(
    string HomeDirectory,
    string DeviceId);

public sealed class AgentManager
{
    public const string HubCheckTaskId = "__orbital_system_hub_check";
    public const string CleanupTaskId = "__orbital_system_cleanup";

    private readonly object _sync = new();
    private readonly SemaphoreSlim _operation = new(1, 1);
    private readonly IOrbitalHubClient _hub;
    private readonly AgentOptions _options;
    private readonly AgentHome _home;
    private readonly AgentStateStore _state;
    private readonly AgentLogger _logger;
    private readonly IOrbitalClock _clock;
    private readonly Dictionary<string, ManagedModule> _modules =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _activeModuleReferences =
        new(StringComparer.OrdinalIgnoreCase);

    private OrbitalScheduler? _scheduler;
    private IReadOnlyList<ScheduledTaskDefinition> _userDefinitions = [];
    private bool _dispatchBlocked = true;

    public AgentManager(
        IOrbitalHubClient hub,
        AgentOptions options,
        IOrbitalClock clock)
    {
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _home = AgentHome.Initialize(options.HomeDirectory);
        _state = new AgentStateStore(_home);
        _logger = new AgentLogger(_home.LogsDirectory);
        _logger.Info($"Agent initialized device={options.DeviceId}");
    }

    public AgentHome Home => _home;

    public bool DispatchBlocked
    {
        get
        {
            lock (_sync)
            {
                return _dispatchBlocked;
            }
        }
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await ReconcileAsync(cancellationToken).ConfigureAwait(false);
    }

    public OrbitalScheduler CreateScheduler(ISchedulerLogger? logger = null)
    {
        lock (_sync)
        {
            return _scheduler ??= new OrbitalScheduler(
                BuildSchedulerDefinitions(),
                new AgentSchedulerExecutor(this),
                _clock,
                logger);
        }
    }

    public async Task RunHubCheckAsync(CancellationToken cancellationToken)
    {
        await ReconcileAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RunCleanupAsync(CancellationToken cancellationToken)
    {
        await _operation.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            CleanupRetiredVersions();
        }
        finally
        {
            _operation.Release();
        }
    }

    internal bool TryAcquireModule(
        ScheduledTaskDefinition definition,
        out ModuleRunLease? lease)
    {
        lock (_sync)
        {
            if (_dispatchBlocked ||
                !_modules.TryGetValue(definition.ModuleReference!, out var module))
            {
                lease = null;
                return false;
            }

            _activeModuleReferences[module.VersionDirectory] =
                _activeModuleReferences.GetValueOrDefault(module.VersionDirectory) + 1;
            lease = new ModuleRunLease(this, module);
            return true;
        }
    }

    internal async Task ExecuteModuleAsync(
        ModuleRunLease lease,
        ScheduledTaskDefinition definition,
        CancellationToken cancellationToken)
    {
        await new AgentProcessRunner().RunAsync(
                lease.Module,
                definition.Id!,
                definition.Arguments,
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal void ReleaseModule(ModuleRunLease lease)
    {
        lock (_sync)
        {
            if (!_activeModuleReferences.TryGetValue(
                    lease.Module.VersionDirectory,
                    out var count))
            {
                return;
            }

            if (count <= 1)
            {
                _activeModuleReferences.Remove(lease.Module.VersionDirectory);
            }
            else
            {
                _activeModuleReferences[lease.Module.VersionDirectory] = count - 1;
            }
        }
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        await _operation.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var check = await _hub
                .CheckMasterHashAsync(_options.DeviceId, cancellationToken)
                .ConfigureAwait(false);
            if (check.Status == HubResultStatus.UnknownDevice)
            {
                BlockDispatch($"Unknown device: {check.Error}");
                return;
            }

            if (!check.IsSuccess || check.Value is null)
            {
                await RecoverOfflineAsync(
                        check.Error ?? "Hub check failed.",
                        cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            if (!check.Value.HasPublication || check.Value.MasterHash is null)
            {
                await RecoverOfflineAsync(
                        "Hub has no publication for the configured device.",
                        cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            var desired = _state.DesiredManifest;
            if (desired is null ||
                !string.Equals(
                    desired.MasterHash,
                    check.Value.MasterHash,
                    StringComparison.Ordinal))
            {
                var manifestResult = _hub.GetManifest(
                    _options.DeviceId,
                    check.Value.MasterHash);
                if (!manifestResult.IsSuccess || manifestResult.Value is null)
                {
                    BlockDispatch(
                        $"Manifest retrieval failed: {manifestResult.Error}");
                    return;
                }

                ValidateManifest(manifestResult.Value);
                desired = manifestResult.Value;
                _state.SaveDesired(desired);
                _logger.Info($"Desired manifest persisted hash={desired.MasterHash}");
            }

            try
            {
                ValidateManifest(desired);
                PrepareAndActivate(desired, cancellationToken);
            }
            catch (Exception exception)
            {
                BlockDispatch($"Update failed hash={desired.MasterHash}: {exception.Message}");
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            BlockDispatch($"Agent reconciliation failed: {exception.Message}");
        }
        finally
        {
            ApplySchedulerDefinitions();
            _logger.Info(
                $"Reconciliation completed blocked={DispatchBlocked} " +
                $"applied={_state.AppliedHash ?? "none"}");
            _operation.Release();
        }
    }

    private async Task RecoverOfflineAsync(
        string reason,
        CancellationToken cancellationToken)
    {
        _logger.Error(reason);
        if (_state.PendingHash is not null)
        {
            BlockDispatch(
                $"Recovery is blocked by incomplete update '{_state.PendingHash}'.");
            return;
        }

        var applied = _state.AppliedManifest;
        if (applied is null || _state.AppliedHash is null)
        {
            BlockDispatch("No verified applied state is available.");
            return;
        }

        if (!string.Equals(_state.AppliedHash, applied.MasterHash, StringComparison.Ordinal))
        {
            BlockDispatch("Applied state markers are inconsistent.");
            return;
        }

        try
        {
            ValidateManifest(applied);
            PrepareLocalState(applied);
            ActivateInMemoryState(applied);
        }
        catch (Exception exception)
        {
            BlockDispatch($"Offline inventory verification failed: {exception.Message}");
        }

        await Task.CompletedTask;
    }

    private void PrepareAndActivate(
        HubManifest manifest,
        CancellationToken cancellationToken)
    {
        _state.SavePending(manifest.MasterHash);
        var staging = Path.Combine(
            _home.StagingDirectory,
            manifest.MasterHash + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);

        try
        {
            var taskContents = new Dictionary<string, byte[]>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var module in manifest.Modules)
            {
                PrepareModule(manifest, module, staging, cancellationToken);
            }

            foreach (var task in manifest.Tasks)
            {
                var destination = AgentPath.SafeCombine(
                    _home.ManagedTasksDirectory,
                    task.Id + ".ini");
                var content = EnsureFile(
                    manifest,
                    task.FileId,
                    task.Sha256,
                    task.Length,
                    destination,
                    staging,
                    cancellationToken);
                taskContents[task.Id] = content;
                var stagedTask = AgentPath.SafeCombine(
                    staging,
                    $"tasks\\{task.Id}.ini");
                Directory.CreateDirectory(Path.GetDirectoryName(stagedTask)!);
                File.WriteAllBytes(stagedTask, content);
            }

            var definitions = manifest.Tasks
                .Select(task => AgentTaskParser.Parse(
                    task.Id,
                    task.ModuleId,
                    taskContents[task.Id]))
                .ToArray();

            ActivateStagedFiles(manifest, staging);
            ActivateInMemoryState(manifest, definitions);
            _state.SaveApplied(manifest);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    private void PrepareLocalState(HubManifest manifest)
    {
        foreach (var module in manifest.Modules)
        {
            VerifyModuleFiles(module);
        }

        foreach (var task in manifest.Tasks)
        {
            var path = AgentPath.SafeCombine(
                _home.ManagedTasksDirectory,
                task.Id + ".ini");
            VerifyFile(path, task.Sha256, task.Length);
        }
    }

    private void PrepareModule(
        HubManifest manifest,
        HubModule module,
        string staging,
        CancellationToken cancellationToken)
    {
        var versionDirectory = ModuleVersionDirectory(module);
        var finalDirectory = AgentPath.SafeCombine(
            _home.ManagedModulesDirectory,
            $"{module.Id}\\{ShortHash(module.Version)}");
        var valid = Directory.Exists(finalDirectory);
        if (valid)
        {
            try
            {
                VerifyModuleFiles(module);
            }
            catch
            {
                if (IsModuleInUse(finalDirectory))
                {
                    throw new InvalidOperationException(
                        $"Managed module version '{versionDirectory}' is in use and invalid.");
                }

                Directory.Delete(finalDirectory, recursive: true);
                valid = false;
            }
        }

        if (valid)
        {
            RemoveUnexpectedModuleFiles(module, finalDirectory);
            return;
        }

        var stageDirectory = AgentPath.SafeCombine(
            staging,
            $"modules\\{module.Id}\\{ShortHash(module.Version)}");
        Directory.CreateDirectory(stageDirectory);
        foreach (var file in module.Files)
        {
            var destination = AgentPath.SafeCombine(stageDirectory, file.RelativePath);
            var content = EnsureFile(
                manifest,
                file.FileId,
                file.Sha256,
                file.Length,
                AgentPath.SafeCombine(finalDirectory, file.RelativePath),
                staging,
                cancellationToken);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllBytes(destination, content);
        }
    }

    private byte[] EnsureFile(
        HubManifest manifest,
        string fileId,
        string expectedHash,
        long expectedLength,
        string existingPath,
        string staging,
        CancellationToken cancellationToken)
    {
        if (File.Exists(existingPath))
        {
            try
            {
                VerifyFile(existingPath, expectedHash, expectedLength);
                return File.ReadAllBytes(existingPath);
            }
            catch (Exception exception)
            {
                _logger.Error($"Managed file changed path={existingPath}: {exception.Message}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var response = _hub.GetFile(_options.DeviceId, manifest.MasterHash, fileId);
        if (!response.IsSuccess || response.Value is null)
        {
            throw new InvalidOperationException(
                $"Hub file retrieval failed for '{fileId}': {response.Error}");
        }

        if (!string.Equals(response.Value.Sha256, expectedHash, StringComparison.OrdinalIgnoreCase) ||
            response.Value.Length != expectedLength ||
            !string.Equals(
                ComputeSha256(response.Value.Content),
                expectedHash,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Hub file '{fileId}' failed hash or length verification.");
        }

        _logger.Info($"Downloaded file={fileId} hash={expectedHash}");
        return response.Value.Content;
    }

    private void ActivateStagedFiles(HubManifest manifest, string staging)
    {
        foreach (var module in manifest.Modules)
        {
            var stage = AgentPath.SafeCombine(
                staging,
                $"modules\\{module.Id}\\{ShortHash(module.Version)}");
            if (!Directory.Exists(stage))
            {
                continue;
            }

            var destination = ModuleVersionDirectory(module);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (Directory.Exists(destination))
            {
                if (IsModuleInUse(destination))
                {
                    throw new InvalidOperationException(
                        $"Cannot replace in-use module version '{destination}'.");
                }

                Directory.Delete(destination, recursive: true);
            }

            Directory.Move(stage, destination);
        }

        var stagedTasks = Path.Combine(staging, "tasks");
        if (Directory.Exists(stagedTasks))
        {
            foreach (var stagedTask in Directory.EnumerateFiles(stagedTasks, "*.ini"))
            {
                var taskId = Path.GetFileNameWithoutExtension(stagedTask);
                var destination = AgentPath.SafeCombine(
                    _home.ManagedTasksDirectory,
                    taskId + ".ini");
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Move(stagedTask, destination, overwrite: true);
            }
        }

        var expectedTasks = manifest.Tasks
            .Select(task => task.Id + ".ini")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var taskFile in Directory.EnumerateFiles(
                     _home.ManagedTasksDirectory,
                     "*.ini",
                     SearchOption.TopDirectoryOnly))
        {
            if (expectedTasks.Contains(Path.GetFileName(taskFile)))
            {
                continue;
            }

            File.Delete(taskFile);
            _logger.Error($"Unexpected managed task removed path={taskFile}");
        }
    }

    private void RemoveUnexpectedModuleFiles(HubModule module, string directory)
    {
        var expected = module.Files
            .Select(file => Path.GetFullPath(
                AgentPath.SafeCombine(directory, file.RelativePath)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(
                     directory,
                     "*",
                     SearchOption.AllDirectories))
        {
            if (expected.Contains(Path.GetFullPath(path)))
            {
                continue;
            }

            File.Delete(path);
            _logger.Error($"Unexpected managed module file removed path={path}");
        }
    }

    private void ActivateInMemoryState(
        HubManifest manifest,
        IReadOnlyList<ScheduledTaskDefinition>? definitions = null)
    {
        var modules = manifest.Modules.ToDictionary(
            module => module.Id,
            module => new ManagedModule(
                module.Id,
                module.Version,
                ModuleVersionDirectory(module),
                AgentPath.SafeCombine(
                    ModuleVersionDirectory(module),
                    module.Executable),
                AgentPath.SafeCombine(
                    _home.StorageDirectory,
                    module.Id)),
            StringComparer.OrdinalIgnoreCase);
        foreach (var module in modules.Values)
        {
            Directory.CreateDirectory(module.StorageDirectory);
        }

        var userDefinitions = definitions ??
            manifest.Tasks
                .Select(task => AgentTaskParser.Parse(
                    task.Id,
                    task.ModuleId,
                    File.ReadAllBytes(AgentPath.SafeCombine(
                        _home.ManagedTasksDirectory,
                        task.Id + ".ini"))))
                .ToArray();

        lock (_sync)
        {
            _modules.Clear();
            foreach (var module in modules)
            {
                _modules.Add(module.Key, module.Value);
            }

            _userDefinitions = userDefinitions;
            _dispatchBlocked = false;
        }

        _logger.Info($"Desired state activated hash={manifest.MasterHash}");
    }

    private void BlockDispatch(string reason)
    {
        lock (_sync)
        {
            _dispatchBlocked = true;
            _userDefinitions = [];
        }

        _logger.Error($"Module dispatch blocked: {reason}");
    }

    private IReadOnlyList<ScheduledTaskDefinition> BuildSchedulerDefinitions()
    {
        lock (_sync)
        {
            var definitions = new List<ScheduledTaskDefinition>
            {
                new(
                    HubCheckTaskId,
                    "__orbital_system_hub_check",
                    TimeSpan.FromMinutes(15)),
                new(
                    CleanupTaskId,
                    "__orbital_system_cleanup",
                    DailyUtcTime: new TimeOnly(3, 0))
            };
            if (!_dispatchBlocked)
            {
                definitions.AddRange(_userDefinitions);
            }

            return definitions;
        }
    }

    private void ApplySchedulerDefinitions()
    {
        OrbitalScheduler? scheduler;
        lock (_sync)
        {
            scheduler = _scheduler;
        }

        scheduler?.ApplyDefinitions(BuildSchedulerDefinitions());
    }

    private void CleanupRetiredVersions()
    {
        var desired = _state.DesiredManifest;
        if (desired is null)
        {
            _logger.Info("Cleanup skipped because no desired manifest is available.");
            return;
        }

        if (_state.PendingHash is not null ||
            Directory.EnumerateFileSystemEntries(_home.StagingDirectory).Any())
        {
            _logger.Info(
                "Cleanup skipped because an update is pending or staged work exists.");
            return;
        }

        var required = desired.Modules
            .Select(ModuleVersionDirectory)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(_home.ManagedModulesDirectory))
        {
            return;
        }

        foreach (var moduleDirectory in Directory.GetDirectories(
                     _home.ManagedModulesDirectory))
        {
            foreach (var versionDirectory in Directory.GetDirectories(moduleDirectory))
            {
                if (required.Contains(versionDirectory))
                {
                    continue;
                }

                if (IsModuleInUse(versionDirectory))
                {
                    _logger.Info($"Cleanup skipped in-use version={versionDirectory}");
                    continue;
                }

                try
                {
                    Directory.Delete(versionDirectory, recursive: true);
                    _logger.Info($"Retired module version removed path={versionDirectory}");
                }
                catch (Exception exception)
                {
                    _logger.Error(
                        $"Retired module cleanup failed path={versionDirectory}: " +
                        exception.Message);
                }
            }
        }

        CleanupRetiredModuleStorage(
            desired.Modules.Select(module => module.Id).ToHashSet(
                StringComparer.OrdinalIgnoreCase));
    }

    private void CleanupRetiredModuleStorage(ISet<string> desiredModuleIds)
    {
        if (!Directory.Exists(_home.StorageDirectory))
        {
            return;
        }

        foreach (var storageDirectory in Directory.GetDirectories(
                     _home.StorageDirectory))
        {
            var moduleId = Path.GetFileName(storageDirectory);
            if (desiredModuleIds.Contains(moduleId))
            {
                continue;
            }

            var managedModuleDirectory = AgentPath.SafeCombine(
                _home.ManagedModulesDirectory,
                moduleId);
            if (Directory.Exists(managedModuleDirectory) &&
                Directory.EnumerateDirectories(managedModuleDirectory).Any())
            {
                _logger.Info(
                    $"Module storage cleanup skipped because retained versions exist " +
                    $"module={moduleId}");
                continue;
            }

            if (HasActiveModuleReference(moduleId))
            {
                _logger.Info(
                    $"Module storage cleanup skipped because a run is active " +
                    $"module={moduleId}");
                continue;
            }

            try
            {
                Directory.Delete(storageDirectory, recursive: true);
                _logger.Info(
                    $"Retired module storage removed module={moduleId} " +
                    $"path={storageDirectory}");
            }
            catch (Exception exception)
            {
                _logger.Error(
                    $"Retired module storage cleanup failed module={moduleId}: " +
                    exception.Message);
            }
        }
    }

    private bool HasActiveModuleReference(string moduleId)
    {
        var moduleRoot = Path.GetFullPath(
            AgentPath.SafeCombine(_home.ManagedModulesDirectory, moduleId)) +
            Path.DirectorySeparatorChar;
        lock (_sync)
        {
            return _activeModuleReferences.Keys.Any(path =>
                path.StartsWith(moduleRoot, StringComparison.OrdinalIgnoreCase));
        }
    }

    private bool IsModuleInUse(string versionDirectory)
    {
        lock (_sync)
        {
            return _activeModuleReferences.ContainsKey(versionDirectory);
        }
    }

    private void VerifyModuleFiles(HubModule module)
    {
        var versionDirectory = ModuleVersionDirectory(module);
        foreach (var file in module.Files)
        {
            VerifyFile(
                AgentPath.SafeCombine(versionDirectory, file.RelativePath),
                file.Sha256,
                file.Length);
        }

        var executable = AgentPath.SafeCombine(versionDirectory, module.Executable);
        if (!File.Exists(executable))
        {
            throw new InvalidOperationException(
                $"Managed executable '{executable}' is missing.");
        }
    }

    private void ValidateManifest(HubManifest manifest)
    {
        if (!string.Equals(
                manifest.DeviceId,
                _options.DeviceId,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Manifest belongs to device '{manifest.DeviceId}', not '{_options.DeviceId}'.");
        }

        var modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in manifest.Modules)
        {
            RequireIdentifier(module.Id, "Module ID");
            if (!modules.Add(module.Id))
            {
                throw new InvalidOperationException(
                    $"Manifest contains duplicate module '{module.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(module.Version))
            {
                throw new InvalidOperationException(
                    $"Module '{module.Id}' has an empty version.");
            }

            AgentPath.SafeCombine(
                _home.ManagedModulesDirectory,
                $"{module.Id}\\{ShortHash(module.Version)}");
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in module.Files)
            {
                AgentPath.SafeCombine(
                    _home.ManagedModulesDirectory,
                    $"{module.Id}\\{ShortHash(module.Version)}\\{file.RelativePath}");
                RequireHash(file.Sha256, file.FileId);
                if (!files.Add(file.RelativePath))
                {
                    throw new InvalidOperationException(
                        $"Module '{module.Id}' contains duplicate file '{file.RelativePath}'.");
                }
            }

            if (!files.Contains(module.Executable))
            {
                throw new InvalidOperationException(
                    $"Module '{module.Id}' executable '{module.Executable}' is not in its files.");
            }
        }

        var tasks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var task in manifest.Tasks)
        {
            RequireIdentifier(task.Id, "Task ID");
            if (task.Id is HubCheckTaskId or CleanupTaskId)
            {
                throw new InvalidOperationException(
                    $"Task ID '{task.Id}' is reserved for the Agent.");
            }

            if (!tasks.Add(task.Id))
            {
                throw new InvalidOperationException(
                    $"Manifest contains duplicate task '{task.Id}'.");
            }

            if (!modules.Contains(task.ModuleId))
            {
                throw new InvalidOperationException(
                    $"Task '{task.Id}' references unknown module '{task.ModuleId}'.");
            }

            RequireHash(task.Sha256, task.FileId);
            AgentPath.SafeCombine(_home.ManagedTasksDirectory, task.Id + ".ini");
        }
    }

    private static void RequireIdentifier(string value, string description)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length > 64 ||
            !value.All(character =>
                character is >= 'A' and <= 'Z' ||
                character is >= 'a' and <= 'z' ||
                character is >= '0' and <= '9' ||
                character is '.' or '_' or '-') ||
            !char.IsLetterOrDigit(value[0]))
        {
            throw new InvalidOperationException(
                $"{description} '{value}' is unsafe.");
        }
    }

    private static void RequireHash(string value, string description)
    {
        if (value.Length != 64 || !value.All(Uri.IsHexDigit))
        {
            throw new InvalidOperationException(
                $"Hash for '{description}' is invalid.");
        }
    }

    private static void VerifyFile(string path, string expectedHash, long expectedLength)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Managed file '{path}' is missing.", path);
        }

        var info = new FileInfo(path);
        if (info.Length != expectedLength)
        {
            throw new InvalidOperationException(
                $"Managed file '{path}' has length {info.Length}, expected {expectedLength}.");
        }

        using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        if (!string.Equals(hash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Managed file '{path}' has hash {hash}, expected {expectedHash}.");
        }
    }

    private string ModuleVersionDirectory(HubModule module) =>
        AgentPath.SafeCombine(
            _home.ManagedModulesDirectory,
            $"{module.Id}\\{ShortHash(module.Version)}");

    private static string ShortHash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant()[..16];

    private static string ComputeSha256(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    private sealed class AgentLogger
    {
        public AgentLogger(string directory)
        {
            KManager.Configure(
                new LocalKLogOptions { DirectoryPath = directory },
                "Orbital-Agent");
        }

        public void Info(string message)
        {
            using var log = KManager.NewInstance("Agent");
            log.Info(message);
        }

        public void Error(string message)
        {
            using var log = KManager.NewInstance("Agent");
            log.Error(message);
        }
    }

    internal sealed record ManagedModule(
        string Id,
        string Version,
        string VersionDirectory,
        string ExecutablePath,
        string StorageDirectory);

    internal sealed class ModuleRunLease(
        AgentManager manager,
        ManagedModule module) : IDisposable
    {
        public ManagedModule Module { get; } = module;

        public void Dispose() => manager.ReleaseModule(this);
    }

    private sealed class AgentSchedulerExecutor(AgentManager manager)
        : IScheduledTaskExecutor
    {
        public async Task ExecuteAsync(
            ScheduledTaskDefinition definition,
            CancellationToken cancellationToken)
        {
            if (definition.Id == HubCheckTaskId)
            {
                await manager.RunHubCheckAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            if (definition.Id == CleanupTaskId)
            {
                await manager.RunCleanupAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            if (!manager.TryAcquireModule(definition, out var lease) || lease is null)
            {
                throw new InvalidOperationException(
                    $"Module task '{definition.Id}' is blocked or not verified.");
            }

            using (lease)
            {
                await manager.ExecuteModuleAsync(
                        lease,
                        definition,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }
}
