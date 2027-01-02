# Hooks with a time budget

The rule that points here: `.agents/rules/hooks-protocol.md`.

Four handlers end themselves after a wall-clock budget, well before the agent's own timeout:

| Handler | Budget | Variable |
|---|---|---|
| `done-gate` | 10000 ms | `AW_DONE_GATE_BUDGET_MS` |
| `prompt-sort` | 4000 ms | `AW_PROMPT_SORT_BUDGET_MS` |
| `sindri-nudge` | 4000 ms | `AW_SINDRI_NUDGE_BUDGET_MS` |
| `sindri-tasks` | 1500 ms | `AW_SINDRI_TASKS_BUDGET_MS` |

At the budget `aw-hook` ends the program the handler started, and everything under it (`ProcessRunner` in `src/Hooks/Aw.Hooks.Infrastructure`).
Then it logs the cause `timeout`, prints nothing for that handler and exits 0. No judge stays behind. The call's cost record gets `"wd":1`
(`docs/hooks/hook-costs.md` "Watchdog kills"), and `aw-meta` counts those calls apart from the p95. So a new handler with a budget must log
`timeout` at its kill.

When the agent itself ends the hook with `TERM`, the program does the same with its children and logs `host-term`.
