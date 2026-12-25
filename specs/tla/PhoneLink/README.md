models: src/RemoteLink/Aw.RemoteLink.Core/ComputerLink.cs src/RemoteLink/Aw.RemoteLink.Core/ComputerLink.Calls.cs src/RemoteLink/Aw.RemoteLink.Core/ComputerLink.Resume.cs src/RemoteLink/Aw.RemoteLink.Core/DialPace.cs src/RemoteLink/Aw.RemoteLink.Core/LinkDialer.cs src/RemoteLink/Aw.RemoteLink.Core/LinkKeeper.cs src/RemoteLink/Aw.RemoteLink.Core/LinkKeeper.Race.cs src/RemoteLink/Aw.RemoteLink.Core/LinkRules.cs src/RemoteLink/Aw.RemoteLink.Core/SideDispose.cs src/RemoteLink/Aw.RemoteLink.Core/HostKeyRule.cs src/RemoteLink/Aw.RemoteLink.Core/LinkStateBox.cs src/RemoteLink/Aw.RemoteLink.Core/AuthorizedKeysCommands.cs

# PhoneLink

The in-process ssh link from the phone to one computer's Sindri: the person's calls, the dial, the keeper loop, iOS backgrounding, Disconnect, and the two `authorized_keys` scripts. Adapted from `specs/tla/RemoteTunnel` (no child process, no pids, no lock file).

## Models

The race after a return or a changed network (a second dial beside the old link) is not here: see `specs/tla/ReturnRace`. This model keeps the older return, where the old link is judged first and the dial follows.

- `PhoneLink.tla`: one dial machine per driver (`c1`, `c2` are call slots, `k` is the keeper's own dial). Steps: open session (pin decides), status (install id), forward, ready read, sign-in or pair, credential check, hand-over to the keeper, `SideDispose` (fire and forget; a dispose may hang and is then counted as abandoned).
- The keeper: wait (dropped / 15 s tick / kick), probe (read the install id, then check the credential), judge (second miss or a kick ends the link), backoff, reconnect dial with `MayPair` false. The 15 s check that waits for its answer at a return is given up, and the kick starts a new one. A return after the keeper's last look at the link ends the next wait before a try; `moved` is what the code reads for that (`LinkKeeper._dialRound` against the box's round) and `owed` is the return itself.
- The host: the two scripts of `AuthorizedKeysCommands` as steps (install: grep, then append; remove: grep -v to a temp file, then mv over the target), a script kill.

## Actors

1. The person: Connect, PairAgain, InstallKey(password), TrustHostKey, TrustComputerChange, RemoveKeyFromComputer, Disconnect. A second call while one runs is refused (the busy flag, AW-LINK-002).
2. The keeper loop (`LinkKeeper.Run`).
3. The environment: a session drops, the host key flips, the far end of the forward becomes another install or another program, the computer is swapped, the host revokes the device (401), sshd stops accepting the key, a dial step fails, the forward is refused.
4. iOS: Suspend (a connected link reads Checking from here), Background (the freeze: no step runs; sessions may die silently), Return, then Resume (makes every proof that began before it old, wakes the keeper of a link, and from Idle, after ConnectionLost or after Unreachable dials once with the stored credential; a changed network dials after Unreachable and after ConnectionLost).
5. A dispose that never returns.

## Invariants

- `SecretOnlyToExpectedHost`: the credential and the pair code go out only in a round whose ready read showed the install id the status named.
- `PasswordOnlyAfterTrustedHostKey`: the password goes out only on a session whose presented key equals the pin, so only after the person trusted it.
- `HostKeyGate`: a session with a key other than the pin gets no sign-in; the state is CheckingHostKey (changed) until TrustHostKey.
- `PersonOnlyPairs`: a pair step runs only inside Connect or PairAgain, never in a reconnect, never in Resume, never after a 401 by itself.
- `PasswordOnce`: the password is used in at most one session and is not held after the call returns.
- `NoStaleLive`: while Connected over a session known dropped, in the foreground, the keeper is in a loop step that will end it (wait, probe, judge); never idle.
- `NeverLiveUnproven`: a session that died while the app slept is never shown as Connected, before the freeze, after the return or after Resume.
- `NoReturnWaitedOut`: a return after the keeper's last look at the link is never followed by a waited-out backoff.
- `NoReturnBehindOldCheck`: after a return no look waits for a 15 s check that began before it. The check of a return's own race is not part of this: the code keeps it through a later return, and the 1.5 s count from the first return of that race.
- `NothingLeftOpen`: after Disconnect, no session is open; only abandoned disposes remain, counted and at most `MaxAband`.
- `OneDialAtATime`, `OneCallAtATime`: at most one dial in flight; at most one call running.
- `OldCredentialNeverToNewComputer`: a credential minted for install A is never sent to install B; trusting a changed key or computer forgets the credential and the paired install in one step.
- `RefusedForwardNeverRetried`: ForwardingRefused ends the dial; the loop does not retry it.
- `KeyLineOnceWhenSequential`: without two overlapping install scripts `authorized_keys` holds the phone's line at most once.
- `RemoveTakesEveryCopy`: a remove script that finished leaves none of the phone's lines, also after two overlapping installs wrote two.
- `NoPartialFile`: a remove script that is killed leaves the old `authorized_keys` or the new one.
- Liveness: `DropEndsConnectedOrFailed` (a drop ends Connected again or Failed, never a stall) and `DisconnectReachesIdle` (Disconnect ends Idle even with a hanging dispose).

