# Executor stdio transport

The owner amended phase 1 of the Executor MCP design on 2026-12-22. Claude Code, Codex, Cursor and Antigravity all launch the same local process over stdio. Only that process connects to the HTTPS listener.

## Turning it on

`./setup.sh --with-executor` (or `scripts/install-executor.sh [--providers ...]`) registers a stdio MCP server named `executor` with Claude Code, Codex, Cursor and Antigravity and writes `$AW_SINDRI_HOME/executor/enabled`. Then run `sindri restart`. `./setup.sh --no-executor` (or `--uninstall`) removes both. If one registration fails, the entries that run added are removed again. An `executor` entry that is not ours is left alone. Direct MCP routes are never changed. Without the flag, setup, sessions and registrations stay as they are.

## What it does

With the marker present, `sindri serve` opens `https://127.0.0.1:4312/mcp` and the broker socket `$AW_SINDRI_HOME/executor/broker.sock`. The certificates are made anew on each start and kept in memory. The listener has three tools over the full Sindri catalog:

| Tool | Arguments | Result |
|---|---|---|
| `search` | `query` (words, optional) | names and descriptions of matching tools |
| `describe` | `name` | that tool with its input schema |
| `call` | `name`, `arguments` | the tool's own result |

A session is bound to the profile repo of the directory the provider started the worker in. A directory outside every profile repo gets no session. Every upstream request carries that repo, and a `repo` argument naming another one is refused. Tools that answer for every repo on `/sindri/mcp` (queue, boards, workflows) do so here too. No owner or approval check is added.

`sindri doctor` shows an `executor` row only while the layer is turned on: ok when the socket answers, else warn.

## Not built

- `execute`, `resume` and `skills`: the design names them and never says what they do.
- Upstreams other than Sindri, and retiring direct routes (with their restore).
- The compact eight-tool default for registrations.
- A provider launcher. The broker trusts the directory the worker reports and does not check the peer process.
- A session does not survive `sindri restart`: restart the agent session too.
- A provider that starts MCP servers outside the project directory gets no session. This is unverified for Cursor and Antigravity.

## Worker protocol v1

1. The provider starts `aw-executor-stdio <broker.socket>`. The socket path is the only argument. No credential or checkout appears in the provider registration.
2. The worker connects to the Unix socket and sends `OPEN 1 <base64 of its working directory>`. Each message is one ASCII line ending in LF. The broker binds the connection to the profile repo of that directory.
3. The broker answers `CA <base64 DER certificate>`, or `DENIED` for a directory outside every profile repo. Any other response than `CA` ends startup. The connection holds the session until EOF.
4. The worker accepts one JSON-RPC message per line. For each request or notification it opens a fresh TLS connection to 127.0.0.1 port 4312, using the session CA as its only trust root. It checks the IP and server certificate before sending `AUTHORIZE` on the existing broker socket.
5. The broker must recheck the session and renew expired credentials before replying `BEARER <token>`. Denial or interrupted authorization suspends forwarding until relaunch.
6. The worker posts once to `/mcp` on the verified connection. It disables proxies, cookies and redirects. It expects one JSON response for a request and ignores notification responses. It reads a JSON reply or an event stream, forwarding only the reply. It returns the server's `Mcp-Session-Id` and the negotiated `MCP-Protocol-Version` on later requests. A message with duplicate keys is refused. The worker processes frames serially with a two-minute deadline and a 16 MiB response limit.

## Local verification

- `bash scripts/tests/executor-stdio.test.sh` builds the worker, creates temporary certificates and serves a fixture on 127.0.0.1 port 4312. It checks wrong IP, wrong CA, changed and denied grants, credential echo, redirects and refused calls.
- `bash scripts/tests/executor-providers.test.sh` checks CLI arguments and both JSON installers in disposable homes. Add `--real-cli` to register the candidate with installed Claude Code and Codex CLIs in those homes. That test checks registration only.

Release still requires the real cold desktop and CLI launches, upstream calls, checkout and child-process isolation, expiry, recovery, and rollback checks from the approved design.
