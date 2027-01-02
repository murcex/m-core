namespace Murcex.Orbital.Service;

public sealed record ServiceHome(
    string RootDirectory,
    string SystemDirectory,
    string ModulesDirectory,
    string TasksDirectory,
    string LogsDirectory)
{
    public static ServiceHome Initialize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("An Service home directory is required.", nameof(path));
        }

        string root;
        try
        {
            root = Path.GetFullPath(path);
            if (File.Exists(root))
            {
                throw new InvalidOperationException(
                    $"Service home '{root}' is a file, not a directory.");
            }

            Directory.CreateDirectory(root);
            var system = Path.Combine(root, "system");
            var modules = Path.Combine(root, "modules");
            var tasks = Path.Combine(root, "tasks");
            var logs = Path.Combine(root, "logs");
            Directory.CreateDirectory(system);
            Directory.CreateDirectory(modules);
            Directory.CreateDirectory(tasks);
            Directory.CreateDirectory(logs);

            return new ServiceHome(root, system, modules, tasks, logs);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                $"Service home path '{path}' is invalid.",
                exception);
        }
        catch (NotSupportedException exception)
        {
            throw new InvalidOperationException(
                $"Service home path '{path}' is invalid.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new InvalidOperationException(
                $"Service home '{path}' is not accessible.",
                exception);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException(
                $"Service home '{path}' could not be initialized.",
                exception);
        }
    }
}
