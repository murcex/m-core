using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Murcex.Orbital.Agent;

internal sealed class AgentProcessRunner
{
    private const int MaximumOutputCharacters = 8192;

    public async Task RunAsync(
        AgentManager.ManagedModule module,
        string taskId,
        IReadOnlyDictionary<string, string>? arguments,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException(
                "Managed module supervision requires Windows Job Objects.");
        }

        if (!File.Exists(module.ExecutablePath))
        {
            throw new InvalidOperationException(
                $"Managed executable '{module.ExecutablePath}' is missing.");
        }

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = module.ExecutablePath,
                WorkingDirectory = module.VersionDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        foreach (var argument in arguments ??
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))
        {
            process.StartInfo.ArgumentList.Add($"--{argument.Key}");
            process.StartInfo.ArgumentList.Add(
                ResolveArgument(
                    argument.Value,
                    taskId,
                    module));
        }

        process.StartInfo.Environment["ORBITAL_TASK_ID"] = taskId;
        process.StartInfo.Environment["ORBITAL_MODULE_ID"] = module.Id;
        process.StartInfo.Environment["ORBITAL_MODULE_ROOT"] =
            module.VersionDirectory;
        process.StartInfo.Environment["ORBITAL_MODULE_STORAGE"] =
            module.StorageDirectory;

        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("The module process did not start.");
            }
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' could not start module '{module.Id}': " +
                exception.Message,
                exception);
        }

        using var job = WindowsJob.Attach(process, taskId, module.Id);
        var standardOutput = ReadOutputAsync(process.StandardOutput);
        var standardError = ReadOutputAsync(process.StandardError);

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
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
                throw new InvalidOperationException(
                    $"Task '{taskId}' module '{module.Id}' could not be terminated: " +
                    exception.Message,
                    exception);
            }

            await Task.WhenAll(standardOutput, standardError).ConfigureAwait(false);
            throw new OperationCanceledException(
                $"Task '{taskId}' module '{module.Id}' was cancelled.",
                cancellationToken);
        }

        var output = await standardOutput.ConfigureAwait(false);
        var error = await standardError.ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' module '{module.Id}' exited with code " +
                $"{process.ExitCode}. {output} {error}".Trim());
        }
    }

    private static string ResolveArgument(
        string value,
        string taskId,
        AgentManager.ManagedModule module)
    {
        var resolved = value
            .Replace("${ORBITAL_TASK_ID}", taskId, StringComparison.Ordinal)
            .Replace("${ORBITAL_MODULE_ID}", module.Id, StringComparison.Ordinal)
            .Replace(
                "${ORBITAL_MODULE_ROOT}",
                module.VersionDirectory,
                StringComparison.Ordinal)
            .Replace(
                "${ORBITAL_MODULE_STORAGE}",
                module.StorageDirectory,
                StringComparison.Ordinal);
        if (resolved.Contains("${", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' contains an unsupported argument token.");
        }

        return resolved;
    }

    private static async Task<string> ReadOutputAsync(StreamReader reader)
    {
        var output = new StringBuilder();
        var buffer = new char[1024];
        var truncated = false;
        while (true)
        {
            var count = await reader.ReadAsync(buffer, 0, buffer.Length)
                .ConfigureAwait(false);
            if (count == 0)
            {
                break;
            }

            if (output.Length < MaximumOutputCharacters)
            {
                var remaining = MaximumOutputCharacters - output.Length;
                output.Append(buffer, 0, Math.Min(remaining, count));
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

internal sealed class WindowsJob : IDisposable
{
    private const int JobObjectExtendedLimitInformationClass = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private readonly SafeJobHandle _handle;

    private WindowsJob(SafeJobHandle handle)
    {
        _handle = handle;
    }

    public static WindowsJob Attach(Process process, string taskId, string moduleId)
    {
        var handle = CreateJobObject(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            throw new InvalidOperationException(
                $"Task '{taskId}' could not create a Windows Job Object for module " +
                $"'{moduleId}'. Win32 error {Marshal.GetLastWin32Error()}.");
        }

        var limits = new JobObjectExtendedLimitInformation
        {
            BasicLimitInformation = new JobObjectBasicLimitInformation
            {
                LimitFlags = JobObjectLimitKillOnJobClose
            }
        };
        if (!SetInformationJobObject(
                handle,
                JobObjectExtendedLimitInformationClass,
                ref limits,
                (uint)Marshal.SizeOf<JobObjectExtendedLimitInformation>()))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            KillProcess(process);
            throw new InvalidOperationException(
                $"Task '{taskId}' could not configure process supervision for module " +
                $"'{moduleId}'. Win32 error {error}.");
        }

        if (!AssignProcessToJobObject(handle, process.Handle))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            KillProcess(process);
            throw new InvalidOperationException(
                $"Task '{taskId}' could not associate module '{moduleId}' with its " +
                $"Job Object. Win32 error {error}.");
        }

        return new WindowsJob(handle);
    }

    public void Dispose() => _handle.Dispose();

    private static void KillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }
        catch
        {
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeJobHandle CreateJobObject(
        IntPtr attributes,
        string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(
        SafeJobHandle job,
        int informationClass,
        ref JobObjectExtendedLimitInformation information,
        uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(
        SafeJobHandle job,
        IntPtr process);

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle() => CloseHandle(handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
