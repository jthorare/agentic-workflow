# Remote access

Remote access lets your phone or another computer use this machine's Sindri. Whenever Sindri runs, it opens a second port on `127.0.0.1`. The other machine reaches that port through an ssh tunnel. Nothing listens on a network address, and no outside service is part of it.

## On by default

Open the Sindri app on the computer. The app starts Sindri, and Sindri opens the remote port. There is no setup step and no `sindri remote on` to run.

- `sindri remote off` closes the port. Sindri stores that choice, so the port stays closed after a restart and after an upgrade.
- `sindri remote on` opens the port again after an `off`. A sandboxed agent session can't run it (`SND-AUTH-002`).
- The app does the same under Settings > Remote access, which also lists the paired devices and removes one.
- `sindri remote status` says whether the port is open. When it is closed, it says why.
- The port is 7411 when it is free. If another program holds 7411, Sindri picks a free port and `sindri remote status` names it. A client reads the port from `sindri remote status --json` on every connect and never assumes a number.
- A port you name with `AW_SINDRI_REMOTE_PORT` is never swapped. If another program holds it, Sindri and the app start all the same, the port stays closed, and `sindri remote status` prints `another program holds 127.0.0.1:<port>` with the fix.

An open port gives nothing to a caller that isn't paired. Such a caller gets the readiness answer, the pair page and the pairing exchange, and nothing else (see "What the remote port checks").

Off means that nothing listens on the port. `sindri remote off` answers once the port is closed, and a connect is then refused. A connection that hasn't ended after 1 second is cut, so an open stream or a half-sent request can't hold up Sindri's other commands. It holds when the off arrives while serve is still opening the port, and when its caller hangs up. Off closes the port first and records the choice after that, so a locked ledger doesn't keep the port open. From the first moment of an off, the port refuses every new request. When the choice can't be recorded, `sindri remote off` says so after about 10 seconds. The port then stays closed until a `sindri remote on` or the next start of Sindri. An on, an off and serve's start take turns, so the port always ends as the last one left it. The TLA+ model is in `specs/tla/RemoteSwitch/`.

## Connect a phone

The steps, and what each refusal means, are in [Pair your phone](../ios/pair-your-phone.md). In short:

1. Open Sindri on the computer, and turn on Remote Login (macOS) or `sshd` (Linux).
2. In the Sindri iPhone app, add the computer: a name, the ssh host, user and port, and the login password or the phone's key.

The app opens the ssh connection, reads `sindri remote status --json`, pairs through `sindri remote pair --json` and forwards the port. Nobody types a pair code.

## What a client reads over ssh

These two commands are a contract. Their answers are pinned by golden files (`tests/Aw.Sindri.Tests/Golden/Api/remote/` and `remote-pair-codes/`).

A non-interactive ssh shell may not have `~/.local/bin` on its `PATH`. A client tries these in order and uses the first that exists:

1. `sindri`
2. `~/.local/bin/sindri` (the wrapper `scripts/install-cs.sh` links)
3. `~/.agentic-workflow/bin/cs/current/sindri` (the installed build, when `AW_STATE_DIR` is the default)

`ssh <host> sindri remote status --json` needs no terminal. It prints one JSON document and never starts Sindri.

| Field | Meaning |
|---|---|
| `enabled` | Remote access is on. It is `false` only after `sindri remote off`. `null` when Sindri isn't running. |
| `running` | Sindri answered. |
| `listening` | The remote port is open now. |
| `closedReason` | Why the port is closed while `enabled` is true, with the fix. `null` when the port listens, is off, or is still opening. |
| `closedCode` | `SND-REMOTE-024` while the port is still opening, so a client can wait and ask again. Left out otherwise, and by an older Sindri. |
| `remotePort` | The port on `127.0.0.1` to forward to. Read it on every connect: it is 7411, a port the owner named, or a free port Sindri picked when 7411 was taken. `null` when Sindri isn't running. |
| `installId` | 32 hex characters, made once per Sindri home. |
| `version` | The build stamp, or `dev`. |
| `tunnel`, `url` | An ssh tunnel command and the address behind it. |
| `wrongCodesRefused` | How many wrong pair codes the port turned away past its limit since Sindri started. The field is left out when there are none. |
| `devices` | Each paired device: `id`, `name`, `pairedAt`, `lastSeenAt`, `expiresAt`, `revokedAt`, `pairedBy` (who made the code it used), `notifications` (`true` when the device gave an address for notifications). |

