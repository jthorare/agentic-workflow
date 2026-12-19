# RemoteLink

`RemoteLink` is the ssh link from the phone app to the Sindri on the person's computer. It signs in, pins the host key, pairs the phone, opens a port forward to Sindri and reconnects when the link drops.

The package holds no ssh library. iOS has no ssh program, so the head supplies the transport (SSH.NET, written apart from this package) through five ports. The package is Core, Features and Infrastructure like any full package, and the head is the Avalonia phone app.

## What it is made of

| Part | Holds |
|------|-------|
| `Aw.RemoteLink.Core` | Pure rules, the ports, and the link state machine (`ComputerLink`, `ComputerLinks`, `LinkDialer`, `LinkKeeper`). No I/O. |
| `Aw.RemoteLink.Features` | One slice per call a view model makes. Each slice is a thin wrapper over `ComputerLinks`. Also the parser for the two JSON answers. |
| `Aw.RemoteLink.Infrastructure` | Only what the scaffold generated. |
| `Aw.RemoteLink.Testing` | Fakes (`FakeSshTransport`, `FakeLinkHttp`, `InMemoryLinkSecrets`, `FakeLinkKeys`), `LinkRig`, and the abstract `SshTransportContract`. |

## The port for the head

The head implements these and registers them, together with a `LinkEnvironment`, before it calls `AddRemoteLinkFeatures()`.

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
| `TrustHostKey` | Pins the key that was shown and carries on with the call that waited. |
| `InstallKey(password)` | Signs in once with the password and adds the phone's key to `authorized_keys`. Reachable only after the host key is pinned. |
| `StartSindri` | Starts Sindri over ssh and connects when its remote port is open. It ends early when the start fails, remote access is off or the port is closed for a reason. |
| `PairAgain` | Pairs anew after the computer ended the phone's access. |
| `TrustComputerChange` | Accepts another Sindri behind the computer, forgets the old credential, and connects. |
| `RemoveKeyFromComputer` | Removes the phone's line from `authorized_keys` and ends idle. |
| `Disconnect` | Ends the link from any state with nothing left undisposed. |
| `Suspend` | The app calls it when it leaves the screen. A connected link turns into `CheckingLink`. Nothing closes, and nothing is probed until `Resume`. |
| `Resume` | The app calls it when it is back on the screen. A connected link reads `CheckingLink` until a new probe ends, and the probe starts at once. Idle, or failed with `ConnectionLost`: dials in the background with the stored credential, never pairing and never using a password. With no credential stored, idle stays idle. Any other failure: does nothing. |

## States

`LinkPhase`: Idle, Reaching, SigningIn, InstallingKey, CheckingHostKey, CheckingSindri, OpeningPort, Pairing, Connected, CheckingLink, Reconnecting, Failed. `Connected` carries the local port. `Reconnecting` carries the attempt number. `CheckingHostKey` carries what the person must judge, including the old key when it changed.

A view shows data as live in `Connected` only. iOS freezes the app when it leaves the screen, and a frozen ssh session can die without a word. So `CheckingLink` covers the time from `Suspend` to the end of the first probe that began after `Resume`. An answer that was asked for before `Resume` does not count, because it may be from before the freeze. This holds for a dial that ends in that time too.

An app that closes the link when it locks calls `Disconnect` at the lock, waits for it to end, and calls `Resume` on unlock.

## Failure reasons

| `LinkFailure` | Meaning | Retried by the reconnect loop |
|---------------|---------|-------------------------------|
| `WrongPassword` | The password was refused. | No |
| `PasswordsNotAllowed` | The computer takes no passwords. | No |
| `KeyRejected` | The computer does not know the phone's key. The app offers to add it. | No |
| `KeyRejectedAfterInstall` | The key was added and still refused. | No |
| `ConnectionRefused` | Nothing listens on the ssh port. | Yes |
| `Unreachable` | The first connect could not reach the computer. | Yes |
| `ConnectionLost` | The link was up, then went, and the tries ran out. | Ended |
| `SindriNotInstalled` | No `sindri` command on the computer. | No |
| `SindriNotRunning` | Sindri is installed and does not run. The app offers to start it. | For the first 5 tries (30 seconds), because `sindri restart` takes it away for a moment |
| `RemoteOff` | A person ran `sindri remote off`. | No |
| `ForwardingRefused` | Sign-in works, and sshd refuses the port forward. | No |
| `HostKeyChanged` | The computer shows another host key than the pin. | No |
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
12. Backoff is 1, 2, 4, 8, then 15 seconds. After `LinkEnvironment.ReconnectTries` tries (default 20) the link ends as `ConnectionLost` with the last cause.
13. One call at a time per computer. A second call gets `AW-LINK-002`. `Connect` while connected is a no-op. `Disconnect` is always accepted.
14. Sindri is found as `sindri` on the PATH, then `$HOME/.local/bin/sindri`, then `$HOME/.agentic-workflow/bin/cs/current/sindri`. None gives exit 127 and `SindriNotInstalled`.
15. A failed `ComputerChanged` carries the old and the new install id in `LinkState.InstallChange`, and the detail names them.
16. Start on Linux uses `setsid nohup`. Whether Sindri survives a logout without `loginctl enable-linger` is to be proven on a real box. The macOS start form is to be proven on a real Mac.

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

## Not built

- The SSH.NET adapter for `ISshTransport`.
- The iOS head and its view models.
- Extra-forward calls on `ComputerLink`. The transport already allows several forwards.
- The heavy-lane run of `SshTransportContract` against a user-level sshd.
