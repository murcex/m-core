namespace Murcex.Orbital.Agent;

public sealed record AgentHome(
    string RootDirectory,
    string ManagedModulesDirectory,
    string ManagedTasksDirectory,
    string StorageDirectory,
    string LogsDirectory,
    string StateDirectory,
    string StagingDirectory)
{
    public static AgentHome Initialize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("An Agent home directory is required.", nameof(path));
        }

        try
        {
            var root = Path.GetFullPath(path);
            if (File.Exists(root))
            {
                throw new InvalidOperationException(
                    $"Agent home '{root}' is a file, not a directory.");
            }

            var managed = Path.Combine(root, "managed");
            var modules = Path.Combine(managed, "modules");
            var tasks = Path.Combine(managed, "tasks");
            var storage = Path.Combine(root, "storage");
            var logs = Path.Combine(root, "logs");
            var state = Path.Combine(root, "state");
            var staging = Path.Combine(root, "staging");
            foreach (var directory in new[]
                     { root, managed, modules, tasks, storage, logs, state, staging })
            {
                Directory.CreateDirectory(directory);
            }

            return new AgentHome(root, modules, tasks, storage, logs, state, staging);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                $"Agent home path '{path}' is invalid.",
                exception);
        }
        catch (NotSupportedException exception)
        {
            throw new InvalidOperationException(
                $"Agent home path '{path}' is invalid.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new InvalidOperationException(
                $"Agent home '{path}' is not accessible.",
                exception);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException(
                $"Agent home '{path}' could not be initialized.",
                exception);
        }
    }
}

internal static class AgentPath
{
    public static string SafeCombine(string root, string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) ||
            Path.IsPathRooted(normalized))
        {
            throw new InvalidOperationException(
                $"Managed relative path '{relativePath}' is absolute.");
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(part => part is "." or ".."))
        {
            throw new InvalidOperationException(
                $"Managed relative path '{relativePath}' contains traversal.");
        }

        var path = Path.GetFullPath(Path.Combine(
            root,
            normalized.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Managed relative path '{relativePath}' escapes its owner.");
        }

        return path;
    }
}
