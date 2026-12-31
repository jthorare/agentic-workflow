# RemoteLink

`RemoteLink` is the ssh link to the Sindri on another computer. The phone app uses it, and so does `sindri remote connect` ([remote-connect.md](../sindri/remote-connect.md)). It signs in, pins the host key, pairs this device, opens a port forward to Sindri and reconnects when the link drops.

iOS has no ssh program, so the phone runs an ssh client inside the app: SSH.NET, behind a port. A computer has one, so there the same port runs the person's own `ssh`. The package is Core, Features and Infrastructure like any full package. The app around it is the Avalonia phone app.

## What it is made of

| Part | Holds |
|------|-------|
| `Aw.RemoteLink.Core` | Pure rules, the ports, and the link state machine (`ComputerLink`, `ComputerLinks`, `LinkDialer`, `LinkKeeper`). No I/O. |
| `Aw.RemoteLink.Features` | One slice per call a view model makes. Each slice is a thin wrapper over `ComputerLinks`. Also the parser for the two JSON answers. |
| `Aw.RemoteLink.Infrastructure` | The phone's ssh client (`Ssh/SshNetTransport`, on SSH.NET 2026.0.1) and the computer's (`OpenSsh/OpenSshTransport`, the `ssh` program). The HTTP calls through the forward (`Http/ForwardedHttp`), with the routes that the app passes in. |
| `Aw.RemoteLink.Testing` | Fakes (`FakeSshTransport`, `FakeLinkHttp`, `InMemoryLinkSecrets`, `FakeLinkKeys`), `LinkRig`, and the abstract `SshTransportContract`. |

## The port for the head

The head calls `AddRemoteLinkInfrastructure()`, `AddRemoteLinkForwardedHttp(...)` and `AddRemoteLinkFeatures()`. It registers `ILinkSecrets`, `ILinkKeys`, a `LinkEnvironment` and a `TimeProvider` itself. `AddRemoteLinkInfrastructure()` gives `ISshTransport`. `AddRemoteLinkForwardedHttp(...)` gives `ILinkHttp`.

A computer calls `AddRemoteLinkOpenSshInfrastructure(configFile)` in its place. It calls `AddRemoteLinkForwardedHttp(...)` too. The first gives `ISshTransport` over the ssh program and an `ILinkKeys` with no key, because ssh signs in with the person's own. With no key to write, `InstallKey` and `RemoveKeyFromComputer` fail before anything runs on the other computer. `sindri` keeps one `ComputerLink` itself and needs only `AddRemoteLinkAnswers()` of the features.

| Port | Job |
|------|-----|
| `ISshTransport` | `Open(endpoint, signIn, trust, ct)` opens a connection and signs in. The `trust` callback decides about the host key before any sign-in. A refusal returns `HostKeyRejected` with the key that was shown. |
| `ISshSession` | `Run(command, limit, ct)` runs one command. `Forward(remotePort, ct)` forwards a local loopback port to any loopback port on the computer. A session may hold several forwards, and each disposes on its own. `Dropped(ct)` completes when the link dies. |
| `ILinkSecrets` | `Load`, `Save` and `Remove` one `StoredLink` per computer: the host key pin, the device credential, and the install the phone paired with. |
| `ILinkKeys` | `KeyFor(computer)` gives the phone's own key as an `IKeySigner`. The private half stays in the platform. |
| `ILinkHttp` | `Reached`, `Pair` and `Check` talk to Sindri through the forward. |

The forward is the carrier today. A stdio carrier may replace it later, so nothing else in Core assumes TCP forwarding.

A dispose of a session or forward must return within a short limit even after the link died. The ssh library's own disconnect hangs on a dropped link, so the adapter disposes on the side. The state machine never awaits a dispose. `SshTransportContract` checks this.

## Calls

`ComputerLink` answers each call with the `LinkState` it ended in.

