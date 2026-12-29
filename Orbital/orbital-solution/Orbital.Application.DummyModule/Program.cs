using Murcex.Orbital.DummyModule;

try
{
    var configurationPath = Path.Combine(AppContext.BaseDirectory, "Config.ini");
    var configuration = DummyModuleConfiguration.Load(configurationPath);
    DummyModuleRunner.Run(configuration);
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Dummy module failed: {exception.Message}");
    return 1;
}
