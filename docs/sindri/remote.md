# Remote access

Remote access lets your phone or laptop use this machine's Sindri. Sindri opens a second port on `127.0.0.1`. The other machine reaches that port through an ssh tunnel. Nothing listens on a network address, and no outside service is part of it.

## Connect a computer

On the other computer, run `sindri remote connect <user>@<host>`. That command logs in over ssh, reads `sindri remote status --json` on the host, opens the tunnel and pairs. Nobody types a code.

## Connect a phone

1. On the host, run `sindri remote on`. The command prints the ssh command and the address.
2. On the phone, run the ssh command in an ssh app: `ssh -N -L 7411:127.0.0.1:7411 <user>@<host>`.
3. On the host, run `sindri remote pair`. It prints a pair code that lives 5 minutes.
4. On the phone, open `http://127.0.0.1:7411/app` and type the code.

`sindri remote status` prints the connect command, the ssh command, the address and each paired device. `sindri remote revoke <device>` ends a pairing. `sindri remote off` closes the port and keeps the pairings.

## What a client reads over ssh

`ssh <host> sindri remote status --json` needs no terminal. It prints one JSON document and never starts Sindri.

| Field | Meaning |
|---|---|
| `enabled` | Remote access is on. `null` when Sindri isn't running. |
| `running` | Sindri answered. |
| `listening` | The remote port is open now. |
| `remotePort` | The port on `127.0.0.1` to forward to. `null` when Sindri isn't running. |
| `installId` | 32 hex characters, made once per Sindri home. |
| `version` | The build stamp, or `dev`. |
| `tunnel`, `url` | The ssh command and the address for a phone. |
| `devices` | Each paired device: `id`, `name`, `pairedAt`, `lastSeenAt`, `revokedAt`. |

Exit 0 means on and listening. Exit 1 means off, or Sindri isn't running. Exit 2 is an error or a refusal. An agent session gets `SND-AUTH-002`.

`sindri remote pair --json` prints `{"code", "expiresAt", "tunnel", "url"}`.

`GET /app/ready` on the remote port needs no credential. It answers `{"service":"sindri-remote","installId":"<id>"}` and nothing else. A client compares that id with the one from `status --json`, so it knows the tunnel reached the right host.

## The two ports

| Port | Default | Who may call it | How a caller is known |
|---|---|---|---|
| Sindri's port | 7410 (`AW_SINDRI_PORT`) | The CLI, the app, agent sessions on this machine | The per-start token, or a launch secret |
| The remote port | 7411 (`AW_SINDRI_REMOTE_PORT`) | A paired device, through the tunnel | The device's credential |

The remote port can't be Sindri's port, 80 or 443. Sindri's port and its rules don't change when remote access is on.

A sandboxed agent can't reach the remote port. On Linux the sandbox's network namespace forwards two ports only: Sindri's and the egress proxy's. On macOS the Seatbelt profile denies the network and allows the same two ports. The egress proxy dials ports 80 and 443 only.

## What the remote port checks

Any local process on the host can connect to `127.0.0.1:7411`. So the port trusts nothing but a paired device's credential. It checks each request in this order:

1. Remote access is off: 503 `SND-REMOTE-004`.
2. The `Host` header is not `127.0.0.1`, `localhost` or `[::1]`, with any port: 400 `SND-REMOTE-003`.
3. An `Origin` header that is not `http://<Host>`, or a `Sec-Fetch-Site` other than `same-origin` or `none`: 403 `SND-REMOTE-003`.
4. The caller headers of Sindri's own port (`X-Sindri-Caller`, `X-Sindri-Token`, `X-Sindri-Launch` and the rest) are removed. They prove nothing here.
5. `GET /app` and its page files are answered without a credential. They hold no data.
6. `POST /app/pair` needs the header `X-Sindri-Remote: 1` and passes the rate limit of 10 attempts a minute.
7. Every other request needs the credential. A native client sends `Authorization: Bearer <credential>` or `X-Sindri-Token: <credential>`. A page sends the device cookie. A missing, unknown or revoked credential is 401 `SND-REMOTE-001`.
8. A request that uses the cookie and is a write or a WebSocket upgrade needs the `Origin` header. A write also needs `X-Sindri-Remote: 1`. A request with a header credential needs no `Origin`: a native client has none, and a page can't read the credential to send it.
9. The route must be on the allow list. Every other route is 403 `SND-AUTH-002`, a route that someone adds later too.

The local forwarded port may differ from the remote port (`ssh -L 18494:127.0.0.1:7411`). So step 2 accepts any port in `Host`, and step 3 compares `Origin` with the request's own `Host`.

## Pairing

`POST /app/pair` takes `{"code": "...", "name": "...", "transport": "cookie" | "bearer"}`.