| Call | Does |
|------|------|
| `Connect` | Reaches the computer, signs in with the key, checks Sindri, opens the forward, pairs if the phone has no credential, and keeps the link. |
| `ConnectWithoutPairing` | Connects as `Connect` does and never asks the person anything: it never pairs, and a host key with no pin ends as `HostKeyChanged`. It is for a connect that no person asked for. |
| `TrustHostKey` | Pins the key that was shown and carries on with the call that waited. |
| `InstallKey(password)` | Signs in once with the password and adds the phone's key to `authorized_keys`. Reachable only after the host key is pinned. |
| `StartSindri` | Starts Sindri over ssh and connects when its remote port is open. It ends early when the start fails, remote access is off or the port is closed for a reason. |
| `PairAgain` | Pairs anew after the computer ended the phone's access. |
| `TrustComputerChange` | Accepts another Sindri behind the computer, forgets the old credential, and connects. |
| `RemoveKeyFromComputer` | Removes the phone's line from `authorized_keys` and ends idle. |
| `Disconnect` | Ends the link from any state with nothing left undisposed. |
| `Suspend` | The app calls it when it leaves the screen. A connected link turns into `CheckingLink`. Nothing closes, and nothing is probed until `Resume`. |
| `Resume` | The app calls it when it is back on the screen. A connected link reads `CheckingLink` until a new probe ends, and the probe starts at once. Idle, or failed with `ConnectionLost` or `Unreachable`: dials in the background with the stored credential, never pairing and never using a password. With no credential stored, the link stays as it is. Any other failure: does nothing. |
| `NetworkChanged` | The app calls it when the phone has another network. A connected link reads `CheckingLink` and is raced as after a return. A link that waits to try again tries at once, but no sooner than 2 s after the last dial. A link that failed as `Unreachable`, or as `ConnectionLost` with `Unreachable` as the last cause, dials again as after `Resume`, also when the change came while the failing call still ran. Off the screen, and in every other state with no link up, it dials nothing. |

## States

`LinkPhase`: Idle, Reaching, SigningIn, InstallingKey, CheckingHostKey, CheckingSindri, OpeningPort, Pairing, Connected, CheckingLink, Reconnecting, Failed. `Connected` carries the local port. `Reconnecting` carries the attempt number. `CheckingHostKey` carries what the person must judge, including the old key when it changed.

A view shows data as live in `Connected` only. iOS freezes the app when it leaves the screen, and a frozen ssh session can die without a word. So `CheckingLink` covers the time from `Suspend` to the end of the first probe that began after `Resume`. An answer that was asked for before `Resume` does not count, because it may be from before the freeze. This holds for a dial that ends in that time too.

The 15 s check that already waits for its answer at a return or a changed network is given up at once, and its late answer changes nothing: no state, and no credential is sent for it. The keeper doesn't wait for a given-up check to end, also one that ignores its cancellation. After a return or a changed network the old link is asked first. That check is kept when another return or changed network comes during the race, and the 1.5 seconds count from the first one of the race. When it has not answered within 1.5 seconds (`LinkRules.ReturnPatience`), a reconnect's dial starts beside it. The first that answers stays and the other is closed. A return or another changed network during the race, or during a reconnect's dial, gives that dial up and starts another: what runs over the old network may never answer. The dials of a lost or raced link begin at least 2 seconds apart (`LinkRules.DialGap`), so there are at most 30 a minute however often such events come. The phone counts another network when the interfaces in use change (by name and type), or when with the same interfaces a known address or gateway has gone; one that is only added is the same network still coming up. Addresses are read from the first interface of the path, and after a tunnel also from the one under it; a read that fails keeps the last ones. Of an IPv6 address only the first 64 bits count, so a temporary address that rotates is no change, and link-local addresses (IPv4 169.254 too) are left out. A new name server is left to the probe. A switch from one Wi-Fi straight to another is told by its address or gateway; two networks that give the phone the same address behind the same gateway address still look the same and are left to the probe. Which changes iOS reports was not yet tried on a real iPhone ([#6205](https://github.com/jthorare/agentic-workflow/issues/6205)). The new dial never pairs, and it checks the host key and the install id as every reconnect does.

An app that closes the link when it locks calls `Disconnect` at the lock, waits for it to end, and calls `Resume` on unlock.