Exit 0 means on and listening. Exit 1 means off, closed, or Sindri isn't running. Exit 2 is an error or a refusal. An agent session outside a sandbox may read it. A sandboxed one gets `SND-AUTH-002`.

`ssh <host> sindri remote pair --json` prints `{"code", "expiresAt", "tunnel", "url"}`. It needs no terminal. You and an agent session may both run it: an agent may pair a phone (your decision, 2026-12-22). A paired device may not. A sandboxed session may not either (see below); that and the next rule are our decisions, told to you. The ledger's `command.handled` row of `MintPairCode` names who ran it, and the device's `pairedBy` names the same caller.

`sindri remote on` and `sindri remote pair` open something, and `status` lists your devices. So a sandboxed session can't open the port again after you turn it off, or read that list. `off` and `revoke` only close things, so every session may run them; a sandboxed session can cut off a phone that way.

`remote on` and `status` run, and a pair code is made, only for a caller that sends this start's token. For an agent session the CLI reads it from Sindri's home and sends it with these three calls. Every sandbox Sindri launches denies that home, so a sandboxed session can't. It gets `SND-AUTH-002`, and so does any caller that sends no token, because Sindri can't tell what it is. Launch headers alone don't decide this: a sandboxed session can leave them off.

`GET /app/ready` on the remote port needs no credential. It answers `{"service":"sindri-remote","installId":"<id>"}` and nothing else. A client compares that id with the one from `status --json`, so it knows the tunnel reached the right host before it sends a credential.

## The two ports

| Port | Default | Who may call it | How a caller is known |
|---|---|---|---|
| Sindri's port | 7410 (`AW_SINDRI_PORT`) | The CLI, the app, agent sessions on this machine | The per-start token, or a launch secret |
| The remote port | 7411, or a free port when 7411 is taken (`AW_SINDRI_REMOTE_PORT` names one) | A paired device, through the tunnel | The device's credential |

The remote port can't be Sindri's port, 80 or 443. Sindri's port and its rules are the same whether the remote port is open or closed.

On Linux a sandboxed agent can't reach the remote port. Its network namespace forwards two ports only: Sindri's and the egress proxy's. The proxy dials ports 80 and 443 only. On macOS the Seatbelt profile allows the same two ports, for every agent but one.

On macOS, Antigravity runs a language server on a localhost port, so its profile opens all of localhost and then denies the remote port again. That rule names the port Sindri has when it launches the session. If Sindri later has to take another port (7411 taken by another program), a session already running is not covered by it. It still has no pair code to use, because it can't make one. The port's own rules are:

- A caller that isn't paired gets the page's files, the readiness answer and the pairing exchange. `tests/Aw.Sindri.Tests/Golden/Remote/unpaired-routes.txt` lists those routes. Every other route answers 401.
- An agent session outside a sandbox can make a pair code and use it, and then holds a paired device's rights. A sandboxed one can't make a code, and can't reach the remote port to use someone else's.
- The code is only in the answer to whoever asked for it. It is not in the events, the ledger or the logs. An agent's own transcript does hold the code its command printed.
- A code has 128 random bits, lives 5 minutes and pairs one device.
- When a device pairs, Sindri writes a notice with its name, the time, who let it in and the command that removes it, to `notifications.jsonl`. It also shows a banner on macOS with `terminal-notifier`, and on Linux with `notify-send`.

## What the remote port checks

Any local process on the host can connect to the remote port. So the port trusts nothing but a paired device's credential. It checks each request in this order:

