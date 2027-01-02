using Implements.Configuration;

namespace Murcex.Orbital.Service;

public sealed record ServiceConfiguration(string LogDirectory)
{
    public static ServiceConfiguration Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A configuration path is required.", nameof(path));
        }

        var configurationPath = Path.GetFullPath(path);
        if (!File.Exists(configurationPath))
        {
            throw new FileNotFoundException(
                $"Service configuration file '{configurationPath}' was not found.",
                configurationPath);
        }

        using var utility = new ConfigurationUtility();
        var configuration = utility.Deserialize(File.ReadAllLines(configurationPath).ToList());

        if (!configuration.TryGetValue("application", out var application))
        {
            throw new InvalidOperationException(
                "Service configuration is missing the [application] section.");
        }

        if (!application.TryGetValue("log_directory", out var rawLogDirectory) ||
            string.IsNullOrWhiteSpace(rawLogDirectory))
        {
            throw new InvalidOperationException(
                "Service configuration is missing application.log_directory.");
        }

        var configurationDirectory = Path.GetDirectoryName(configurationPath)
            ?? Directory.GetCurrentDirectory();
        var logDirectory = Path.GetFullPath(rawLogDirectory, configurationDirectory);

        if (File.Exists(logDirectory))
        {
            throw new InvalidOperationException(
                $"Configured log directory '{logDirectory}' is a file.");
        }

        return new ServiceConfiguration(logDirectory);
    }
}
