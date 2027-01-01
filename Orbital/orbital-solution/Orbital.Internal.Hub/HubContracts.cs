namespace Murcex.Orbital.Hub;

public enum HubResultStatus
{
    Success,
    UnknownDevice,
    NotFound,
    Error
}

public sealed record HubResult<T>(
    HubResultStatus Status,
    T? Value = default,
    string? Error = null)
{
    public bool IsSuccess => Status == HubResultStatus.Success;

    public static HubResult<T> Success(T value) =>
        new(HubResultStatus.Success, value);

    public static HubResult<T> UnknownDevice(string message) =>
        new(HubResultStatus.UnknownDevice, default, message);

    public static HubResult<T> NotFound(string message) =>
        new(HubResultStatus.NotFound, default, message);

    public static HubResult<T> Failure(string message) =>
        new(HubResultStatus.Error, default, message);
}

public sealed record HubHashCheckResult(
    string? MasterHash,
    bool HasPublication);

public sealed record HubManifest(
    string DeviceId,
    string MasterHash,
    IReadOnlyList<HubModule> Modules,
    IReadOnlyList<HubTask> Tasks);

public sealed record HubModule(
    string Id,
    string Version,
    string Executable,
    IReadOnlyList<HubManifestFile> Files);

public sealed record HubTask(
    string Id,
    string ModuleId,
    string FileId,
    string Sha256,
    long Length);

public sealed record HubManifestFile(
    string FileId,
    string RelativePath,
    string Sha256,
    long Length);

public sealed record HubFileContent(
    string FileId,
    string Sha256,
    long Length,
    byte[] Content);

public interface IOrbitalHubClient
{
    Task<HubResult<HubHashCheckResult>> CheckMasterHashAsync(
        string deviceId,
        CancellationToken cancellationToken = default);

    HubResult<HubManifest> GetManifest(string deviceId, string masterHash);

    HubResult<HubFileContent> GetFile(
        string deviceId,
        string masterHash,
        string fileId);
}

public sealed record HubOptions(
    string RootDirectory,
    string TestDeviceId,
    int MaximumZipEntries = 1_000,
    long MaximumUncompressedBytes = 100 * 1024 * 1024);