1. Remote access is off (someone ran `sindri remote off`): 503 `SND-REMOTE-004`. A read of Sindri's data that fails, here or at any later step, is 503 `SND-REMOTE-009` and never 401: a client forgets its credential only on 401.
2. The `Host` header is not `127.0.0.1`, `localhost` or `[::1]`, with any port: 400 `SND-REMOTE-003`.
3. An `Origin` header that is not `http://<Host>`, or a `Sec-Fetch-Site` other than `same-origin` or `none`: 403 `SND-REMOTE-003`.
4. The caller headers of Sindri's own port (`X-Sindri-Caller`, `X-Sindri-Token`, `X-Sindri-Launch` and the rest) are removed. They prove nothing here.
5. `GET /app`, its page files and `GET /app/ready` are answered without a credential. They hold no data.
6. `POST /app/pair` needs the header `X-Sindri-Remote: 1`. A plain form post can't send it.
7. Every other request needs the device's credential in a header: `Authorization: Bearer <credential>` or `X-Sindri-Token: <credential>`. A missing, unknown, revoked or run-out credential is 401 `SND-REMOTE-001`. The port reads no cookie and sets none.
8. A WebSocket from a page carries a one-use ticket instead (see "Sockets from a page").
9. The route must be on the allow list. Every other route is 403 `SND-AUTH-002`, a route that someone adds later too.

Sindri's own loopback guard runs before this list, on both ports. It refuses a `Host` name or an `Origin` that isn't loopback at all with the same 400 or 403 and an empty body, so `SND-REMOTE-003` names the cases left: a bad port in `Host`, another loopback page, or a cross-site fetch.

The gate decides steps 5, 6 and 9 on the routed endpoint, never on the raw path. So `/app/Pair` or `/app/session/` are whatever routing makes of them.

The local forwarded port may differ from the remote port (`ssh -L 18494:127.0.0.1:<remotePort>`). So step 2 accepts any port in `Host`, and step 3 compares `Origin` with the request's own `Host`.

## Pairing

`POST /app/pair` takes `{"code": "...", "name": "..."}` and answers `{"deviceId", "name", "token"}`. The token is the device's credential. Sindri shows it this once and stores only its SHA-256 hash. The client keeps it and sends it in a header.

A pair code is 26 characters, shown in five groups. It lives 5 minutes. One code is active at a time: a new code replaces the one before it. The exchange compares and uses the code in one SQL statement inside one write transaction, so one code pairs one device.

A wrong code changes nothing. A right code always pairs. Only wrong codes count toward the port's limit of 10 a minute. Past the limit a wrong code gets 429 `SND-REMOTE-005` with `Retry-After`, and nothing is written to the ledger. `sindri remote status` shows how many it turned away since Sindri started. This departs from the first design, which burned a code after three wrong tries. A code has 128 random bits and lives 5 minutes, so a guess can't win. A burn would let any local process on the host block the owner with three requests.

## Where the page keeps the credential

The page loads over `http://127.0.0.1`, not https. It keeps the credential in `localStorage`, under a key that holds the install id, and sends it in the `Authorization` header on each `fetch`. It reads the install id from `GET /app/ready` first, so it never sends one host's credential to another host.

Sindri does not use a cookie. A browser sends a cookie to every port of a host name. With a cookie, any other server on the client's `127.0.0.1` (a dev server on port 3000) would receive the credential and could use it. `localStorage` belongs to one origin, and an origin includes the port. Safari also refuses a `Secure` cookie on `http://localhost` (WebKit [bug 232088](https://bugs.webkit.org/show_bug.cgi?id=232088), [bug 231035](https://bugs.webkit.org/show_bug.cgi?id=231035) which duplicates [bug 218980](https://bugs.webkit.org/show_bug.cgi?id=218980), and [bug 281149](https://bugs.webkit.org/show_bug.cgi?id=281149)), so a cookie could not even be marked `Secure`.

The price is that the page's own script can read the credential. Three rules keep other script out:

