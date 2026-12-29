using Implements.Configuration;

namespace Murcex.Orbital.DummyModule;

public sealed record DummyModuleConfiguration(string OutputDirectory)
{
    public static DummyModuleConfiguration Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A module configuration path is required.", nameof(path));
        }

        var configurationPath = Path.GetFullPath(path);
        if (!File.Exists(configurationPath))
        {
            throw new FileNotFoundException(
                $"Dummy module configuration '{configurationPath}' was not found.",
                configurationPath);
        }

        using var utility = new ConfigurationUtility();
        var configuration = utility.Deserialize(File.ReadAllLines(configurationPath).ToList());
        if (!configuration.TryGetValue("application", out var application) ||
            !application.TryGetValue("output_directory", out var rawOutputDirectory) ||
            string.IsNullOrWhiteSpace(rawOutputDirectory))
        {
            throw new InvalidOperationException(
                "Dummy module configuration requires application.output_directory.");
        }

        var outputDirectory = Path.GetFullPath(
            rawOutputDirectory,
            Path.GetDirectoryName(configurationPath) ?? Directory.GetCurrentDirectory());
        if (File.Exists(outputDirectory))
        {
            throw new InvalidOperationException(
                $"Dummy module output directory '{outputDirectory}' is a file.");
        }

        Directory.CreateDirectory(outputDirectory);
        return new DummyModuleConfiguration(outputDirectory);
    }
}