The phone app tells `Suspend` to every link (`ComputerLinks.Suspend`), so nothing dials off the screen. At the return (`ComputerLinks.Resume`) every link hears that the app is back, and one computer is dialled: the connected one, else the one that was being dialled or failed as `Unreachable`, `ConnectionRefused` or `ConnectionLost`. It never dials by itself for a refused key, a changed or unknown host key, a revoked device or another Sindri, and picking another computer lets a lost one go. It passes `NetworkChanged` to the connected computer, else to the one it last tried. The lock disconnects every link (`ComputerLinks.DisconnectAll`).

## Failure reasons

| `LinkFailure` | Meaning | Retried by the reconnect loop |
|---------------|---------|-------------------------------|
| `WrongPassword` | The password was refused. | No |
| `PasswordsNotAllowed` | The computer takes no passwords. | No |
| `KeyRejected` | The computer does not know the phone's key. The app offers to add it. | No |
| `KeyRejectedAfterInstall` | The key was added and still refused. | No |
| `ConnectionRefused` | Nothing listens on the ssh port. | Yes |
| `Unreachable` | The first connect could not reach the computer. | Yes |
| `ConnectionLost` | The link was up, then went, and the tries ran out, or the device couldn't use its own key five times. The phone app has no limit of tries (rule 12). | Ended |
| `SindriNotInstalled` | No `sindri` command on the computer. | No |
| `SindriNotRunning` | Sindri is installed and does not run. The app offers to start it; on a lost link of the phone app, the banner does after 20 seconds. | For the first 5 tries (30 seconds), because `sindri restart` takes it away for a moment. No limit in the phone app |
| `RemoteOff` | A person ran `sindri remote off`. | No |
| `ForwardingRefused` | Sign-in works, and sshd refuses the port forward. | For the first 5 tries, like `SindriNotRunning`. No limit in the phone app |
| `HostKeyChanged` | The computer shows another host key than the pin. | No |
| `KnownHostsRefused` | This computer's own ssh doesn't trust the host key: it is new to `known_hosts`, or it changed. It never happens on a phone. | No |
| `ComputerChanged` | Another Sindri answers than the one the phone paired with. | No |
| `AccessEnded` | The computer no longer knows this phone. The credential stays until the person pairs again. | No |
| `Cancelled` | The person cancelled. The link itself ends idle on a cancel and never sets this one. | No |
| `Other` | Anything else. The detail has the cleaned text. | Yes |

Every text that comes from the computer or the library goes through `LinkRules.Clean` before it reaches a state: no control characters, one space per whitespace run, at most 300 characters.

## Rules

1. The install id comes before every secret. The status names it, the forward must answer with the same id, and a paired phone must see the id it paired with. Only then does the credential or a pair code go out.
2. The phone pairs only inside `Connect` and `PairAgain`, which a person calls. A reconnect never pairs.
3. A check that answers 401 ends the link as `AccessEnded` and keeps the credential. A 403 or 503 is not `AccessEnded`.
4. The password is never stored, logged, shown or put in a command. It goes only to a session whose host key matches the pin. With no pin the person is asked first. With another key the call stops.
5. The pair code travels only through the forward. The phone's name and the computer's display name never enter a shell command.
6. Shell lines hold only a validated key line and a validated marker (letters, digits and hyphens).
7. Adding to `authorized_keys` appends on the computer. It checks the key is not there, adds a newline when the file lacks one, appends with `>>` and looks for the line again. It writes nothing to a file it can't read or a link to a missing file. It leaves the file modes alone.
8. Removing is the only rewrite, and it fails closed. A temp file beside the real target gets every line but the phone's. Those two parts must add up to the old file in lines and bytes, and no other line may hold the key. Then the temp file gets the target's mode and owner and replaces it with `mv`. A symlink stays a symlink. Last, the script reads the file again. On a failed check the old file stays as it was.
9. The phone reports a removed key only for `removed`. It signed in with that key, so `none` means that the computer takes the key from somewhere else, and that is a failure.
10. Accepting a changed host key or another computer replaces the pin or the paired install and forgets the credential in the same store write.
11. The remote port comes from `remotePort` in the status on every dial. No constant is used.
12. Backoff is 1, 2, 4, 8, then 15 seconds. After `LinkEnvironment.ReconnectTries` tries (default 20) the link ends as `ConnectionLost` with the last cause. The phone app sets `LinkEnvironment.KeepTrying`: no number of tries ends its link, the waits are 1, 2, 4, 8, 16, then 30 seconds (each shortened by up to a fifth at random), and `LinkState.NextTry` says when the next try dials. Only what a person has to change ends it, and the device's own key refused five times in a row. Right after a return or a changed network the first try has no wait, but starts no sooner than 2 s after the last dial, and is not counted, and either one ends a wait that runs. A return dials an idle, lost or refused link, and a return or a changed network dials after `Unreachable`, also when that was the last cause of tries that ran out, with the same 2 s gap. When such a dial fails in a way a reconnect tries again, and the link was up before, with no pair, install or trust call since, the link goes on as after a drop: `Reconnecting`, the same waits and bound. A link that never came up stays failed and dials again only at a return or a changed network. No dial starts with the app off the screen. The gap is waited out before the dial takes the link, so a tap in the meantime is not refused. `Suspend` and `Disconnect` end what waits.
13. One call at a time per computer. A second call gets `AW-LINK-002`. `Connect` while connected is a no-op. `Disconnect` is always accepted.
14. Sindri is found as `sindri` on the PATH, then `$HOME/.local/bin/sindri`, then `$HOME/.agentic-workflow/bin/cs/current/sindri`. None gives exit 127 and `SindriNotInstalled`.
15. A failed `ComputerChanged` carries the old and the new install id in `LinkState.InstallChange`, and the detail names them.
16. Start on Linux uses `setsid nohup`. Whether Sindri survives a logout without `loginctl enable-linger` is to be proven on a real box. The macOS start form is to be proven on a real Mac.

