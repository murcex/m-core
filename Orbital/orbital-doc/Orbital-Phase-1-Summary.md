# Orbital Phase 1 Summary

## Purpose

Phase 1 implemented an independently testable .NET task scheduler. It determines when configured tasks are due and dispatches them without blocking the scheduling loop.

The implementation does not install a Windows service, execute real module processes, parse production configuration, or depend on external services.

## Solution

The scheduler solution is located at:

```text
Orbital\orbital-solution\Orbital.sln
```

Projects:

```text
Orbital.Internal.Scheduler          // Scheduler library
Orbital.Internal.Scheduler.Test     // MSTest project
```

Namespace:

```csharp
Murcex.Orbital.Scheduler
```

The solution targets the repository-wide `net10.0` framework setting.

## Implemented components

### Task definitions

`ScheduledTaskDefinition` supports:

- Nonempty task IDs.
- Nonempty opaque module references.
- One interval schedule or one daily UTC schedule.

Supported intervals are:

- 1 minute.
- 10 minutes.
- 15 minutes.
- 30 minutes.
- 1 hour.

Daily schedules use whole-minute `TimeOnly` values.

Definitions are validated for missing values, duplicate IDs, case-insensitive duplicate IDs, unsupported intervals, invalid schedule combinations, and invalid daily precision.

### Scheduler

`OrbitalScheduler`:

- Creates initial schedule state at construction/startup.
- Anchors interval tasks one full interval after startup.
- Schedules daily tasks at the next occurrence strictly after startup.
- Advances overdue schedules without replaying missed occurrences.
- Dispatches at most one run per task during a check.
- Tracks active runs by task ID.
- Skips overlapping runs instead of queueing them.
- Clears active state after success, failure, or cancellation.
- Allows different task IDs to run concurrently.
- Keeps scheduling state in memory only.

### Background service integration

`OrbitalSchedulerService` provides a later Windows worker integration point using:

- `BackgroundService`.
- `PeriodicTimer`.
- Configurable polling interval.

The service checks immediately and then approximately once per polling interval.

### Executor boundary

`IScheduledTaskExecutor` accepts a task definition and cancellation token. The scheduler does not resolve modules or start processes.

The returned task represents the complete execution lifetime, so active state remains set until the executor completes.

### Logging boundary

`ISchedulerLogger` and `SchedulerLogEvent` provide scheduler-level events for:

- Dispatch.
- Skipped overlap.
- Completion.
- Failure.
- Cancellation.

The scheduler defaults to a no-op logger until a concrete logger is installed.

### Controlled time

`IOrbitalClock` makes the current UTC time injectable. Tests can advance time directly without waiting for real minutes.

## Tests

The MSTest suite covers:

- Valid interval and daily initial due times.
- Invalid and duplicate definitions.
- No dispatch before a task is due.
- Delayed checks with no catch-up replay.
- Overlap skipping and later reruns.
- Concurrent different tasks.
- Executor failure cleanup.
- Restarted interval anchors.
- Daily scheduling exactly at the configured time.
- Scheduler logging events.

Validation result:

```text
7 passed, 0 failed
```

## Explicitly out of scope

Phase 1 does not include:

- Real module process execution.
- Executable discovery or module validation.
- Process timeouts or process-tree termination.
- Task-file parsing.
- File watching or production configuration loading.
- Persistent run history.
- Retries or catch-up behavior.
- Distributed locking or crash recovery.
- Dependencies between tasks.
- Windows service installation.
- Production shutdown policy.
- Orbital logger installation.
- Manual Audit project.

## Future work

- Install the standalone Orbital logger into the scheduler.
- Create an Audit project for manual scheduler testing.
- Add production configuration loading.
- Add a real executor for separate module processes.
- Define shutdown, timeout, retry, and system-clock-change behavior.
