using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Service;

public sealed class ProcessTaskExecutor : IScheduledTaskExecutor
{
    private readonly ModuleCatalog _modules;
    private readonly IModuleProcessRunner _processRunner;
    private readonly Action<string> _writeConsole;

    public ProcessTaskExecutor(
        ModuleCatalog modules,
        IModuleProcessRunner? processRunner = null,
        Action<string>? writeConsole = null)
    {
        _modules = modules ?? throw new ArgumentNullException(nameof(modules));
        _processRunner = processRunner ?? new WindowsModuleProcessRunner();
        _writeConsole = writeConsole ?? Console.WriteLine;
    }

    public async Task ExecuteAsync(
        ScheduledTaskDefinition definition,
        CancellationToken cancellationToken)
    {
        var module = _modules.Resolve(definition.ModuleReference!, definition.Id);
        _writeConsole(
            $"[MODULE] started task={definition.Id} module={module.Name}");

        var result = await _processRunner
            .RunAsync(module, cancellationToken)
            .ConfigureAwait(false);

        WriteOutput(definition, result.StandardOutput, "stdout");
        WriteOutput(definition, result.StandardError, "stderr");

        if (result.ExitCode != 0)
        {
            throw new ModuleExecutionException(
                module.Name,
                $"Process exited with code {result.ExitCode}." +
                FormatOutput(result.StandardOutput, result.StandardError));
        }

        _writeConsole(
            $"[MODULE] completed task={definition.Id} module={module.Name} exit=0");
    }

    private void WriteOutput(
        ScheduledTaskDefinition definition,
        string output,
        string stream)
    {
        if (!string.IsNullOrWhiteSpace(output))
        {
            _writeConsole($"[MODULE] task={definition.Id} {stream}: {output}");
        }
    }

    private static string FormatOutput(string standardOutput, string standardError)
    {
        var output = string.Join(
            " ",
            new[] { standardOutput, standardError }
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => $"output={value}"));
        return string.IsNullOrWhiteSpace(output) ? string.Empty : $" {output}";
    }
}
