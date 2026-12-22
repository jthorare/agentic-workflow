# Gateway and repo lookup · issue 5510

Read origin/main at 1712d661a4. Sindri returned SND-CONTEXT-003. No production data needed. These are code counts, not latency measurements.

## Stdio client

- Under src/Sindri/Aw.Sindri.Host/Mcp, McpGatewayBridge.cs:156–218 forwards requests to HTTP and writes replies to stdout. Keep the existing protection against replaying a tool call that may have run.
- McpGatewayOptions.cs:12 configures 100 ms to 5 s backoff, a 30 s deadline, a 20 s attempt timeout and a 2 s poll interval.
- McpGatewayBridge.Watch.cs:13–64 polls tools/list after initialization. It writes notifications/tools/list_changed after observed recovery or a different catalog hash. The delay alone spans four 500 ms budgets. A restart between polls can leave an identical list. A toolkit change can also leave compact output identical.
- Proposal for review: signal a process instance change on reconnect and a catalog revision change on toolkit transitions independently of visible tools. Keep polling for reconciliation. Test elapsed time from server readiness or committed toolkit change to the flushed notification with an idle client and unchanged compact list. Exercise full listings too.

## Repo lookup

src/Sindri/Aw.Sindri.Infrastructure/Control/GitRepoLocator.cs:19–72 reads profile entries and local Git metadata. Locate and Place match real paths and can consult the primary worktree. Neither writes profile entries. Keep the spoofed-origin rejection at tests/Aw.Sindri.Tests/Commands/GitRepoLocatorContractTests.cs:64. Recommend explicit registration for independent clones. No new screen or table required.

## Reproduce

Run from the repo root. The first command counts 13 gateway methods and 2 locator methods declared directly in the test files. It excludes inherited tests.

```sh
git grep -c 'public async Task ' origin/main -- tests/Aw.Sindri.Tests/Mcp/McpGatewayBridgeTests.cs tests/Aw.Sindri.Tests/Commands/GitRepoLocatorContractTests.cs
git show origin/main:src/Sindri/Aw.Sindri.Host/Mcp/McpGatewayOptions.cs
git show origin/main:src/Sindri/Aw.Sindri.Host/Mcp/McpGatewayBridge.Watch.cs
git show origin/main:src/Sindri/Aw.Sindri.Infrastructure/Control/GitRepoLocator.cs
```
