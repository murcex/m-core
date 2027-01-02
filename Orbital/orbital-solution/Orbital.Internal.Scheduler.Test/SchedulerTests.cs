using Murcex.Orbital.Scheduler;
using Murcex.Orbital.Scheduler.Interface;
using Murcex.Orbital.Scheduler.Models;

namespace Murcex.Orbital.Scheduler.Test;

[TestClass]
public sealed class SchedulerTests
{
    [TestMethod]
    public void ValidSchedulesInitializeWithExpectedFirstDueTimes()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 1, 1, 0, 0, TimeSpan.Zero));
        var scheduler = CreateScheduler(
            clock,
            new ScheduledTaskDefinition("interval", "module-a", TimeSpan.FromMinutes(10)),
            new ScheduledTaskDefinition("daily", "module-b", DailyUtcTime: new TimeOnly(1, 0)));

        Assert.AreEqual(
            clock.UtcNow.AddMinutes(10),
            scheduler.GetNextDueUtc("interval"));
        Assert.AreEqual(
            clock.UtcNow.AddDays(1),
            scheduler.GetNextDueUtc("daily"));
    }

    [TestMethod]
    public void IntervalSchedulesUseStrictUtcBoundaries()
    {
        var clock = new TestClock(
            new DateTimeOffset(2026, 1, 1, 2, 2, 0, TimeSpan.Zero));
        var scheduler = CreateScheduler(
            clock,
            new ScheduledTaskDefinition("five", "module", TimeSpan.FromMinutes(5)));

        Assert.AreEqual(
            new DateTimeOffset(2026, 1, 1, 2, 5, 0, TimeSpan.Zero),
            scheduler.GetNextDueUtc("five"));

        clock.UtcNow = new DateTimeOffset(
            2026,
            1,
            1,
            2,
            5,
            0,
            TimeSpan.Zero);
        scheduler.ApplyDefinitions(
            [new ScheduledTaskDefinition("five", "module", TimeSpan.FromMinutes(5))]);

        Assert.AreEqual(
            new DateTimeOffset(2026, 1, 1, 2, 10, 0, TimeSpan.Zero),
            scheduler.GetNextDueUtc("five"));
    }

    [TestMethod]
    public void ApplyingDefinitionsRetainsActiveMarkerAcrossRemovalAndReintroduction()
    {
        var clock = new TestClock(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var execution = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var scheduler = new OrbitalScheduler(
            [new ScheduledTaskDefinition("task", "module", TimeSpan.FromMinutes(1))],
            new RecordingExecutor((_, _) => execution.Task),
            clock);

        clock.UtcNow = new DateTimeOffset(
            2026,
            1,
            1,
            0,
            1,
            0,
            TimeSpan.Zero);
        _ = scheduler.CheckDueTasksAsync();
        scheduler.ApplyDefinitions([]);
        scheduler.ApplyDefinitions(
            [new ScheduledTaskDefinition("task", "module-v2", TimeSpan.FromMinutes(5))]);

        Assert.IsTrue(scheduler.ActiveTaskIds.Contains("task"));
        execution.SetResult(null);
    }

    [TestMethod]
    public void InvalidAndDuplicateDefinitionsAreRejected()
    {
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var executor = new RecordingExecutor();

        AssertArgumentException(() => CreateScheduler(
            clock,
            new ScheduledTaskDefinition("", "module")));
        AssertArgumentException(() => CreateScheduler(
            clock,
            new ScheduledTaskDefinition("task", "")));
        AssertArgumentException(() => CreateScheduler(
            clock,
            new ScheduledTaskDefinition("task", "module")));
        AssertArgumentException(() => CreateScheduler(
            clock,
            new ScheduledTaskDefinition("task", "module", TimeSpan.FromMinutes(2))));
        AssertArgumentException(() => CreateScheduler(
            clock,
            new ScheduledTaskDefinition(
                "task",
                "module",
                DailyUtcTime: new TimeOnly(1, 0, 1))));
        AssertArgumentException(() => CreateScheduler(
            clock,
            new ScheduledTaskDefinition(
                "task",
                "module",
                TimeSpan.FromMinutes(1),
                new TimeOnly(1, 0))));
        AssertArgumentException(() => CreateScheduler(
            clock,
            new ScheduledTaskDefinition("task", "module", TimeSpan.FromMinutes(10)),
            new ScheduledTaskDefinition("TASK", "other", TimeSpan.FromMinutes(15))));

        _ = executor;
    }

    [TestMethod]
    public async Task TasksAreNotDispatchedBeforeTheyAreDue()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var executor = new RecordingExecutor();
        var scheduler = CreateScheduler(
            clock,
            executor,
            new ScheduledTaskDefinition("task", "module", TimeSpan.FromMinutes(10)));

        await scheduler.CheckDueTasksAsync();
        Assert.AreEqual(0, executor.Count);

        clock.UtcNow = clock.UtcNow.AddMinutes(10);
        await scheduler.CheckDueTasksAsync();
        await executor.WaitForCountAsync(1);
        Assert.AreEqual("task", executor.Definitions.Single().Id);
    }

    [TestMethod]
    public async Task CycleSummaryReportsZeroJobsWhenNothingIsDue()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var logger = new RecordingLogger();
        var scheduler = CreateScheduler(
            clock,
            new RecordingExecutor(),
            logger,
            new ScheduledTaskDefinition("task", "module", TimeSpan.FromMinutes(10)));

        await scheduler.CheckDueTasksAsync();

        var summary = logger.Events.Single(
            logEvent => logEvent.Kind == SchedulerLogEventKind.CycleSummary);
        StringAssert.Contains(summary.Message, "zero jobs to run");
    }

    [TestMethod]
    public async Task CycleSummaryReportsStartedJobNames()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var logger = new RecordingLogger();
        var scheduler = CreateScheduler(
            clock,
            new RecordingExecutor(),
            logger,
            new ScheduledTaskDefinition("first", "module", TimeSpan.FromMinutes(1)),
            new ScheduledTaskDefinition("second", "module", TimeSpan.FromMinutes(1)));

        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        await scheduler.CheckDueTasksAsync();

        var summary = logger.Events.Single(
            logEvent => logEvent.Kind == SchedulerLogEventKind.CycleSummary);
        StringAssert.Contains(summary.Message, "started 2 jobs");
        StringAssert.Contains(summary.Message, "first");
        StringAssert.Contains(summary.Message, "second");
    }

    [TestMethod]
    public async Task DelayedChecksDispatchOnceAndAdvancePastOverdueOccurrences()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var executor = new RecordingExecutor();
        var scheduler = CreateScheduler(
            clock,
            executor,
            new ScheduledTaskDefinition("task", "module", TimeSpan.FromMinutes(10)));

        clock.UtcNow = clock.UtcNow.AddMinutes(35);
        await scheduler.CheckDueTasksAsync();
        await executor.WaitForCountAsync(1);

        Assert.AreEqual(1, executor.Count);
        Assert.AreEqual(clock.UtcNow.AddMinutes(5), scheduler.GetNextDueUtc("task"));
    }

    [TestMethod]
    public async Task ActiveTaskSkipsOverlapAndRunsAgainAfterCompletion()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var execution = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = new RecordingExecutor((_, _) => execution.Task);
        var logger = new RecordingLogger();
        var scheduler = new OrbitalScheduler(
            [new ScheduledTaskDefinition("task", "module", TimeSpan.FromMinutes(10))],
            executor,
            clock,
            logger);

        clock.UtcNow = clock.UtcNow.AddMinutes(10);
        await scheduler.CheckDueTasksAsync();
        await executor.WaitForCountAsync(1);

        clock.UtcNow = clock.UtcNow.AddMinutes(10);
        await scheduler.CheckDueTasksAsync();
        Assert.AreEqual(1, executor.Count);
        Assert.IsTrue(logger.Events.Any(logEvent =>
            logEvent.Kind == SchedulerLogEventKind.SkippedOverlap));

        execution.SetResult(null);
        await WaitUntilAsync(() => scheduler.ActiveTaskIds.Count == 0);

        clock.UtcNow = clock.UtcNow.AddMinutes(10);
        await scheduler.CheckDueTasksAsync();
        await executor.WaitForCountAsync(2);
        Assert.AreEqual(2, executor.Count);
    }

    [TestMethod]
    public async Task DifferentTasksRunConcurrentlyAndFailuresClearActiveState()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var first = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var executor = new RecordingExecutor((definition, _) =>
            definition.Id == "failing"
                ? Task.FromException(new InvalidOperationException("expected"))
                : first.Task);
        var logger = new RecordingLogger();
        var scheduler = new OrbitalScheduler(
            [
                new ScheduledTaskDefinition("running", "module-a", TimeSpan.FromMinutes(10)),
                new ScheduledTaskDefinition("failing", "module-b", TimeSpan.FromMinutes(10))
            ],
            executor,
            clock,
            logger);

        clock.UtcNow = clock.UtcNow.AddMinutes(10);
        await scheduler.CheckDueTasksAsync();
        await executor.WaitForCountAsync(2);
        await WaitUntilAsync(() => !scheduler.ActiveTaskIds.Contains("failing"));

        Assert.IsTrue(scheduler.ActiveTaskIds.Contains("running"));
        Assert.IsTrue(executor.Definitions.Any(definition => definition.Id == "failing"));
        Assert.IsTrue(logger.Events.Any(logEvent =>
            logEvent.Kind == SchedulerLogEventKind.Failed &&
            logEvent.TaskId == "failing"));

        first.SetResult(null);
        await WaitUntilAsync(() => scheduler.ActiveTaskIds.Count == 0);
    }

    [TestMethod]
    public void RestartResetsIntervalAnchorAndDailyExactStartMovesToNextDay()
    {
        var startup = new DateTimeOffset(2026, 1, 1, 1, 0, 0, TimeSpan.Zero);
        var clock = new TestClock(startup);
        var first = CreateScheduler(
            clock,
            new ScheduledTaskDefinition("interval", "module", TimeSpan.FromMinutes(10)),
            new ScheduledTaskDefinition("daily", "module", DailyUtcTime: new TimeOnly(1, 0)));

        clock.UtcNow = startup.AddMinutes(5);
        var restarted = CreateScheduler(
            clock,
            new ScheduledTaskDefinition("interval", "module", TimeSpan.FromMinutes(10)),
            new ScheduledTaskDefinition("daily", "module", DailyUtcTime: new TimeOnly(1, 0)));

        Assert.AreEqual(startup.AddMinutes(10), first.GetNextDueUtc("interval"));
        Assert.AreEqual(startup.AddMinutes(10), restarted.GetNextDueUtc("interval"));
        Assert.AreEqual(startup.AddDays(1), restarted.GetNextDueUtc("daily"));
    }

    private static OrbitalScheduler CreateScheduler(
        TestClock clock,
        params ScheduledTaskDefinition[] definitions)
    {
        return CreateScheduler(clock, new RecordingExecutor(), definitions);
    }

    private static OrbitalScheduler CreateScheduler(
        TestClock clock,
        IScheduledTaskExecutor executor,
        params ScheduledTaskDefinition[] definitions)
    {
        return new OrbitalScheduler(definitions, executor, clock);
    }

    private static OrbitalScheduler CreateScheduler(
        TestClock clock,
        IScheduledTaskExecutor executor,
        ISchedulerLogger logger,
        params ScheduledTaskDefinition[] definitions)
    {
        return new OrbitalScheduler(definitions, executor, clock, logger);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(1);
        }

        Assert.Fail("Condition was not reached before the timeout.");
    }

    private static void AssertArgumentException(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }

        Assert.Fail("Expected an ArgumentException.");
    }

    private sealed class TestClock(DateTimeOffset utcNow) : IOrbitalClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    private sealed class RecordingExecutor(
        Func<ScheduledTaskDefinition, CancellationToken, Task>? handler = null)
        : IScheduledTaskExecutor
    {
        private readonly object _sync = new();
        private readonly Func<ScheduledTaskDefinition, CancellationToken, Task> _handler =
            handler ?? ((_, _) => Task.CompletedTask);
        private readonly List<ScheduledTaskDefinition> _definitions = [];
        private readonly TaskCompletionSource<object?> _changed =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<ScheduledTaskDefinition> Definitions
        {
            get
            {
                lock (_sync)
                {
                    return _definitions.ToArray();
                }
            }

        }

        public int Count
        {
            get
            {
                lock (_sync)
                {
                    return _definitions.Count;
                }
            }
        }

        public Task ExecuteAsync(
            ScheduledTaskDefinition definition,
            CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                _definitions.Add(definition);
                _changed.TrySetResult(null);
            }

            return _handler(definition, cancellationToken);
        }

        public async Task WaitForCountAsync(int expectedCount)
        {
            while (Count < expectedCount)
            {
                await _changed.Task;
            }
        }
    }

    private sealed class RecordingLogger : ISchedulerLogger
    {
        private readonly List<SchedulerLogEvent> _events = [];

        public IReadOnlyList<SchedulerLogEvent> Events => _events;

        public void Log(SchedulerLogEvent logEvent)
        {
            _events.Add(logEvent);
        }
    }
}
