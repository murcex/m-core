using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Scheduler;

public sealed class OrbitalScheduler
{
    private readonly object _sync = new();
    private readonly IOrbitalClock _clock;
    private readonly IScheduledTaskExecutor _executor;
    private readonly ISchedulerLogger _logger;
    private readonly Dictionary<string, ScheduleState> _states;
    private readonly HashSet<Task> _activeRuns = [];

    public OrbitalScheduler(
        IEnumerable<ScheduledTaskDefinition> definitions,
        IScheduledTaskExecutor executor,
        IOrbitalClock clock,
        ISchedulerLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(clock);

        _clock = clock;
        _executor = executor;
        _logger = logger ?? NullSchedulerLogger.Instance;

        var startup = clock.UtcNow;
        _states = TaskDefinitionValidator
            .Validate(definitions)
            .ToDictionary(
                definition => definition.Id!,
                definition => new ScheduleState(definition, CalculateInitialDue(definition, startup)),
                StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyCollection<string> ActiveTaskIds
    {
        get
        {
            lock (_sync)
            {
                return _states.Values
                    .Where(state => state.IsActive)
                    .Select(state => state.Definition.Id!)
                    .ToArray();
            }
        }
    }

    public DateTimeOffset GetNextDueUtc(string taskId)
    {
        if (string.IsNullOrWhiteSpace(taskId))
        {
            throw new ArgumentException("A task ID is required.", nameof(taskId));
        }

        lock (_sync)
        {
            if (!_states.TryGetValue(taskId, out var state))
            {
                throw new KeyNotFoundException($"Task '{taskId}' was not found.");
            }

            return state.NextDueUtc;
        }
    }

    public void ApplyDefinitions(IEnumerable<ScheduledTaskDefinition> definitions)
    {
        var validated = TaskDefinitionValidator
            .Validate(definitions)
            .ToDictionary(
                definition => definition.Id!,
                StringComparer.OrdinalIgnoreCase);
        var now = _clock.UtcNow;

        lock (_sync)
        {
            foreach (var state in _states.Values.ToArray())
            {
                if (validated.TryGetValue(state.Definition.Id!, out var replacement))
                {
                    state.Definition = replacement;
                    state.IsRetired = false;
                    if (!state.IsActive)
                    {
                        state.NextDueUtc = CalculateInitialDue(replacement, now);
                    }

                    validated.Remove(replacement.Id!);
                }
                else if (state.IsActive)
                {
                    state.IsRetired = true;
                }
                else
                {
                    _states.Remove(state.Definition.Id!);
                }
            }

            foreach (var definition in validated.Values)
            {
                _states.Add(
                    definition.Id!,
                    new ScheduleState(
                        definition,
                        CalculateInitialDue(definition, now)));
            }
        }
    }

    public Task CheckDueTasksAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dispatches = new List<ScheduleState>();
        var now = _clock.UtcNow;

        lock (_sync)
        {
            foreach (var state in _states.Values)
            {
                if (state.NextDueUtc > now)
                {
                    continue;
                }

                AdvanceToFuture(state, now);

                if (state.IsActive)
                {
                    _logger.Log(new SchedulerLogEvent(
                        SchedulerLogEventKind.SkippedOverlap,
                        state.Definition.Id!,
                        "The task was already active when its schedule became due."));
                    continue;
                }

                state.IsActive = true;
                _logger.Log(new SchedulerLogEvent(
                    SchedulerLogEventKind.Dispatch,
                    state.Definition.Id!,
                    $"Dispatching module '{state.Definition.ModuleReference}'."));
                dispatches.Add(state);
            }
        }

        foreach (var state in dispatches)
        {
            StartRun(state, cancellationToken);
        }

        _logger.Log(new SchedulerLogEvent(
            SchedulerLogEventKind.CycleSummary,
            "__scheduler_cycle",
            dispatches.Count == 0
                ? "Scheduler cycle completed; zero jobs to run; ending 1-minute cycle."
                : $"Scheduler cycle completed; started {dispatches.Count} " +
                  $"job{(dispatches.Count == 1 ? string.Empty : "s")}: " +
                  $"{string.Join(", ", dispatches.Select(state => state.Definition.Id))}."));

        return Task.CompletedTask;
    }

    public async Task WaitForActiveRunsAsync()
    {
        Task[] activeRuns;
        lock (_sync)
        {
            activeRuns = _activeRuns.ToArray();
        }

        await Task.WhenAll(activeRuns).ConfigureAwait(false);
    }

    private void StartRun(ScheduleState state, CancellationToken cancellationToken)
    {
        var run = ExecuteAsync(state, cancellationToken);
        lock (_sync)
        {
            _activeRuns.Add(run);
        }

        _ = run.ContinueWith(
            completedRun =>
            {
                lock (_sync)
                {
                    _activeRuns.Remove(completedRun);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task ExecuteAsync(ScheduleState state, CancellationToken cancellationToken)
    {
        try
        {
            await _executor.ExecuteAsync(state.Definition, cancellationToken).ConfigureAwait(false);
            _logger.Log(new SchedulerLogEvent(
                SchedulerLogEventKind.Completed,
                state.Definition.Id!,
                "The task completed."));
        }
        catch (OperationCanceledException exception)
        {
            _logger.Log(new SchedulerLogEvent(
                SchedulerLogEventKind.Cancelled,
                state.Definition.Id!,
                "The task was cancelled.",
                exception));
        }
        catch (Exception exception)
        {
            _logger.Log(new SchedulerLogEvent(
                SchedulerLogEventKind.Failed,
                state.Definition.Id!,
                "The task failed.",
                exception));
        }
        finally
        {
            lock (_sync)
            {
                if (state.IsRetired)
                {
                    _states.Remove(state.Definition.Id!);
                }
                else
                {
                    state.IsActive = false;
                }
            }
        }
    }

    private static DateTimeOffset CalculateInitialDue(
        ScheduledTaskDefinition definition,
        DateTimeOffset startup)
    {
        if (definition.Interval.HasValue)
        {
            var utcStart = startup.UtcDateTime;
            var dayStart = new DateTimeOffset(utcStart.Date, TimeSpan.Zero);
            var elapsedTicks = startup.UtcTicks - dayStart.UtcTicks;
            var slots = elapsedTicks / definition.Interval.Value.Ticks + 1;
            return dayStart.AddTicks(slots * definition.Interval.Value.Ticks);
        }

        var dailyTime = definition.DailyUtcTime!.Value;
        var candidate = new DateTimeOffset(
            startup.UtcDateTime.Date.Add(dailyTime.ToTimeSpan()),
            TimeSpan.Zero);

        return candidate > startup ? candidate : candidate.AddDays(1);
    }

    private static void AdvanceToFuture(ScheduleState state, DateTimeOffset now)
    {
        if (state.Definition.Interval is { } interval)
        {
            var elapsedTicks = now.UtcTicks - state.NextDueUtc.UtcTicks;
            var intervalsToAdvance = elapsedTicks < 0
                ? 1
                : elapsedTicks / interval.Ticks + 1;
            state.NextDueUtc = state.NextDueUtc.AddTicks(interval.Ticks * intervalsToAdvance);
            return;
        }

        do
        {
            state.NextDueUtc = state.NextDueUtc.AddDays(1);
        }
        while (state.NextDueUtc <= now);
    }

    private sealed class ScheduleState(
        ScheduledTaskDefinition definition,
        DateTimeOffset nextDueUtc)
    {
        public ScheduledTaskDefinition Definition { get; set; } = definition;

        public DateTimeOffset NextDueUtc { get; set; } = nextDueUtc;

        public bool IsActive { get; set; }

        public bool IsRetired { get; set; }
    }

    private sealed class NullSchedulerLogger : ISchedulerLogger
    {
        public static NullSchedulerLogger Instance { get; } = new();

        public void Log(SchedulerLogEvent logEvent)
        {
        }
    }
}
