# Orbital Runtime File Structure

This document describes the directory structure created by
`Orbital.Agent.exe`.

The executable accepts a configurable master root:

```text
Orbital.Agent.exe --root C:\Orbital --device-id device-1
```

The examples below use `C:\Orbital`. If the service is started with another
root, such as `C:\Data\orbital-app`, substitute that path throughout the
structure.

## Master root

```text
C:\Orbital\
├── agent\
└── hub\
```

The master root separates device runtime state from the local Hub. The first
service run creates this structure and exits. A later run starts normal Hub,
Agent, and scheduler operation.

## Agent root

```text
C:\Orbital\agent\
├── logs\
├── managed\
│   ├── modules\
│   │   └── <module-id>\
│   │       └── <module-version-key>\
│   └── tasks\
├── staging\
├── state\
└── storage\
    └── <module-id>\
```

### `agent\managed\modules`

Contains verified, installed module versions.

```text
agent\managed\modules\
└── DummyModule\
    └── 92521fc3cbd964bd\
        ├── DummyModule.exe
        ├── DummyModule.dll
        ├── DummyModule.deps.json
        ├── DummyModule.runtimeconfig.json
        ├── Config.ini
        └── supporting files
```

The final directory is an immutable content/version key selected by the
Agent. It is not the module's human-readable version string. Module processes
must not write runtime data into this directory.

New versions are installed side by side. The Agent selects a verified version
for new task runs while existing runs finish against the version they started
with.

### `agent\managed\tasks`

Contains the active task INI definitions downloaded from the Hub.

```text
agent\managed\tasks\
├── fast-sensor.ini
└── slow-sensor.ini
```

Each task references a module and defines its schedule and task-specific
arguments. These files are managed by the Agent and should not be edited
directly while the service is running.

### `agent\storage`

Contains writable, module-specific runtime storage:

```text
agent\storage\
└── DummyModule\
    ├── outputs\
    └── tasks\
        ├── fast-sensor\
        └── slow-sensor\
```

`ORBITAL_MODULE_STORAGE` resolves to the module directory:

```text
C:\Orbital\agent\storage\DummyModule
```

The Agent creates the module directory when the module is activated. It
starts empty for a new module and is shared by all tasks and versions of that
module.

The contents below the module directory are controlled by the module. In the
DummyModule example:

- `outputs` contains generated output files.
- `tasks\<task-id>` contains per-task runtime state.

The Agent deletes module storage only after the module has no desired or
retained versions, active runs, pending updates, or staged work referencing
it.

### `agent\state`

Contains persisted Agent reconciliation state:

```text
agent\state\
├── desired.json
├── applied.json
└── applied.hash
```

- `desired.json` is the latest manifest the Agent is expected to apply.
- `applied.json` is the last successfully activated manifest.
- `applied.hash` identifies that applied manifest.
- A pending update marker may also appear while an update is being prepared.

The Agent uses this state to recover from restarts and temporary Hub
unavailability without treating an unavailable Hub as a deletion request.

### `agent\logs`

Contains local Agent, scheduler, update, task, and lifecycle log records.
Scheduler cycle summaries and task dispatch/completion events are written
here.

The standalone service checks the scheduler once per minute using real UTC
time. A normal no-work cycle is logged as a zero-job cycle.

### `agent\staging`

Temporary Agent-owned update work. It is used while files are being prepared
and verified before activation. It should normally be empty after a successful
update.

## Hub root

```text
C:\Orbital\hub\
├── failed\
├── inventory\
│   ├── content\
│   ├── snapshots\
│   ├── staging\
│   └── current.txt
├── log\
└── upload\
```

### `hub\upload`

The local Hub upload inbox. Place complete package ZIP files here:

```text
C:\Orbital\hub\upload\DummyModule-1.0.0.zip
```

Copy packages using a temporary non-`.zip` filename and rename to `.zip` only
after the copy is complete. This prevents the Hub from processing a partial
ZIP.

The Hub processes uploads during startup and during its scheduled Hub checks.

### `hub\failed`

Contains rejected uploads and their error reports. A failed package remains
available for diagnosis instead of being silently discarded.

### `hub\log`

Contains local Hub log records, including upload processing, validation,
publication, quarantine, and file retrieval events.

### `hub\inventory\content`

Contains deduplicated package files stored by SHA-256 content hash. A module
file or task file is stored once even if multiple package versions reference
the same content.

### `hub\inventory\snapshots`

Contains immutable published manifest snapshots. Each snapshot represents the
module and task state available to a device at a particular master hash.

### `hub\inventory\current.txt`

Contains the master hash of the currently selected manifest. The Hub replaces
this file only after a complete package has been validated and published.

### `hub\inventory\staging`

Temporary Hub extraction and validation work for an upload. It should normally
be empty after processing completes.

## Example after installing DummyModule

```text
C:\Data\orbital-app\
├── agent\
│   ├── logs\
│   ├── managed\
│   │   ├── modules\
│   │   │   └── DummyModule\
│   │   │       └── 92521fc3cbd964bd\
│   │   └── tasks\
│   │       ├── fast-sensor.ini
│   │       └── slow-sensor.ini
│   ├── staging\
│   ├── state\
│   │   ├── desired.json
│   │   ├── applied.json
│   │   └── applied.hash
│   └── storage\
│       └── DummyModule\
│           ├── outputs\
│           └── tasks\
│               ├── fast-sensor\
│               └── slow-sensor\
└── hub\
    ├── failed\
    ├── inventory\
    │   ├── content\
    │   ├── snapshots\
    │   ├── staging\
    │   └── current.txt
    ├── log\
    └── upload\
```

Empty directories are normal. In particular, `agent\staging`,
`hub\failed`, `hub\upload`, and `hub\inventory\staging` may contain no files
during normal operation.
