using System.Diagnostics;
using System.Text;

namespace Murcex.Orbital.Service;

public sealed record ModuleProcessResult(int ExitCode, string StandardOutput, string StandardError);

public interface IModuleProcessRunner
{
    Task<ModuleProcessResult> RunAsync(
        ModuleInstallation module,
        CancellationToken cancellationToken);
}

public sealed class WindowsModuleProcessRunner : IModuleProcessRunner
{
    private const int MaximumOutputCharacters = 8192;

    public async Task<ModuleProcessResult> RunAsync(
        ModuleInstallation module,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = module.ExecutablePath,
                Arguments = module.Arguments,
                WorkingDirectory = module.DirectoryPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        try
        {
            if (!process.Start())
            {
                throw new ModuleExecutionException(
                    module.Name,
                    "The module process did not start.");
            }
        }
        catch (ModuleExecutionException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new ModuleExecutionException(
                module.Name,
                $"The module process could not start: {exception.Message}",
                exception);
        }

        var standardOutput = ReadOutputAsync(process.StandardOutput);
        var standardError = ReadOutputAsync(process.StandardError);

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Exception? terminationFailure = null;
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                await process.WaitForExitAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                terminationFailure = exception;
            }

            await Task.WhenAll(standardOutput, standardError).ConfigureAwait(false);
            if (terminationFailure is not null)
            {
                throw new ModuleExecutionException(
                    module.Name,
                    $"The module process could not be terminated after cancellation: " +
                    terminationFailure.Message,
                    terminationFailure);
            }

            throw new OperationCanceledException(
                $"Module '{module.Name}' was terminated after cancellation.",
                cancellationToken);
        }

        var result = new ModuleProcessResult(
            process.ExitCode,
            await standardOutput.ConfigureAwait(false),
            await standardError.ConfigureAwait(false));
        return result;
    }

    private static async Task<string> ReadOutputAsync(StreamReader reader)
    {
        var output = new StringBuilder();
        var buffer = new char[1024];
        var truncated = false;

        while (true)
        {
            var count = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
            if (count == 0)
            {
                break;
            }

            if (output.Length < MaximumOutputCharacters)
            {
                var remaining = MaximumOutputCharacters - output.Length;
                output.Append(buffer, 0, Math.Min(count, remaining));
                truncated |= count > remaining;
            }
            else
            {
                truncated = true;
            }
        }

        if (truncated)
        {
            output.Append(" [output truncated]");
        }

        return output.ToString().Trim();
    }
}

public sealed class ModuleExecutionException : Exception
{
    public ModuleExecutionException(string moduleName, string message, Exception? innerException = null)
        : base($"Module '{moduleName}': {message}", innerException)
    {
    }
}
