# Connect to the Sindri on another computer

`sindri remote connect <ssh host>` makes the Sindri on another computer usable from this one. Sindri starts your own
`ssh` program, opens a tunnel, pairs this computer and keeps the tunnel up. Nobody types a pair code and nobody writes an
ssh command. The host's side (the remote port, pairing, revoke) is in [remote.md](remote.md).

## Before the first connect

1. Sindri runs on the host, and remote access is on there. It is on unless someone ran `sindri remote off`; then run
   `sindri remote on`.
2. `ssh <host>` logs in from this computer with a key and no prompt. Passwords and second factors don't work: ssh runs
   with `BatchMode=yes`.
3. The host's login shell is sh, bash or zsh. csh, tcsh and fish before 3.1 can't run the command Sindri sends; connect
   then says so with the shell's own words (`SND-REMOTE-017`).
4. ssh already trusts the host's key. Sindri never accepts a host key for you. For a new host, run `ssh <host>` once in
   a terminal and answer ssh's question.

## The three verbs

| Verb | What it does | Exit |
|---|---|---|
| `sindri remote connect <ssh host> [--json] [--exit-on-stdin-close] [--no-pair]` | Keeps the tunnel until you press Ctrl-C. Prints one line per state. | 0 stopped by you, 1 ended in "needs you", 2 refused |
| `sindri remote list [--json]` | The hosts this computer knows, each with its state, and the host names of your ssh config that aren't added yet. | 0 |
| `sindri remote disconnect <ssh host> [--forget] [--json]` | Stops that host's tunnel. `--forget` also removes the pairing kept here. | 0 done, 2 refused or unknown host |

`<ssh host>` is what you would give ssh: a name from `~/.ssh/config`, or `user@host`. A name that starts with `-` is
refused. `AW_SINDRI_SSH_CONFIG` names another config file; Sindri passes it to ssh as `-F`.

An agent session that Sindri launched may run `list`. It may not run `connect` or `disconnect` (`SND-AUTH-002`).

## What connect does, in order

1. `ssh -G <host>` resolves the name the way ssh will. This gives the login and the port.
2. It takes the host's lock, `remote/hosts/<host>/keeper.lock`. A second connect for the same host gets `SND-REMOTE-019`.
3. It starts your `ssh` and signs in. ssh checks the host key against `known_hosts` itself. Sindri records the key on the
   first connect. When ssh later shows another key for that name, connect stops with `SND-REMOTE-011` before any command
   runs there, also when `known_hosts` already has the new key.
4. It runs `sindri remote status --json` on the host and reads the remote port and the install id. It never installs or
   starts Sindri there. With no install id, connect stops: no tunnel, no probe, no pair code. If this computer paired with
   another install under that name, it stops with `SND-REMOTE-023`.
5. It opens a forward from a free loopback port to the host's remote port. Then `GET /app/ready` must answer through it
   with the same install id.
6. With no credential for this host yet, it runs `sindri remote pair --json` on the host over ssh, then sends the code
   through the tunnel to `POST /app/pair`. The code is never in a command line, a log or on screen. The credential the
   host returns goes to `remote/hosts/<host>/device.token` (mode 600).
7. It writes `remote/hosts/<host>/control.json`, the same record the app reads for the local Sindri, and prints
   `connected`. While the tunnel is down, that file is gone.
8. It asks the host again and again while connected: `GET /app/ready` first, and the credential only when the install id
   is still the same. Missed answers or an ssh exit mean `reconnecting`. It starts again at step 3, after 1, 2, 4, 8, then
   15 seconds, for as long as you let it run. Each reconnect has a new local port; the app reads it from `control.json`.

The link is the library the phone app uses. How it runs ssh, and which options it sets, is in
[remote-link.md](../csharp/remote-link.md) under "The ssh program". Your ssh config's `ProxyJump`, `IdentityFile` and
agent settings apply as they do for plain ssh. Its `LocalForward`, `RemoteForward` and `RemoteCommand` lines don't.

Text from ssh and from the host goes through one filter before it reaches a message: control characters are dropped,
runs of whitespace become one space, and the text is cut to 300 characters. A pair code never goes into a message.

## When it pairs

Pairing over ssh needs nobody at the keyboard. So a device that the host revoked must not pair itself again. The rule:

- Only a `connect` you run pairs, at its start. The reconnect loop never pairs.
- `--no-pair` turns pairing off for the whole run. The app passes it when it starts your saved hosts at launch.
- A code goes out only after `/app/ready` showed the install id that ssh named. Another program on that port gets
  no code, and the stored credential stays.
- The credential belongs to one install, not only to the name. Connect records the install id in `host.json` when it
  pairs. When the name later reaches another install, connect stops with `SND-REMOTE-023` before the tunnel opens:
  the old credential is not sent and nothing pairs. Run `sindri remote disconnect <host> --forget`, then
  `sindri remote connect <host>`.

The host answers 401 when it revoked this computer, or when this computer didn't use the pairing for 30 days. Connect
then stops with `needs-you` and `SND-REMOTE-018`. To pair again, run `sindri remote connect <host>` yourself.

## States

| State | Meaning |
|---|---|
| `connecting` | The first dial is running. |
| `connected` | The tunnel answers. The line names `http://127.0.0.1:<port>`. |
| `reconnecting` | The tunnel was up and dropped (sleep, network). Sindri keeps trying. The line says why. |
| `needs-you` | Sindri stopped trying. The line holds the code, ssh's words and the fix. |
| `disconnected` | You stopped it. |

Sindri reconnects only after a first connect, for an unreachable host or a dropped tunnel. It also waits about 30 seconds
for a Sindri that restarts, then stops with `SND-REMOTE-015`. A revoked device (`SND-REMOTE-018`), another install behind
the name (`SND-REMOTE-023`), a changed host key and a
failed login end in `needs-you` at once.

## What ends, and what stays

Ctrl-C, `sindri remote disconnect` and the app closing end the ssh that this connect started. The host's Sindri keeps
running. `disconnect` finds the running connect by its recorded pid and start time, never by name.

After a `kill -9` of the connect its ssh ends by itself, because ssh reads a pipe that the connect held. One limit: ssh
waits until a connection that still runs through the tunnel closes. The next `connect` removes the old `control.json`.

Each host has its own folder, lock, port and credential, so several hosts stay connected at once.

## In the app

Connections has a "Remote hosts" section: add a host, see each host's state, and pick which Sindri the app shows with
"Use this host". The app runs `sindri remote connect <host> --json --exit-on-stdin-close` for each host it connects
and reads the same files. At launch it adds `--no-pair`. "Use this computer" goes back to the local Sindri.