- A page (a request with an `Origin` header) gets the credential as a cookie and never reads it. `transport: "bearer"` from a page is refused.
- A native client sends no `Origin`, asks for `bearer` and reads the credential once from the reply's `token` field.

A pair code is 26 characters, shown in five groups. One code is active at a time. The exchange compares and uses the code in one SQL statement, so one code pairs one device. Three wrong tries burn the code. Sindri stores a SHA-256 hash of the code and of each credential, never the text.

## The cookie over plain http

The page loads over `http://127.0.0.1`, not https. The cookie has `HttpOnly`, `SameSite=Strict`, `Path=/`, a one-year `Max-Age`, no `Domain` and no `Secure`. The traffic leaves the machine only inside the ssh tunnel.

Safari has refused a `Secure` cookie on `http://localhost`, so `Secure` would lock the phone out. WebKit tracks it in [bug 232088](https://bugs.webkit.org/show_bug.cgi?id=232088) (a `Secure` cookie for localhost isn't set), [bug 231035](https://bugs.webkit.org/show_bug.cgi?id=231035) (closed as a duplicate of [bug 218980](https://bugs.webkit.org/show_bug.cgi?id=218980)) and [bug 281149](https://bugs.webkit.org/show_bug.cgi?id=281149) (WebKit disagrees with itself about whether localhost is secure).

The cookie's name is `sindri_device_` plus the first 8 characters of the install id. A browser keeps one cookie jar per host name and ignores the port. With one shared name, tunnels to two hosts (`127.0.0.1:7411` and `127.0.0.1:7412`) would overwrite each other's cookie.

Two attacks decide the rules:

- **DNS rebinding.** A page on `evil.example` re-points its name at `127.0.0.1`. Its requests carry `Host: evil.example`, so step 2 refuses them. The cookie is host-only, so the browser never sends it for that name.
- **Another page on localhost.** A page at `http://localhost:3000` is same-site with the remote page, so `SameSite=Strict` doesn't stop its requests and the browser attaches the cookie. Its `Origin` is `http://localhost:3000`, which differs from the request's `Host`, so step 3 refuses it. A plain form post can't set `X-Sindri-Remote`, and a `GET` changes nothing.

One limit stays. A page on another localhost port can't read the cookie (`HttpOnly`), but it can overwrite or delete it. The result is a device that has to pair again, never a leaked credential. Keep the tunnel's port for Sindri only.

## Revoke

`sindri remote revoke <device>` writes the revoke, then ends every connection the device has open: requests, event streams and WebSockets. A connection first registers itself with the device's list, then reads the revoke mark again. So a revoke either sees the connection and ends it, or the connection sees the revoke and answers 401. The TLA+ model in `specs/tla/RemotePairing/` checks both orders, and its `gaps/CheckThenRegister.cfg` shows the opposite order failing.

## What a paired device may do

A paired device is the owner on another machine, with a short list of rights. The list is an allow list in `RemoteScope` (`src/Sindri/Aw.Sindri.Core/Remote/RemoteScope.cs`). The test golden `tests/Aw.Sindri.Tests/Golden/Remote/allowed-routes.txt` holds every open route.

- Boards: read them, move, reopen, add and link cards.
- What needs you: read it, settle a decision, answer a question.
- The wall: the sessions and each session's terminal.
- The open-PR radar: the review list and one review.
- Linear: read issues and projects, edit, comment, triage.
- The app's shell: ping, status, the event stream, the command catalog.

Everything else is refused with `SND-AUTH-002`: remote access itself, pair codes, revoking, the profile, connections, setup, the raw ledger, MCP, restart and stop, session launch, workflows, todos and messages. Extra-usage grants and Mate have no route on main yet, so the list doesn't name them.

**A paired device can type into a session's terminal.** That is a shell on the host, as the host's user. Treat a paired device like an ssh key for this machine: pair only devices you own, and revoke one you lose.

The ledger records each command with the actor `remote:<device id>`. Sindri writes a device's last-seen time at most once a minute.

## Start serve at login (macOS)

`sindri serve install-daemon` writes `~/Library/LaunchAgents/dev.sindri.serve.plist` and loads it with `launchctl bootstrap gui/<uid>`. The job runs `sindri serve` at login and starts it again after a crash. A clean `sindri stop` stays stopped. `--dry-run` prints the plist and the commands. `--remove` unloads the job and deletes the file.

On Linux the command refuses with `SND-REMOTE-006` and installs nothing.

## Health

`sindri doctor` has a `remote` row: off, on and answering with the count of paired devices, or on with a closed port and the fix. On macOS the `remote:daemon` row warns when remote access is on and no launchd job is installed.
