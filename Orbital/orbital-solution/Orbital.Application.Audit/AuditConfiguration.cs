using Implements.Configuration;

namespace Murcex.Orbital.Audit;

public sealed record AuditConfiguration(string LogDirectory)
{
    public static AuditConfiguration Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A configuration path is required.", nameof(path));
        }

        var configurationPath = Path.GetFullPath(path);
        if (!File.Exists(configurationPath))
        {
            throw new FileNotFoundException(
                $"Audit configuration file '{configurationPath}' was not found.",
                configurationPath);
        }

        using var utility = new ConfigurationUtility();
        var configuration = utility.Deserialize(File.ReadAllLines(configurationPath).ToList());

        if (!configuration.TryGetValue("application", out var application))
        {
            throw new InvalidOperationException(
                "Audit configuration is missing the [application] section.");
        }

        if (!application.TryGetValue("log_directory", out var rawLogDirectory) ||
            string.IsNullOrWhiteSpace(rawLogDirectory))
        {
            throw new InvalidOperationException(
                "Audit configuration is missing application.log_directory.");
        }

        var configurationDirectory = Path.GetDirectoryName(configurationPath)
            ?? Directory.GetCurrentDirectory();
        var logDirectory = Path.GetFullPath(rawLogDirectory, configurationDirectory);

        if (File.Exists(logDirectory))
        {
            throw new InvalidOperationException(
                $"Configured log directory '{logDirectory}' is a file.");
        }

        return new AuditConfiguration(logDirectory);
    }
}
