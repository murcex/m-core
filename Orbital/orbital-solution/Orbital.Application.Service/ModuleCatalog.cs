namespace Murcex.Orbital.Service;

public sealed record ModuleInstallation(
    string Name,
    string DirectoryPath,
    string ExecutablePath,
    string Arguments = "");

public sealed class ModuleCatalog
{
    private readonly Dictionary<string, string> _directories;

    private ModuleCatalog(string modulesDirectory, Dictionary<string, string> directories)
    {
        ModulesDirectory = modulesDirectory;
        _directories = directories;
    }

    public string ModulesDirectory { get; }

    public static ModuleCatalog Create(string modulesDirectory)
    {
        if (!Directory.Exists(modulesDirectory))
        {
            throw new InvalidOperationException(
                $"Modules directory '{modulesDirectory}' does not exist.");
        }

        var directories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in Directory.GetDirectories(modulesDirectory))
        {
            var name = Path.GetFileName(directory);
            if (!directories.TryAdd(name, directory))
            {
                throw new InvalidOperationException(
                    $"Module directories '{directories[name]}' and '{directory}' " +
                    "have the same name ignoring case.");
            }
        }

        return new ModuleCatalog(modulesDirectory, directories);
    }

    public ModuleInstallation Resolve(string moduleReference, string? taskId = null)
    {
        ValidateModuleName(moduleReference, taskId);

        if (!_directories.TryGetValue(moduleReference, out var directory))
        {
            throw new InvalidOperationException(
                $"Module '{moduleReference}' for task '{taskId ?? "unknown"}' " +
                $"was not found beneath '{ModulesDirectory}'.");
        }

        var executable = Path.Combine(directory, moduleReference + ".exe");
        if (!File.Exists(executable))
        {
            throw new InvalidOperationException(
                $"Module '{moduleReference}' for task '{taskId ?? "unknown"}' " +
                $"is missing its executable '{executable}'.");
        }

        return new ModuleInstallation(moduleReference, directory, executable);
    }

    private static void ValidateModuleName(string moduleReference, string? taskId)
    {
        if (string.IsNullOrWhiteSpace(moduleReference) ||
            Path.IsPathRooted(moduleReference) ||
            moduleReference is "." or ".." ||
            moduleReference.Contains(Path.DirectorySeparatorChar) ||
            moduleReference.Contains(Path.AltDirectorySeparatorChar) ||
            moduleReference.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidOperationException(
                $"Module reference '{moduleReference}' for task '{taskId ?? "unknown"}' " +
                "must be a simple module name.");
        }
    }
}