- The content policy is `default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'`. No inline script runs, and no script from another origin runs.
- The page writes text with `textContent` only, never as HTML.
- No answer of the remote port may be cached (`Cache-Control: no-store`). A service worker must never cache an API answer.

Two attacks decide the header rules:

- **DNS rebinding.** A page on `evil.example` re-points its name at `127.0.0.1`. Its requests carry `Host: evil.example`, so step 2 refuses them. Its origin is not ours, so it can't read our `localStorage`.
- **Another page on localhost.** A page at `http://localhost:3000` can't read our storage, so it has no credential to send. Its `Origin` differs from the request's `Host`, so step 3 refuses it anyway.

**One risk stays.** When the tunnel is down, another program can listen on the same local port. That program then serves the same origin and can read the stored credential. Keep the tunnel's local port for Sindri only. If a device may have leaked its credential, run `sindri remote revoke <device>`.

## Sockets from a page

A browser can't put a header on a WebSocket. So the page first asks for a ticket:

1. `POST /app/ticket` with the credential header and `{"path": "/sindri/sessions/<provider>/<id>/terminal"}`. The answer is `{"ticket", "expiresAt"}`.
2. The page opens the WebSocket on that path and offers two subprotocols: `sindri` and `sindri.ticket.<ticket>`. The server answers `sindri`.

A ticket opens one socket, on the one path it names, for the device that asked, within 30 seconds. Sindri keeps only its hash, in memory. The ticket is never in a URL, so no log holds it. A native client needs no ticket: it sets the credential header on the upgrade request.

## Expiry

A device that makes no request for 30 days has to pair again. Its credential then gets 401 `SND-REMOTE-001`, like a revoked one. Each request moves the 30 days. Sindri writes a device's last-seen time at most once a minute. `sindri remote status` shows each device's last use and the date its pairing ends.

## Revoke

`sindri remote revoke <device>` writes the revoke, then ends every connection the device has open: requests, event streams and WebSockets. A connection first registers itself with the device's list, then reads the revoke mark again. So a revoke either sees the connection and ends it, or the connection sees the revoke and answers 401. The TLA+ model in `specs/tla/RemotePairing/` checks both orders, and its `gaps/CheckThenRegister.cfg` shows the opposite order failing.

A revoke stops new starts of an agent only. A start that is already under way still finishes. An agent that the device started keeps running, without permission prompts. End it on the computer, in its terminal.

## Notification address

Only a paired device can register or forget its own Apple Push Notification service (APNs) address on the remote port.
The request takes no device ID. Sindri uses the authenticated caller's pairing.

| Route | Example body | Answer |
|---|---|---|
| `PUT /app/push` | `{"token":"<hex>","environment":"sandbox","categories":{"needsYou":true,"prReady":false,"mateUpdate":true}}` | 200 with `{"canSend":true}` or `{"canSend":false}` |
| `DELETE /app/push` | none | 204 |

Use `sandbox` for development and `production` for TestFlight. Each switch defaults to true.
Omitting `categories` or an individual switch preserves the stored value, including when the phone renews its address.
The `needsYou` switch covers both ordinary and high-risk questions. Silent widget refreshes are independent of the three alert switches.

DELETE removes the address and stops all sends. Revoking the pairing or running `sindri remote off` also resets the switches.

Sindri stores the address even when `canSend` is false. The flag reports whether the host can read a usable key, without contacting Apple.
Check `sindri doctor` on the host for details. The ledger stores the address and registration time on `paired_devices`.
Only the on/off state appears in `sindri remote status`. The address stays out of logs and ledger events.

**A ledger backup keeps the address.** Before an upgrade, Sindri copies the ledger to `ledger.db.bak-vN`. If a backup contains the address, revoking a phone leaves that backup intact.

## A lost or stolen laptop or phone

Revoking ends the device's access. It does not end its ssh access. A device that can still log in to this account over ssh can pair again: it runs `sindri remote pair --json` over ssh and gets a new code. So do all of these, in this order:

