------------------------------ MODULE RemoteTunnel ------------------------------
(* The tunnel keeper of 'sindri remote connect <ssh host>' for ONE host. See README.md.
   Actors: Keepers (the loop, one per 'connect' process), ssh children (pid slots), a stop request (Ctrl-C, SIGTERM, stdin
   closed) seen only at an await point, 'remote disconnect' D (another process), SIGKILL of a keeper, pid reuse by a foreign
   process, a revoked device token.
   A mark (ProcessMark) is <<pid, generation>>: the generation stands for the start time. NilM = no mark.
   Keeper pc (kst): idle, adopt, start, dial, opened, through, watching, unpub, disposeDial, disposeLive, backoff, wait,
   then clean (left by a clean path: End() and the lock released), killed (SIGKILL) or refused (the host lock was taken). *)
EXTENDS Integers, FiniteSets

CONSTANTS Keepers, Pids,
          MaxOcc, MaxKills, MaxFaults,       \* bounds: process starts (ssh + foreign), SIGKILLs, environment failures
          StopsAllowed, RevokeAllowed, KillsAllowed, DiscAllowed, ReuseAllowed, FatalAllowed,
          DiscDirect,         \* gap: Disconnect stops the recorded ssh without asking the keeper or taking the lock
          DialerNoDispose,    \* gap: the dialer does not end the ssh it started when a stop arrives before hand-back
          PidOnly,            \* gap: Stop(mark) trusts the pid alone (no start time)
          SwallowStop,        \* gap: the backoff wait swallows a stop and dials again
          NoReconnect,        \* gap: Retries is always false
          AdoptUnpublishes    \* fix (not in the code): Adopt removes control.json

VARIABLES lock,                       \* "none" | a keeper | "D": the host's OS file lock
          kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh,   \* per keeper
          dKeeper, dSsh, dPub,        \* the stored entry's Keeper and Ssh marks, and who published control.json
          kind, gen, own, rec,        \* per pid: "none"|"ssh"|"foreign", generation, owning keeper, mark saved (ghost)
          occ, kills, faults, revoked, lastRun,
          dst, dFound, dok,           \* Disconnect
          gh                          \* ghost flags

vars == <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec,
          occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

NilM == <<0, 0>>
Holding == {"adopt", "start", "dial", "opened", "through", "watching", "unpub", "disposeDial", "disposeLive",
            "backoff", "wait"}
PastAdopt == Holding \ {"adopt"}
Faulty == {"retry"} \cup (IF FatalAllowed THEN {"fatal"} ELSE {})

TypeOK ==
    /\ lock \in Keepers \cup {"none", "D"}
    /\ kst \in [Keepers -> Holding \cup {"idle", "clean", "killed", "refused"}]
    /\ \A k \in Keepers : curm[k] \in (Pids \X (0..MaxOcc)) \cup {NilM}
    /\ res \in [Keepers -> {"none", "stopped", "retry", "fatal", "revoked"}]
    /\ kind \in [Pids -> {"none", "ssh", "foreign"}]
    /\ occ \in 0..MaxOcc /\ kills \in 0..MaxKills /\ faults \in 0..MaxFaults
    /\ dPub \in Keepers \cup {"none"}
    /\ dst \in {"idle", "ask", "wait", "settle", "rel", "direct", "done", "busy"}