## The ssh client

SSH.NET has some habits that `Aw.RemoteLink.Infrastructure/Ssh` works around:

1. After a drop `IsConnected` stays true, and a disconnect can wait for an answer that never comes. The drop comes from `ErrorOccurred`. A server that sends a goodbye message first raises no such event, so the session also reads `IsConnected` each second: after a goodbye it is false. Each close runs on its own background thread. The caller waits at most 2 seconds for a live session, and not at all for a dropped one.
2. It raises the host key event again each time the session changes its keys. `HostKeyGate` asks the trust callback once. The same key gets the same answer, and another key ends the session.
3. It doesn't say why a forwarded connection failed. `SshNetSession.Forward` sends one connection through the new forward. When that closes, it tries the port of the ssh server itself, which surely listens. When that one gives no greeting either, the result is `ForwardRefused`. A server that allows only Sindri's port (`PermitOpen`) gives the same result while Sindri restarts. So the text names both causes, and a reconnect tries again a few times. A server that forbids only Sindri's port (`PermitOpen`) is not told apart from a Sindri that doesn't answer.
4. It signs in with blocking waits, also in `ConnectAsync`. The connect runs on the thread pool, and a cancelled caller leaves at once.

A password goes out as `password`, and as the answer to a `keyboard-interactive` question that hides what is typed. A question that shows what is typed gets an empty answer.

The calls through the forward (`src/RemoteLink/Aw.RemoteLink.Infrastructure/Http/ForwardedHttp`) are one adapter for the phone app and for `sindri remote connect`. Each app adds it with `AddRemoteLinkForwardedHttp` and passes in the other end's routes (`SindriRoutes`, `docs/csharp/sindri-contracts.md`), so the link library names no route of Sindri. The adapter calls only `127.0.0.1`, with no proxy, no redirect and no cookie. It reads at most 64 KB and waits at most 10 seconds. A status of 500 or more on `/app/ready` counts as no answer.

## The ssh program

`OpenSshTransport` starts one long-running ssh for each connection, with the person's config, keys, agent and `known_hosts`. Each command and each forward is a short ssh that talks to the first one through its control socket. Its rules:

