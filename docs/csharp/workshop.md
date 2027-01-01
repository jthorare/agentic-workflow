# Workshop

Workshop starts a checkout's approved app and reports its runs, requests and traces.
The [user guide](../sindri/workshop.md) describes the file format and the approval flow.

## Package boundaries

- `Aw.Workshop.Core` defines the plan, ports, typed IDs, approval checks, capsule access and HTTP rules. It references only `Aw.Kernel`.
- `Aw.Workshop.Features` implements `IWorkshopStarts`. It reads the plan once, obtains the current Git origin and approval, and passes that same plan to the runner.
- `Aw.Workshop.Infrastructure` reads files, supervises children and serves the proxy, PostHog stand-in and OTLP receiver. It shares file and process operations with Sindri through `Aw.Kernel.Platform`.
- `Aw.Sindri.Features` runs commands through the existing authorization and audit decorators.
- `Aw.Sindri.Features` implements `IWorkshopWorktrees` to check caller access and select a registered worktree.
- `Aw.Sindri.Infrastructure` implements `IProofGit` to check commit origins and create private proof checkouts.
- `Aw.Sindri.Host` supplies the state directory, HTTP and MCP endpoints, CLI commands and JSON configuration. The desktop app owns its native web view.

`WorkshopErrors` keeps the existing `SND-WORKSHOP-*` codes for API clients. Reserve `AW-WKS-*` for future package-only failures.
The controller does not start a process until the approved hash matches the checkout and the origin check succeeds.

## Loopback and redaction

The proxy permits localhost and loopback addresses as upstreams. Its listener defaults to IPv4 loopback.
Host and Origin must match localhost or the bound loopback address on the listener's port.
Only an explicit IPv6 loopback bind permits the bracketed IPv6 authority.
An IPv6 upstream alone never changes the listener.
The proxy removes the Workshop cookie before forwarding a request.
Traffic samples and PostHog event names pass through `IRedactor` before storage.
The port guard checks a reported problem again after 250 ms before failing a running step.

## Checks

Run `heavy --light dotnet test --project tests/Aw.Workshop.Tests` for the standalone package.
The Sindri tests cover authorization, worktree lookup, Git, proof apps and Host composition.
Run `node scripts/check-deps.mjs` and the architecture tests when a project reference changes.
