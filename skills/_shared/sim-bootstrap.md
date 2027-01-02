# iOS Simulator Bootstrap (shared)

Canonical XcodeBuildMCP simulator boot/build/launch sequence and UI-automation capability probe. Referenced by verify-app (`references/ios.md`), design-verify (`references/ios.md`), and design-mockup-ios.
Referenced via: SHARED_DIR pattern (CD2).

## Canonical sequence

1. `mcp: xcodebuildmcp/session_show_defaults` — verify active project/workspace, scheme, simulator.
2. If defaults are missing/wrong: `mcp: xcodebuildmcp/discover_projs` → `mcp: xcodebuildmcp/list_schemes`.
3. Pick the target simulator: the one the defaults name, else one from `mcp: xcodebuildmcp/list_sims`.
4. Open it with the [simulator session](#simulator-session), never with `mcp: xcodebuildmcp/boot_sim`: a Mac runs one simulator at a time. Pass the udid it prints to every later call that takes a simulator.
5. `mcp: xcodebuildmcp/build_run_sim` — or the split path: `mcp: xcodebuildmcp/build_sim` → `mcp: xcodebuildmcp/get_app_bundle_id` → `mcp: xcodebuildmcp/install_app_sim` → `mcp: xcodebuildmcp/launch_app_sim`.
6. Capture with `mcp: xcodebuildmcp/screenshot` (visual) / `mcp: xcodebuildmcp/snapshot_ui` (structural).

## Capability probe (before any gesture step)

Before tap/swipe/type steps, probe whether the UI-automation workflow tools (e.g. `tap`, `swipe`, `type_text`) are available. If absent, print exactly:

"XcodeBuildMCP UI-automation workflow not enabled — see github.com/getsentry/XcodeBuildMCP/docs/CONFIGURATION.md. Interaction steps will be SKIPPED (verdict capped at WARN)."

Then skip interaction steps, record each as SKIPPED with that reason, and cap the run verdict at WARN.

## Simulator session

A Mac runs one simulator at a time. `sim-session.sh` takes the lock that `scripts/ios-sim.sh`, `ui-evidence ios-run` and the Mac box take too. Then it opens the simulator. Give the call a 10-minute timeout:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/sim-session.sh" open "$PPID" "<simulator name or udid>"
```

The last line is `<udid><TAB><name>`. Without a name, it picks one. Any other exit than 0 means that no simulator is yours, and there is nothing to close:

- Exit 75: another run has the simulator. Report the line it prints and stop. Never delete the lock or close a simulator you did not open.
- Exit 1: the simulator is not there or did not start. The output says which.

Close it as the final step, and on **every** failure path after `open`:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
bash "$SHARED_DIR/sim-session.sh" close "$PPID"
```

- Write `"$PPID"` as it is: it is the agent session, which owns the lock between Bash calls.
- `close` shuts down the simulator that `open` started. One that was open before stays open.
- While you hold the lock, run `scripts/ios-sim.sh` with `AW_IOS_SIM_LOCK_HELD=1`, or it waits for you.