1. ssh's own host key check stays on: `StrictHostKeyChecking=yes`, whatever the config says. Nobody is asked anything (`BatchMode=yes`). The `trust` callback gets the key that ssh accepted, which ssh hands over through `KnownHostsCommand` (OpenSSH 8.7 or later), before any command runs. It never comes from ssh's output: a server's login banner is printed there. A `KnownHostsCommand` of the person's own config doesn't run on this connection, so a host key that only that command knows is refused: add it to `known_hosts`. An ssh older than 8.7 is refused with its version.
2. Arguments go as a list, never through a shell string here. A host or user that starts with `-` is refused before ssh starts, and `--` stands before the host.
3. No password and no pair code is ever on a command line or in the environment.
4. The control socket lives in a new 0700 folder under the temp folder. Its path must fit the 104 bytes macOS allows, or the open fails and says so.
5. The short ssh reads no config file, so no `LocalForward` line rides along. It has a proxy command that always fails. Without that, an ssh that finds no first ssh would sign in on a connection of its own.
6. A close stops only the ssh that this link started, through the process object it holds. Nothing is looked up by name.
7. The long-running ssh runs `cat >/dev/null` on the computer and reads a pipe that this process holds. When this process ends, also after `kill -9`, the pipe closes and ssh ends by itself. One limit: ssh waits for a forwarded connection that another program still holds open, and ends when that closes.

Both transports pass the same `SshTransportContract`. `ControlMaster` needs a Unix socket, so this transport is for Linux and macOS. It is tried on Linux only.

## Real ssh tests

`tests/Aw.RemoteLink.Tests/Ssh` starts an sshd of its own: the current user, a free loopback port, a throwaway host key and key file. Each command runs with HOME in a temp folder. The tests are in the heavy lane and skip a box without an sshd program:

```bash
dotnet test --project tests/Aw.RemoteLink.Tests --filter-trait "Lane=heavy"
```

An sshd without root can't check a password, so the password sign-in is tried by hand against a throwaway server.

## Shell script tests

The commands the link sends are fixed strings in `AuthorizedKeysCommands` and `SindriCommands`. The tests in `tests/Aw.RemoteLink.Tests/Scripts` run those exact strings under `sh`, `dash`, `bash --posix`, `zsh` and `busybox sh`, each test in its own temp HOME (integration lane). They skip a shell that is not installed and skip everything on Windows.

- Add: no file, empty file, no final newline, key already there, file symlink, `.ssh` symlink, missing `.ssh` (0700 and 0600).
- Remove: line first, middle, last or alone, several copies, two adds that overlap for real, a comment line, absent, two phones, symlink, mode kept, CRLF kept, unwritable folder, unreadable file, failed `mv`, an `mv` that does nothing, failed write, a byte that is no text under a UTF-8 locale.
- Remove fails closed: a folder it can't enter, a link to a missing file, a `grep` that leaves out one line too many, and the key in another line.
- `busybox sh` runs its own `grep`, `mv` and `stat`, so the tests with stubs leave it out. A shell that isn't installed is a skip that names it.
- BSD tools: stubs for `stat` and `readlink` that act like the macOS ones prove the fallback path.
- HOME with a space and HOME with a quote, for add, remove, find and both start forms.
- Find sindri on PATH, in `$HOME/.local/bin`, in the toolkit folder, or nowhere (exit 127).
- Start: a stub `sindri` records its path, its arguments and its session id. `uname` and `launchctl` are stubs.

Not simulated: macOS itself (`stat` and `readlink` are stubbed), a file owner other than the current user (needs root), a file ACL (a remove drops it), and a real full disk (stubs that fail stand in). One known byte change: a kept last line that had no final newline gains one, because `grep -v` writes it.

## Not tried

- The ssh program on macOS, through a jump host (`ProxyJump`), with a key that wants a touch, and with a key whose password no agent holds.

## Not built

- The iOS head and its view models.
- Extra-forward calls on `ComputerLink`. The transport already allows several forwards.
- A run on iOS or macOS, and a NativeAOT build for iOS.
- `mlkem768x25519-sha256`: the sshd on the test box is OpenSSH 9.6, which doesn't have it.

## A saved identity that can't be read

A store that has something for a computer and can't read it returns `StoredLink.Unreadable`, never `StoredLink.Empty`.
The link then ends in `SavedIdentityUnreadable` before it dials, so no password and no credential goes out.
`CheckFingerprintAgain` is the one way out, and it is the person's tap: it asks about the fingerprint as for a new computer, then pairs.
