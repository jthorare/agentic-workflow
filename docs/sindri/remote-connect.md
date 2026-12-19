# Connect to the Sindri on another computer

`sindri remote connect <ssh host>` makes the Sindri on another computer usable from this one. Sindri starts your own
`ssh` program, opens a tunnel, pairs this computer and keeps the tunnel up. Nobody types a pair code and nobody writes an
ssh command. The host's side (the remote port, pairing, revoke) is in [remote.md](remote.md).

## Before the first connect

1. Sindri runs on the host, and remote access is on there: `sindri remote on`.
2. `ssh <host>` logs in from this computer with a key and no prompt. Passwords and second factors don't work: ssh runs
   with `BatchMode=yes`.
3. The host's login shell is sh, bash or zsh. csh, tcsh and fish before 3.1 can't run the command Sindri sends; connect
   then says so with the shell's own words (`SND-REMOTE-022`).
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

1. `ssh -G <host>` resolves the name the way ssh will.
2. It takes the host's lock, `remote/hosts/<host>/keeper.lock`. A second connect for the same host gets `SND-REMOTE-019`.
3. It runs `sindri remote status --json` on the host over ssh and reads the remote port and the install id. It never
   installs or starts Sindri there. If the host names no install id, connect stops here with `SND-REMOTE-022`: no
   tunnel, no probe, no pair code. If this computer already paired with that name and the host names another install
   id, connect stops with `SND-REMOTE-023` before the tunnel opens.
4. It starts `ssh -N -L 127.0.0.1:<local>:127.0.0.1:<remote port>` with the options below. The local port is the one
   it used last time when that port is still free.
5. It waits until `GET /app/ready` answers through the tunnel with the same install id, for 20 seconds at most. An
   empty answer or another id is `SND-REMOTE-023`. If ssh exits first, the state line shows ssh's own words.
6. With no credential for this host yet, it runs `sindri remote pair --json` on the host over ssh, then sends the code
   through the tunnel to `POST /app/pair`. The code is never in a command line, a log or on screen. The credential the
   host returns goes to `remote/hosts/<host>/device.token` (mode 600).
7. It writes `remote/hosts/<host>/control.json`, the same record the app reads for the local Sindri, and prints
   `connected`.
8. Every 15 seconds it asks `GET /app/ready` first. Only when the install id is still the one of this dial does it send
   the credential to the probe. Another id ends the tunnel with `SND-REMOTE-023`, and the credential is not sent that
   round. Two missed answers or an ssh exit mean `reconnecting`: it closes ssh and starts again at step 3, after 1, 2,
   4, 8, then 15 seconds. The wait starts over after the first good probe of a connect, not at the moment ssh comes up.

ssh options, always, on the tunnel and on the two short runs (`ssh -G` and the status and pair commands):
`BatchMode=yes`, `ConnectTimeout=10`, `ServerAliveInterval=15`, `ServerAliveCountMax=3`, `PermitLocalCommand=no`,
`ForwardAgent=no`, `ForwardX11=no`, `RemoteCommand=none`, and `--` before the host. The tunnel adds
`RequestTTY=no`, `ControlMaster=no` and `ControlPath=none`. The short runs add
`ClearAllForwardings=yes`, so a `LocalForward` line in your config can't break a status read. The tunnel never sets it:
it would clear the tunnel's own `-L`. Your ssh config's `ProxyJump`, `IdentityFile` and agent settings apply as they do
for plain ssh.

A `LocalForward`, `RemoteForward` or `DynamicForward` line in your config for that host can fail, usually because you
have another ssh session to it open. ssh then says "Address already in use" and keeps running. The tunnel runs
without `ExitOnForwardFailure`, so that failure doesn't end it. Whether the tunnel's own forward works is decided by
the `/app/ready` answer on its port, within 20 seconds.

Text from ssh and from the host goes through one filter before it reaches a message: control characters are dropped,
runs of whitespace become one space, and the text is cut to 300 characters. A pair code never goes into a message. When
`remote pair` fails, the message quotes the last line of its stderr only.

## When it pairs

Pairing over ssh needs nobody at the keyboard. So a device that the host revoked must not pair itself again. The rule:

- Only the first dial of a `connect` pairs. The reconnect loop never pairs.
- `--no-pair` turns pairing off for the whole run. The app passes it when it starts your saved hosts at launch.
- A code goes out only after `/app/ready` showed the install id that ssh named. Another program on that port gets
  no code, and the stored credential stays.
- The credential belongs to one install, not only to the name. Connect records the install id in `host.json` once it
  connects. When the name later reaches another install, connect stops with `SND-REMOTE-023` before the tunnel opens:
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

Sindri reconnects only after a first connect, and only for an unreachable host (`SND-REMOTE-013`), a stopped Sindri
(`SND-REMOTE-015`) or a dropped tunnel (`SND-REMOTE-017`). A revoked device (`SND-REMOTE-018`), another install behind
the name (`SND-REMOTE-023`), a changed host key and a
failed login end in `needs-you` at once.

## What ends, and what stays

Ctrl-C, `sindri remote disconnect` and the app closing end the ssh process that this connect started, by its recorded
pid and start time. Nothing is killed by name, and the host's Sindri keeps running. A connect that was killed with
`kill -9` can leave its ssh behind; the next `connect` or `disconnect` for that host ends that recorded ssh first. If Sindri can't read the start time of a new ssh, nobody could end it later by its
mark, so Sindri ends that ssh at once and fails the connect with `SND-REMOTE-017`.

The short ssh runs that read the status and mint the pair code are not recorded. After a `kill -9` of connect they end
by themselves within 30 seconds.

One limit, checked in the model `specs/tla/RemoteTunnel` (witness `UnrecordedWindow`): a `kill -9` in the instant
between ssh starting and its pid being written leaves an ssh that no record names. It ends when the host drops it or
at logout.

Each host has its own folder, lock, port and credential, so several hosts stay connected at once.

## In the app

Connections has a "Remote hosts" section: add a host, see each host's state, and pick which Sindri the app shows with
"Use this host". The app runs `sindri remote connect <host> --json --exit-on-stdin-close` for each host it connects
and reads the same files. At launch it adds `--no-pair`. "Use this computer" goes back to the local Sindri.