1. Run `sindri remote status` to find the id of the device. Then run `sindri remote revoke <device>` with that id.
2. Remove the device's key from `~/.ssh/authorized_keys` on this host. A phone's line ends in `sindri-phone:` and an id.
   This is not the id from step 1. If you can't tell which line is the lost phone's, remove every `sindri-phone:` line
   and add your other phones again.
3. Restart the computer. Removing a key does not end an ssh connection that is already open.
4. Open Sindri. Run `sindri remote status` again and revoke any device you don't know. Remove any line in
   `~/.ssh/authorized_keys` that you don't know.

The app never saves the password, so changing it after a password sign-in is only a precaution. To remove a phone that you still have, remove the computer in the app too. Open **Computers**, tap **Edit**, tap the computer, then tap **Remove computer**. Leave **Also remove this phone's key from the computer** on, then tap **Remove computer** again. The computer must be reachable. That takes the phone's key off the computer but does not revoke the pairing.

A revoked device never pairs again by itself. It pairs again only when a person asks for it on that device.

## What a paired device may do

A paired device is the owner on another machine, with a short list of rights. The list is an allow list in `RemoteScope` (`src/Sindri/Aw.Sindri.Core/Remote/RemoteScope.cs`). The test golden `tests/Aw.Sindri.Tests/Golden/Remote/allowed-routes.txt` holds every open route.

- Boards: read them, create, archive, update settings (`autoMove`) and column bindings, list available board agents and column skills, move, reopen, add, link, edit details, archive, merge (`POST /sindri/board-cards/merge`), and view fix proofs (`/sindri/board-cards/{card}/proof*`). Turn a card's hands-off on or off; on cancels its automated runs.
- Home and decisions: read the list, act on a row, answer a decision.
- A card's agent: see it, wake it, or reply to it. A device can also take a wake back. If no agent runs, a wake can start one or resume the last one.
- Also: sync a board with Linear, put a board on the Rex wall, focus a Rex block, read agent choices (`/sindri/agent-choices`), and read usage limits.
- Projects: read projects, attach, edit, detach, and hide projects.
- What needs you: read it, settle a decision, answer a question. Your yes from a paired device also approves a high-risk command, as your yes at the keyboard does (see "High-risk questions").
- The wall: the sessions and each session's terminal.
- The Mate: read its state, session, active provider/model, and last-start note (`GET /sindri/mate`), start or restart it (including `?fresh=true`), switch its agent/model (`POST /sindri/mate/switch`), list and answer open card-agent questions (`GET /sindri/mate/asks`, `GET /sindri/mate/asks/{id}`, `POST /sindri/mate/asks/{id}/answer`), and read or edit standing instructions (`GET`/`POST /sindri/instructions`, with optional `expectedSha256` conflict protection). The answer holds no port, tmux socket, Rex block, or attach command. `GET /sindri/mate/events` stays closed.
- The chat with the Mate: read what you and the Mate said, and send it a message. These routes refuse every agent session.
- The chat with any other agent: read what you and a Claude Code, Codex or Antigravity agent said, and send it one message (`GET` and `POST /sindri/sessions/{provider}/{id}/messages`). The agent may run without permission prompts, so a message can make it do anything it can do. A revoke stops new reads and sends; it does not undo a message that was sent. These routes refuse every agent session.
- Reviews: read the review list and one review, save `review.login`, send a finding as a fix task, post an inline review comment, and submit a native PR review verdict (`POST /sindri/reviews/{owner}/{repo}/{number}/submit`, pinned to the 40-char head SHA and audited as `review.submitted`). Host shell-script review actions (`POST /sindri/reviews/{owner}/{repo}/{number}/action`) stay local-only and are refused with `SND-AUTH-002`. For repositories using native approvals, enable GitHub branch protection's **"Dismiss stale pull request approvals when new commits are pushed"** so approvals only apply to the reviewed commit.
- Linear: read issues and projects (including live project reads), edit, comment, triage, toggle auto-triage on-call mode, and see whether Linear is connected. Connecting an account happens on the computer.
- Start an agent: pick a repo of the profile and an agent, and send its first prompt (`POST /sindri/sessions`). The agent runs without permission prompts. The route takes any agent of the catalog. The answer holds no tmux socket or pane, and a start error holds no folder. `GET /sindri/sessions/last-start` names the repos and agents, with no folders.
- Its own notification address: give it to the computer or take it back (see "Notification address").
- The app's shell: ping, status, the event stream, the command catalog.

