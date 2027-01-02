using Murcex.Orbital.Logging;
using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Service;

public sealed class SchedulerKLogLogger : ISchedulerLogger
{
    private readonly object _sync = new();
    private readonly Dictionary<string, TaskLog> _taskLogs =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Action<string> _writeConsole;

    public SchedulerKLogLogger(Action<string>? writeConsole = null)
    {
        _writeConsole = writeConsole ?? Console.WriteLine;
    }

    public void Log(SchedulerLogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        WriteConsole(logEvent);

        try
        {
            switch (logEvent.Kind)
            {
                case SchedulerLogEventKind.CycleSummary:
                    LogCycleSummary(logEvent);
                    break;
                case SchedulerLogEventKind.Dispatch:
                    StartTask(logEvent);
                    break;
                case SchedulerLogEventKind.SkippedOverlap:
                    LogActiveTask(logEvent, $"Skipped overlap. {logEvent.Message}");
                    break;
                case SchedulerLogEventKind.Completed:
                    FinishTask(logEvent, success: true);
                    break;
                case SchedulerLogEventKind.Failed:
                case SchedulerLogEventKind.Cancelled:
                    FinishTask(logEvent, success: false);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(logEvent));
            }
        }
        catch (Exception exception)
        {
            _writeConsole(
                $"[LOGGER FAILURE] task={logEvent.TaskId} " +
                $"{exception.GetType().Name}: {exception.Message}");
            throw;
        }
    }

    private static void LogCycleSummary(SchedulerLogEvent logEvent)
    {
        using var log = KManager.NewInstance("Scheduler-Cycle");
        log.Info(BuildMessage(logEvent));
    }

    private void StartTask(SchedulerLogEvent logEvent)
    {
        lock (_sync)
        {
            if (_taskLogs.ContainsKey(logEvent.TaskId))
            {
                throw new InvalidOperationException(
                    $"A local log is already active for task '{logEvent.TaskId}'.");
            }

            var log = KManager.NewInstance($"Scheduler-{logEvent.TaskId}");
            log.Info(BuildMessage(logEvent));
            _taskLogs.Add(logEvent.TaskId, new TaskLog(log));
        }
    }

    private void LogActiveTask(SchedulerLogEvent logEvent, string message)
    {
        lock (_sync)
        {
            GetTaskLog(logEvent.TaskId).Log.Trace(message);
        }
    }

    private void FinishTask(SchedulerLogEvent logEvent, bool success)
    {
        TaskLog taskLog;
        lock (_sync)
        {
            taskLog = GetTaskLog(logEvent.TaskId);
            _taskLogs.Remove(logEvent.TaskId);
        }

        if (success)
        {
            taskLog.Log.Info(BuildMessage(logEvent));
        }
        else
        {
            var error = BuildMessage(logEvent);
            if (logEvent.Exception is not null)
            {
                error = $"{error} {logEvent.Exception.GetType().Name}: {logEvent.Exception.Message}";
            }

            taskLog.Log.Error(error);
        }

        taskLog.Log.Dispose();
    }

    private TaskLog GetTaskLog(string taskId)
    {
        if (!_taskLogs.TryGetValue(taskId, out var taskLog))
        {
            throw new InvalidOperationException(
                $"No active local log exists for task '{taskId}'.");
        }

        return taskLog;
    }

    private void WriteConsole(SchedulerLogEvent logEvent)
    {
        _writeConsole(
            $"[{DateTime.UtcNow:o}] {logEvent.Kind} task={logEvent.TaskId}" +
            (string.IsNullOrWhiteSpace(logEvent.Message)
                ? string.Empty
                : $" {logEvent.Message}") +
            (logEvent.Exception is null
                ? string.Empty
                : $" {logEvent.Exception.GetType().Name}: {logEvent.Exception.Message}"));
    }

    private static string BuildMessage(SchedulerLogEvent logEvent)
    {
        return $"event={logEvent.Kind}; task={logEvent.TaskId}; " +
               $"message={logEvent.Message ?? "none"}";
    }

    private sealed record TaskLog(IKLog Log);
}
