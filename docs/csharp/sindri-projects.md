# Sindri's adapter projects

Sindri's ports are in `Aw.Sindri.Core`. Four projects implement them. Each one is part of Sindri's Infrastructure layer.

| Project | Holds |
|---|---|
| `Aw.Sindri.Infrastructure` | SQLite stores, the profile, connections, toolkits, the Code node and the other adapters |
| `Aw.Sindri.Launch` | The launcher, tmux, T3 and Rex, the session collector, worktrees and the step that confines a launch |
| `Aw.Sindri.Sandbox` | Bubblewrap, Seatbelt, egress, login copies, process scopes and denial files |
| `Aw.Sindri.Workflows` | The Temporal worker |

## Rules

- Each project references `Aw.Sindri.Core` and tier 0 packages. `Aw.Sindri.Launch` also references `Aw.Sindri.Sandbox`. The four have no other reference to each other.
- Their namespaces stay under `Aw.Sindri.Infrastructure`, so the layer rules cover all four. Their types are internal, except the registration classes.
- `Aw.Sindri.Infrastructure` stays below 45,000 lines. `SindriAdapterProjectsTests` checks the limit and the references.
- The Host registers each project: `AddSindriInfrastructure`, `AddSindriLaunch`, `AddSindriPlatformSandbox` and `AddSindriWorkflows`.

## What crosses a line

| Need | Where it is |
|---|---|
| Run git or another tool, find a program, read a `.git` file | `GitProcess`, `IToolRunner`, `Executables` and `DotGit` in `Aw.Kernel.Platform` |
| Confine a toolkit or a Code node | The Core port `IProcessSandboxInputs`. Launch implements it from the facts a launch uses |
| Check the card stage of a launch in the run store | `StageCheck`, a delegate of the launcher. `CardStageLaunches` in `Aw.Sindri.Infrastructure` answers it |
| Sindri's home and state folders | `SindriFolders` in Launch and Sandbox, `SettingsFromEnvironment` in Infrastructure. `SindriFoldersTests` checks that both read the same folders |

## Launch is not the Launcher package

`Launcher` in `deps.yaml` names the machine file `launcher.json` and its schema. It has no C# project. `Aw.Sindri.Launch` reads that file and starts sessions.