Everything else is refused with `SND-AUTH-002`: remote access itself, pair codes, revoking, the profile, connections, setup, the `/sindri/ledger` route, MCP, restart and stop, workflows, todos and the Messages page (`/sindri/messages`, its conversations and their connection). The event stream is open and not filtered by type, so a device does see ledger events as they happen. Extra-usage grants have no route on main yet, so the list doesn't name them.

### High-risk questions

A workflow can ask before it pushes, merges, deploys, deletes or spends extra usage. Your yes counts at the keyboard and on a paired device. An agent session can answer such a question too, as it can run every command. A caller on the remote port that isn't paired can't, and neither can one of Sindri's services. The refusal comes before the answer is stored, so the question stays open.

- Each question row of `GET /sindri/needs-you` carries `highRisk`. A risk Sindri doesn't know yet reads as `true`. A phone can ask for Face ID before it sends such an answer. Sindri can't prove that the phone did.
- The run's record names the device: `approved from <device name>`.
- Sindri looks the device up again right before the command runs. If you revoked it after its yes, the command doesn't run.
- **The board's plan step doesn't look the device up.** In `board-plan-build`, a yes from a phone still starts the local build when you revoke the phone before the next step runs. After that yes an agent builds and commits on this machine, another agent reviews, and you get a report. No later step pushes, merges or runs a command by itself. But if your profile gives agents a GitHub push token, the build agent can push its own branch and open a PR. [Issue 5654](https://github.com/jthorare/agentic-workflow/issues/5654) closes this.

**What a stolen phone can do until you revoke it.** It can do everything in this section: approve a push, a merge, a deploy or a delete that a workflow asks about, type into a session's terminal, and start agents. Those agents run without permission prompts, in any repo of your profile, and they cost usage. A revoke does not end those agents, and a start already under way still finishes. End them on the computer. Face ID on the phone is the phone's own lock, not Sindri's. So revoke a lost phone first: `sindri remote revoke <device>`. Then take its key off the computer (see "A lost or stolen laptop or phone").

To stop a paired device from approving, change `PairedDevicesCount` in `src/Sindri/Aw.Sindri.Core/Commands/OwnerApproval.cs`. Both routes that answer a question read it, and so does the step that runs the command.

**A paired device can type into a session's terminal.** That is a shell on the host, as the host's user. Treat a paired device like an ssh key for this machine: pair only devices you own, and revoke one you lose.

That includes the Mate's terminal. The Mate has the owner's full rights, so a paired device that types to it can get done what the list above refuses directly, such as running a workflow.

The ledger records each command with the actor `remote:<device id>`.

## Start serve at login (macOS, optional)

Remote access needs no login job: the port is open whenever Sindri runs, and opening the app starts Sindri. Install the job only when the computer must be reachable before anyone opens the app.

`sindri serve install-daemon` writes `~/Library/LaunchAgents/dev.sindri.serve.plist` and loads it with `launchctl bootstrap gui/<uid>`. The job runs `sindri serve` at login and starts it again after a crash. A clean `sindri stop` stays stopped. `--dry-run` prints the plist and the commands. `--remove` unloads the job and deletes the file.

On Linux the command refuses with `SND-REMOTE-006` and installs nothing.

## Stay awake while it is on

A computer that sleeps can't answer a phone. So Sindri keeps this computer from idle sleep while the remote port is open and the computer is on power. It looks every 30 seconds.

- On battery, or after `sindri remote off`, the computer sleeps as usual.
- The screen still goes dark and locks. Closing the lid still puts a laptop to sleep, and so does choosing Sleep.
- macOS runs `caffeinate -i`. Linux runs `systemd-inhibit --what=idle`. Both end when serve ends.
- On Linux this stops logind's idle action. A desktop with its own sleep timer may not follow it. In that case, turn automatic suspend off in the desktop's power settings.
- To turn it off, run `sindri profile set remote.stayAwake false`.
- `sindri remote status` has a `sleep:` line while the port is open. `--json` has `sleep`: `kept-awake`, `switched-off`, `on-battery`, `no-tool` or `not-held` (the system refused the request, or Sindri has not asked yet).
- `sindri doctor` has a `remote:sleep` row when the computer may sleep.

## Notifications to the phone

A question that still blocks work after 20 seconds triggers one alert per batch. Only a single card question classified as low risk
gets the reply-capable `SINDRI_NEEDS_YOU` category. Other waits use `SINDRI_NEEDS_YOU_HIGH_RISK`.
A new review request or review round uses `SINDRI_PR_READY`. A new question for the Mate uses `SINDRI_MATE_UPDATE`.
Newer alerts replace older ones for the same computer and category.

Apple receives the actual work title and summary after the host scrubs credentials. Alerts include the opaque install key
in `open` and, where applicable, a target or a repository and pull request number. Treat this as work data when choosing
which computers to enable. The phone controls locked-screen previews.

Count changes trigger at most one silent widget refresh per minute per phone. It contains only `aps.content-available` and `open`.
The phone reads the current counts from Sindri. A revoked phone or one unused for 30 days receives nothing.

To enable sending on a computer, place both files under `$AW_SINDRI_HOME/apns/` in the host's private Sindri home.

1. Save the APNs authentication key as `key.p8` and run `chmod 600 "$AW_SINDRI_HOME/apns/key.p8"`. Sindri refuses symbolic links.
   The App Store Connect API key used for TestFlight uploads (`AuthKey.p8`) serves a different purpose. Keep it separate.
2. Save `key.json` with the ten-character Key ID, Team ID and the iOS app's bundle ID, for example
   `{"keyId":"KEY1234567","teamId":"TEAM123456","topic":"com.example.sindri"}`.

The mode keeps other users of the computer out. It does not keep out an agent session that runs outside the sandbox: that session runs as you and can read the key.

Without both files, the host sends nothing. Sindri retries transient alert failures for up to ten minutes.
An APNs rejection for an expired address clears that registration unless the phone registered again after Apple's timestamp.
A token-free warning stays on the paired device until it registers again or clears notifications.
The `remote:push` row in `sindri doctor` reports the current state and corrective action.

- off: no key file.
- a problem with the files: a missing key file, its rights, or an id that Apple can't have given.
- on hold: remote access is off.
- no paired phone has given an address.
- why the last notification did not get through, with the fix.
- on, with the count of phone addresses for each of Apple's two services (sandbox and production).

Doctor never contacts Apple. Apple can report a wrong or revoked key only when Sindri tries to send a notification.

A released iPhone app is signed with the Push Notifications right (`docs/ios/testflight.md`, "The app's rights"). Apple gives an older build no address, so no notification arrives there.

## Starting serve over ssh

`sindri --headless` works from an ssh login.

- **macOS.** A process of an ssh session can't read the login keychain. So the start hands serve to launchd, which runs it in your login session one time. The job file is `serve-once.plist` in the Sindri home, and it isn't installed. With nobody logged in at the Mac, serve runs in the ssh session and the start says so.
- **Linux.** Serve runs in a session of its own and outlives the ssh login. Some systems end all your processes at logout (`KillUserProcesses=yes`). There, the start prints the commands that keep serve running. Sindri never runs them for you.
- An ssh command often has a short PATH. When serve can't find `tmux`, `gh` or an agent, add their folder to the PATH of your shell's startup file.

## Health

`sindri doctor` has a `remote` row: off (someone ran `sindri remote off`), on and answering with the count of paired devices, or on with a closed port and the fix. `sindri remote status` prints why a port is closed. On macOS the `remote:daemon` row says whether the optional launchd job is installed. It never warns.