## Configs and bounds

| cfg | covers |
|-----|--------|
| `PhoneLink.cfg` | Connect, PairAgain from stored credential none or valid and pin none or k1; revoke, flips, swap, refusal, 1 drop |
| `PhoneLinkTrust.cfg` | TrustHostKey, TrustComputerChange, up to 2 host/far-end changes |
| `PhoneLinkPassword.cfg` | InstallKey from an unpinned computer, then trust |
| `PhoneLinkKeys.cfg` | InstallKey and RemoveKeyFromComputer on the scripts, 1 kill, 1 drop |
| `PhoneLinkLoop.cfg` | Connect, drops, Background and Return, Resume, Disconnect at any point, up to 2 tries |
| `PhoneLinkUnreachable.cfg` | The loop configuration with one step that fails, so a dial ends unreachable and Resume or a changed network dials it again |
| `PhoneLinkDisconnect.cfg` | Connect with Disconnect at any point and a disposable that may hang |
| `PhoneLinkLiveDrop.cfg`, `PhoneLinkLiveDisconnect.cfg` | the two liveness properties (weak fairness on every step, foreground) |

## Gaps

Each `gaps/*.cfg` flips one constant and must fail on the invariant named on its first line: `ReconnectPairs`, `ResumePairs`, `PasswordBeforeHostKeyCheck`, `SignInAfterChange`, `InlineDispose` (liveness), `SkipIdCheck`, `NoBusyFlag`, `KeepCredentialOnTrust`, `RetryRefused`, `StaleAfterReturn` (no Suspend mark: Connected over a session that died in the freeze), `LookAfterTheDrop` (the reconnect reads the round only as it starts, so a return just as the drop is found is waited out, `NoReturnWaitedOut`), `CheckOutlivesReturn` (a check that waits at a return goes on, so the look after the return waits for it, `NoReturnBehindOldCheck`), `RemoveKilledMidWrite` (a remove that writes over the file in place) and `RemoveOneCopy` (a remove that takes one copy only). One witness shows a limit the code has: `InstallTwoRuns` (two overlapping install scripts both pass the grep and both append). Remove takes every copy, so the limit leaves no access behind.

## Not modelled

A late answer of a given-up check (the model drops it with the check), a changed network while the keeper runs, and a return during the race after a return (see `specs/tla/ReturnRace`).

The ssh library, timeouts and the 15 s tick as data, the Http payloads, `LinkRules.Clean`, the keystore, notification delivery, and the content of `authorized_keys` beyond the count of the phone's line and a partial-file flag. A line another program adds to `authorized_keys` between the remove script's read and its `mv` is lost. An install script that the computer still runs after the phone gave up can add the line after a later remove ended. `grep -qF` matches any line that contains the key body, not only the phone's own line; the model treats a match as the phone's line. A refused connection and the last cause of a lost link are not modelled: the model's `unreach` stands for a refused connection too, and `ResumeCall` and `NetworkCall` take every `lost` link as one whose last try found nothing (the code leaves a lost link whose key was refused to a return). `ResumeCall` is one dial; the code goes on as a reconnect when that dial fails and the link was up before, and that is not modelled either. Liveness with Background is not checked (strong fairness was too slow); Background is checked for safety only.

## Run

```
scripts/tlc-check.sh specs/tla/PhoneLink
scripts/tlc-check.sh --witnesses specs/tla/PhoneLink
```
