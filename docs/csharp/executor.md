# Executor stdio transport

The owner amended phase 1 of the Executor MCP design on 2026-12-22. Claude Code, Codex, Cursor and Antigravity all launch the same local process over stdio. Only that process connects to the HTTPS listener.

## Rollout status

The C# installer publishes `aw-executor-stdio` beside Sindri in the stamped build. Run `./setup.sh --providers claude,codex,cursor,antigravity --dry-run` to preview the candidate for each provider. The preview keeps the active catalog separate. `--no-executor` skips the preview. Setup still installs direct routes. It cannot migrate or restore them yet.

Nothing registers the worker, so no session changes and no tool call can reach Sindri through it. It forwards requests and adds no permission or approval checks. Before any provider entry is written, the listener needs a test that repository scope comes from the session binding.

The production launcher, credential broker, listener, release checks, migration and doctor integration remain outstanding. Do not register the test broker in a real provider profile. The fixture deliberately grants access without checking the caller.

## Worker protocol v1

1. The provider starts `aw-executor-stdio <broker.socket>`. The socket path is the only argument. No credential or checkout appears in the provider registration.
2. The worker connects to the Unix socket and sends `OPEN 1`. Each broker message is one ASCII line ending in LF. The broker must identify the OS peer, verify the worker and its launching provider, and bind the connection to the session and canonical checkout. The socket path alone proves nothing.
3. The broker supplies `CA <base64 DER certificate>`. Any other response ends startup. The connection holds the session until EOF. A future production broker must reject unauthorized peers and invalidate the session on close.
4. The worker accepts one JSON-RPC message per line. For each request or notification it opens a fresh TLS connection to 127.0.0.1 port 4312, using the session CA as its only trust root. It checks the IP and server certificate before sending `AUTHORIZE` on the existing broker socket.
5. The broker must recheck the session and renew expired credentials before replying `BEARER <token>`. Denial or interrupted authorization suspends forwarding until relaunch.
6. The worker posts once to `/mcp` on the verified connection. It disables proxies, cookies and redirects. It expects one JSON response for a request and ignores notification responses. It reads a JSON reply or an event stream, forwarding only the reply. It returns the server's `Mcp-Session-Id` and the negotiated `MCP-Protocol-Version` on later requests. A message with duplicate keys is refused. The worker processes frames serially with a two-minute deadline and a 16 MiB response limit.

## Local verification

- `bash scripts/tests/executor-stdio.test.sh` builds the worker, creates temporary certificates and serves a fixture on 127.0.0.1 port 4312. It checks wrong IP, wrong CA, changed and denied grants, credential echo, redirects and refused calls.
- `bash scripts/tests/executor-providers.test.sh` checks CLI arguments and both JSON installers in disposable homes. Add `--real-cli` to register the candidate with installed Claude Code and Codex CLIs in those homes. That test checks registration only.

Release still requires the real cold desktop and CLI launches, upstream calls, checkout and child-process isolation, expiry, recovery, and rollback checks from the approved design.