\* ---- processes ----
SshUp(m) == m # NilM /\ kind[m[1]] = "ssh" /\ gen[m[1]] = m[2]
\* Alive(mark): pid and start time must both match (RecordedProcesses.Alive); PidOnly drops the start time.
Sig(m) == m # NilM /\ (IF PidOnly THEN kind[m[1]] # "none" ELSE SshUp(m))
EndProc(m) == [kind EXCEPT ![m[1]] = "none"]
\* The ghost flags a Stop(mark) sent by `actor` sets: a foreign process hit, a live keeper's ssh stopped, no lock held.
GhStop(m, actor) ==
    [gh EXCEPT !.foreign = gh.foreign \/ kind[m[1]] = "foreign",
               !.liveOwner = gh.liveOwner \/ (kind[m[1]] = "ssh" /\ own[m[1]] \in Keepers /\ own[m[1]] # actor /\ kst[own[m[1]]] \in Holding),
               !.noLock = gh.noLock \/ lock # actor]

Init ==
    /\ lock = "none"
    /\ kst = [k \in Keepers |-> "idle"] /\ curm = [k \in Keepers |-> NilM] /\ res = [k \in Keepers |-> "none"]
    /\ ever = [k \in Keepers |-> FALSE] /\ stopReq = [k \in Keepers |-> FALSE] /\ stopSeen = [k \in Keepers |-> FALSE]
    /\ revSeen = [k \in Keepers |-> FALSE] /\ mSsh = [k \in Keepers |-> NilM]
    /\ dKeeper = "none" /\ dSsh = NilM /\ dPub = "none"
    /\ kind = [p \in Pids |-> "none"] /\ gen = [p \in Pids |-> 0] /\ own = [p \in Pids |-> "-"] /\ rec = [p \in Pids |-> FALSE]
    /\ occ = 0 /\ kills = 0 /\ faults = 0 /\ revoked = FALSE /\ lastRun = "none"
    /\ dst = "idle" /\ dFound = "none" /\ dok = TRUE
    /\ gh = [foreign |-> FALSE, liveOwner |-> FALSE, noLock |-> FALSE, spawnStop |-> FALSE, spawnRev |-> FALSE, disposeForeign |-> FALSE]

Set(f, k, v) == [f EXCEPT ![k] = v]

\* Once's finally (_entry.Ssh = null, in memory), Run's decision (TunnelRules.Retries) and, on a clean way out, End() (Keeper = null,
\* Ssh = null, the last Save) and the release of the host lock when Run returns.
Dest(k, r) == IF r # "stopped" /\ ~NoReconnect /\ ever[k] /\ r = "retry" THEN "backoff" ELSE "clean"
Leave(k, r) ==
    /\ kst' = Set(kst, k, Dest(k, r)) /\ mSsh' = Set(mSsh, k, NilM)
    /\ lock' = IF Dest(k, r) = "clean" THEN "none" ELSE lock
    /\ dKeeper' = IF Dest(k, r) = "clean" THEN "none" ELSE dKeeper
    /\ dSsh' = IF Dest(k, r) = "clean" THEN NilM ELSE dSsh

\* ================= the keeper =================
\* ConnectRemoteHostService.cs:30-39: Hold; a second keeper gets HostBusy.
StartKeeper(k) ==
    /\ kst[k] = "idle" /\ (k = "B" => kst["A"] # "idle")    \* B never starts before A: the keepers are alike, this halves the states
    /\ IF lock = "none" THEN lock' = k /\ kst' = Set(kst, k, "adopt") ELSE lock' = lock /\ kst' = Set(kst, k, "refused")
    /\ UNCHANGED <<curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

\* TunnelKeeper.cs Adopt: under the lock, stop the ssh the entry names if its mark is still alive; forget it in memory.
Adopt(k) ==
    /\ kst[k] = "adopt"
    /\ LET e == dSsh IN
       /\ kind' = IF Sig(e) THEN EndProc(e) ELSE kind
       /\ gh' = IF Sig(e) THEN GhStop(e, k) ELSE gh
    /\ mSsh' = Set(mSsh, k, NilM) /\ lastRun' = k /\ kst' = Set(kst, k, "start")
    /\ dPub' = IF AdoptUnpublishes THEN "none" ELSE dPub
    /\ UNCHANGED <<lock, curm, res, ever, stopReq, stopSeen, revSeen, dKeeper, dSsh, gen, own, rec, occ, kills, faults, revoked, dst, dFound, dok>>

\* Run: Report(Connecting) first Save (entry gets Keeper = self).
SaveStart(k) ==
    /\ kst[k] = "start"
    /\ dKeeper' = k /\ dSsh' = mSsh[k] /\ kst' = Set(kst, k, "dial")
    /\ UNCHANGED <<lock, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

\* HostDialer.Dial: RemotePort (await) ... a stop surfaces here as an OperationCanceledException.
DialStop(k) ==
    /\ kst[k] = "dial" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ Leave(k, "stopped")
    /\ UNCHANGED <<curm, ever, stopReq, revSeen, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

DialFail(k) ==
    /\ kst[k] = "dial" /\ faults < MaxFaults
    /\ \E r \in Faulty : res' = Set(res, k, r) /\ Leave(k, r)
    /\ faults' = faults + 1
    /\ UNCHANGED <<curm, ever, stopReq, stopSeen, revSeen, dPub, kind, gen, own, rec, occ, kills, revoked, lastRun, dst, dFound, dok, gh>>

\* shell.Open: ssh starts. A stop that arrived during the RemotePort await but was not observed does not prevent this (no await between).
DialOpen(k) ==
    /\ kst[k] = "dial" /\ occ < MaxOcc
    /\ \E p \in Pids :
         /\ kind[p] = "none"
         /\ kind' = Set(kind, p, "ssh") /\ gen' = Set(gen, p, gen[p] + 1) /\ own' = Set(own, p, k) /\ rec' = Set(rec, p, FALSE)
         /\ curm' = Set(curm, k, <<p, gen[p] + 1>>)
    /\ occ' = occ + 1 /\ kst' = Set(kst, k, "opened")
    /\ gh' = [gh EXCEPT !.spawnStop = gh.spawnStop \/ stopSeen[k], !.spawnRev = gh.spawnRev \/ revSeen[k]]
    /\ UNCHANGED <<lock, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kills, faults, revoked, lastRun, dst, dFound, dok>>

\* started(process.Mark): recorded right after Open returns (HostDialer.cs:40, TunnelKeeper.Started). SIGKILL before this step
\* leaves an ssh nobody recorded.
Opened(k) ==
    /\ kst[k] = "opened"
    /\ LET m == curm[k] IN
       /\ mSsh' = Set(mSsh, k, m) /\ dKeeper' = k /\ dSsh' = m
       /\ rec' = IF SshUp(m) THEN Set(rec, m[1], TRUE) ELSE rec
    /\ kst' = Set(kst, k, "through")
    /\ UNCHANGED <<lock, curm, res, ever, stopReq, stopSeen, revSeen, dPub, kind, gen, own, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

\* HostDialer.Through: Ready / Pair / Check, all awaits.
TStop(k) ==
    /\ kst[k] = "through" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lock, curm, ever, stopReq, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

TDead(k) ==    \* Ready: tunnel.Process.Exited.IsCompleted
    /\ kst[k] = "through" /\ ~SshUp(curm[k])
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lock, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

TFail(k) ==    \* the host does not answer in time, a bad key, ...
    /\ kst[k] = "through" /\ SshUp(curm[k]) /\ faults < MaxFaults
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ faults' = faults + 1 /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lock, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, revoked, lastRun, dst, dFound, dok, gh>>

TRevoked(k) ==    \* link.Check -> SND device revoked
    /\ kst[k] = "through" /\ SshUp(curm[k]) /\ revoked
    /\ res' = Set(res, k, "revoked") /\ revSeen' = Set(revSeen, k, TRUE) /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lock, curm, ever, stopReq, stopSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

TOk(k) ==    \* dialed.Value is a live tunnel: Watch starts, publishes control.json
    /\ kst[k] = "through" /\ SshUp(curm[k]) /\ ~revoked
    /\ ever' = Set(ever, k, TRUE) /\ dPub' = k /\ kst' = Set(kst, k, "watching")
    /\ UNCHANGED <<lock, curm, res, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

\* HostDialer finally { if (!kept) await process.DisposeAsync() }: SIGTERM that child, wait, kill.
DisposeDial(k) ==
    /\ kst[k] = "disposeDial"
    /\ LET m == curm[k] IN
       /\ kind' = IF SshUp(m) /\ ~(DialerNoDispose /\ res[k] = "stopped") THEN EndProc(m) ELSE kind
       /\ gh' = IF SshUp(m) /\ own[m[1]] # k THEN [gh EXCEPT !.disposeForeign = TRUE] ELSE gh
    /\ Leave(k, res[k])
    /\ UNCHANGED <<curm, res, ever, stopReq, stopSeen, revSeen, dPub, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok>>

\* TunnelKeeper.Watch: probe loop (awaits).
WStop(k) ==
    /\ kst[k] = "watching" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ kst' = Set(kst, k, "unpub")
    /\ UNCHANGED <<lock, curm, ever, stopReq, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

WDead(k) ==    \* SshExitedWithin: the ssh exited
    /\ kst[k] = "watching" /\ ~SshUp(curm[k])
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ kst' = Set(kst, k, "unpub")
    /\ UNCHANGED <<lock, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

WRevoked(k) ==    \* Check returns DeviceRevoked: ends at once, no retry
    /\ kst[k] = "watching" /\ revoked
    /\ res' = Set(res, k, "revoked") /\ revSeen' = Set(revSeen, k, TRUE) /\ kst' = Set(kst, k, "unpub")
    /\ UNCHANGED <<lock, curm, ever, stopReq, stopSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

WProbeFail(k) ==    \* ProbeFailures in a row on a tunnel whose ssh still runs (a slept laptop)
    /\ kst[k] = "watching" /\ SshUp(curm[k]) /\ faults < MaxFaults
    /\ res' = Set(res, k, "retry") /\ faults' = faults + 1 /\ kst' = Set(kst, k, "unpub")
    /\ UNCHANGED <<lock, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, revoked, lastRun, dst, dFound, dok, gh>>

WProbeOk(k) ==
    /\ kst[k] = "watching" /\ SshUp(curm[k]) /\ ~revoked
    /\ UNCHANGED vars

\* Watch finally: Publish(host, null); then `await using` disposes the live ssh.
Unpub(k) ==
    /\ kst[k] = "unpub"
    /\ dPub' = "none" /\ kst' = Set(kst, k, "disposeLive")
    /\ UNCHANGED <<lock, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

DisposeLive(k) ==
    /\ kst[k] = "disposeLive"
    /\ LET m == curm[k] IN
       /\ kind' = IF SshUp(m) THEN EndProc(m) ELSE kind
       /\ gh' = IF SshUp(m) /\ own[m[1]] # k THEN [gh EXCEPT !.disposeForeign = TRUE] ELSE gh
    /\ Leave(k, res[k])
    /\ UNCHANGED <<curm, res, ever, stopReq, stopSeen, revSeen, dPub, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok>>

Retries(k) == ~NoReconnect /\ ever[k] /\ res[k] = "retry"    \* TunnelRules.Retries

\* Once's finally (_entry.Ssh = null, in memory only), then Run's decision.

\* Report(Reconnecting): Save (Ssh = null now reaches the disk), then the Tell await.
Backoff(k) ==
    /\ kst[k] = "backoff"
    /\ dKeeper' = k /\ dSsh' = mSsh[k] /\ kst' = Set(kst, k, "wait")
    /\ UNCHANGED <<lock, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

\* Task.Delay(Backoff, cancellationToken)
Wait(k) ==
    /\ kst[k] = "wait"
    /\ \/ /\ ~stopReq[k] /\ kst' = Set(kst, k, "dial") /\ UNCHANGED <<res, stopSeen, lock, dKeeper, dSsh, mSsh>>
       \/ /\ stopReq[k] /\ stopSeen' = Set(stopSeen, k, TRUE)
          /\ IF SwallowStop THEN kst' = Set(kst, k, "dial") /\ UNCHANGED <<res, lock, dKeeper, dSsh, mSsh>>
             ELSE res' = Set(res, k, "stopped") /\ Leave(k, "stopped")
    /\ UNCHANGED <<curm, ever, stopReq, revSeen, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

\* End(): Keeper = null, Ssh = null, last Save (CancellationToken.None).

\* Run returns, `using var hold` is disposed.

KeeperNext ==
    \E k \in Keepers :
        \/ StartKeeper(k) \/ Adopt(k) \/ SaveStart(k) \/ DialStop(k) \/ DialFail(k) \/ DialOpen(k) \/ Opened(k)
        \/ TStop(k) \/ TDead(k) \/ TFail(k) \/ TRevoked(k) \/ TOk(k) \/ DisposeDial(k)
        \/ WStop(k) \/ WDead(k) \/ WRevoked(k) \/ WProbeFail(k) \/ WProbeOk(k) \/ Unpub(k) \/ DisposeLive(k)
        \/ Backoff(k) \/ Wait(k)

\* ================= the environment =================
EnvKillSsh(p) ==    \* network drop, sleep, the user kills it
    /\ kind[p] = "ssh" /\ faults < MaxFaults
    /\ kind' = Set(kind, p, "none") /\ faults' = faults + 1
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, gen, own, rec, occ, kills, revoked, lastRun, dst, dFound, dok, gh>>

PidReuse(p) ==    \* a foreign process gets the pid of a gone one
    /\ ReuseAllowed /\ kind[p] = "none" /\ occ < MaxOcc
    /\ kind' = Set(kind, p, "foreign") /\ gen' = Set(gen, p, gen[p] + 1) /\ own' = Set(own, p, "-") /\ occ' = occ + 1
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, rec, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

ForeignExit(p) ==
    /\ kind[p] = "foreign"
    /\ kind' = Set(kind, p, "none")
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

Revoke ==
    /\ RevokeAllowed /\ ~revoked /\ revoked' = TRUE
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, lastRun, dst, dFound, dok, gh>>

StopReq(k) ==    \* Ctrl-C, SIGTERM, stdin closed: the token is cancelled; the keeper sees it at its next await
    /\ StopsAllowed /\ kst[k] \in Holding /\ ~stopReq[k]
    /\ stopReq' = Set(stopReq, k, TRUE)
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dst, dFound, dok, gh>>

Sigkill(k) ==    \* the OS drops the lock, nothing else runs
    /\ KillsAllowed /\ kills < MaxKills /\ kst[k] \in Holding
    /\ kst' = Set(kst, k, "killed") /\ kills' = kills + 1 /\ lock' = IF lock = k THEN "none" ELSE lock
    /\ UNCHANGED <<curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, faults, revoked, lastRun, dst, dFound, dok, gh>>

EnvNext ==
    \/ \E p \in Pids : EnvKillSsh(p) \/ PidReuse(p) \/ ForeignExit(p)
    \/ Revoke
    \/ \E k \in Keepers : StopReq(k) \/ Sigkill(k)

\* ================= Disconnect (another process) =================
\* DisconnectRemoteHostService.Handle: reads the entry once.
DStart ==
    /\ DiscAllowed /\ dst = "idle"
    /\ dFound' = dKeeper /\ dst' = IF DiscDirect THEN "direct" ELSE "ask"
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dok, gh>>

\* `found.Value.Keeper is { } keeper && Alive(keeper) && Stop(keeper)`: SIGTERM to the keeper, which cancels its token.
DAsk ==
    /\ dst = "ask"
    /\ stopReq' = IF dFound # "none" /\ kst[dFound] \in Holding THEN Set(stopReq, dFound, TRUE) ELSE stopReq
    /\ dst' = "wait"
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dFound, dok, gh>>

\* Hold(): polls the lock; gives up with HostBusy after KeeperWait.
DWait ==
    /\ dst = "wait"
    /\ \/ lock = "none" /\ lock' = "D" /\ dst' = "settle"
       \/ lock # "none" /\ lock' = lock /\ dst' = "busy"
    /\ UNCHANGED <<kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dFound, dok, gh>>

\* Settle, under the lock: stop the ssh the entry still names (by mark), unpublish, write the entry.
DSettle ==
    /\ dst = "settle"
    /\ kind' = IF Sig(dSsh) THEN EndProc(dSsh) ELSE kind
    /\ gh' = IF Sig(dSsh) THEN GhStop(dSsh, "D") ELSE gh
    /\ dPub' = "none" /\ dSsh' = NilM /\ dKeeper' = "none"
    /\ dok' = \A k \in Keepers : kst[k] \notin Holding
    /\ dst' = "rel"
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, gen, own, rec, occ, kills, faults, revoked, lastRun, dFound>>

DRel ==
    /\ dst = "rel"
    /\ lock' = "none" /\ dst' = "done"
    /\ UNCHANGED <<kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, revoked, lastRun, dFound, dok, gh>>

\* Gap: no ask, no lock: stop the recorded ssh and write the entry.
DDirect ==
    /\ dst = "direct"
    /\ kind' = IF Sig(dSsh) THEN EndProc(dSsh) ELSE kind
    /\ gh' = IF Sig(dSsh) THEN GhStop(dSsh, "D") ELSE gh
    /\ dPub' = "none" /\ dSsh' = NilM /\ dKeeper' = "none"
    /\ dok' = \A k \in Keepers : kst[k] \notin Holding
    /\ dst' = "done"
    /\ UNCHANGED <<lock, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, gen, own, rec, occ, kills, faults, revoked, lastRun, dFound>>

DNext == DStart \/ DAsk \/ DWait \/ DSettle \/ DRel \/ DDirect

Done ==    \* nothing left to do (a terminal state is not a deadlock)
    /\ \A k \in Keepers : kst[k] \in {"idle", "refused", "clean", "killed"}
    /\ dst \in {"idle", "done", "busy"}
    /\ UNCHANGED vars

Next == KeeperNext \/ EnvNext \/ DNext \/ Done

\* Fairness: the keeper and D take a step that stays possible. The environment (kills, stops, drops) is never forced.
Spec == Init /\ [][Next]_vars /\ WF_vars(KeeperNext) /\ WF_vars(DNext) /\ WF_vars(\E p \in Pids : ForeignExit(p))

\* ================= properties =================
Orphan(p) == kind[p] = "ssh" /\ own[p] \in Keepers /\ kst[own[p]] = "killed"
Clean(k) == kst[k] = "clean"

NoSshAfterCleanExit == \A k \in Keepers : Clean(k) => \A p \in Pids : ~(kind[p] = "ssh" /\ own[p] = k)

OneOwner ==
    /\ \A k \in Keepers : kst[k] \in Holding => lock = k
    /\ Cardinality({k \in Keepers : kst[k] \in Holding}) <= 1
    /\ ~gh.noLock /\ ~gh.liveOwner /\ ~gh.disposeForeign

NoSpawnAfterStop == ~gh.spawnStop
NoSpawnAfterRevoked == ~gh.spawnRev
NeverKillsForeignPid == ~gh.foreign

\* A saved mark of an orphan is still the entry's mark until a lock holder stops it.
OrphanIsRecordedOrBounded == \A p \in Pids : (Orphan(p) /\ rec[p]) => dSsh = <<p, gen[p]>>
\* Every lock holder past Adopt (and D past its settle) leaves no orphan whose mark was saved.
RecordedOrphanDiesAtTakeover ==
    (\E k \in Keepers : kst[k] \in PastAdopt \/ dst = "rel") => \A p \in Pids : ~(Orphan(p) /\ rec[p])
\* The same without "mark was saved": false for the window between Open and Started (gaps/UnrecordedWindow.cfg).
NoOrphanAfterTakeover ==
    (\E k \in Keepers : kst[k] \in PastAdopt \/ dst = "rel") => \A p \in Pids : ~Orphan(p)

DisconnectedStaysDisconnected == dst = "done" => dok

\* control.json: published only by a keeper that is watching (or about to unpublish), or one that was killed (stale).
EntryNeverLiesConnected ==
    /\ dPub # "none" => kst[dPub] \in {"watching", "unpub", "killed"}
    /\ (dPub # "none" /\ kst[dPub] # "killed") => lock = dPub
\* Stronger: once the last keeper to run ended cleanly and nobody holds the lock, no control.json is left. Fails after a SIGKILL
\* of a publisher followed by a keeper that ends before it connects (gaps/StalePublish.cfg).
CleanEndLeavesNoPublish ==
    (lastRun # "none" /\ kst[lastRun] = "clean" /\ lock = "none" /\ \A k \in Keepers : kst[k] \notin Holding) => dPub = "none"

\* ---- liveness ----
Up == \E k \in Keepers : kst[k] = "watching" /\ SshUp(curm[k])
Reconnecting == \E k \in Keepers : ever[k] /\ (kst[k] \in {"backoff", "wait", "dial", "opened", "through"}
                                              \/ (kst[k] \in {"watching", "unpub", "disposeLive"} /\ ~SshUp(curm[k])))
DroppedReconnects == Reconnecting ~> Up
StopTerminates == \A k \in Keepers : stopReq[k] ~> kst[k] \in {"clean", "killed"}
DisconnectTerminates == dst # "idle" ~> dst \in {"done", "busy"}
================================================================================
