------------------------------ MODULE RemoteTunnel ------------------------------
(* The tunnel keeper of 'sindri remote connect <ssh host>' for ONE host. See README.md.
   Actors: Keepers (the loop, one per 'connect' process), ssh children (pid slots), a stop request (Ctrl-C, SIGTERM, stdin
   closed) seen only at an await point, 'remote disconnect' D (another process), SIGKILL of a keeper, pid reuse by a foreign
   process, a device credential the host stops accepting (revoke), pairing, and the install id read before any secret is sent.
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
          ForgetMode,         \* "keep" (the code: Forget never deletes keeper.lock), "lockLast" (gap: the lock file is unlinked last) or "recursive" (gap: the folder is deleted recursively, lock file first)
          MaxIno, ForgetAllowed, AskedChoices,
          AdoptUnpublishes,   \* the code (since the stale-record fix): Adopt removes control.json; FALSE = gaps/StalePublish.cfg
          SkipIdCheck,        \* gap: Ready and the probe round do not compare the install id before sending a secret
          LoopPairs,          \* gap: the reconnect loop pairs over a lost credential
          InitCreds,          \* the stored credential at the start: a subset of {"none", "valid"}
          OtherAllowed        \* the far end of the tunnel may become another program (env flag)

VARIABLES lk,                         \* per lock-file inode: "none" | the keeper or "D" holding the OS lock on it
          path, ino,                  \* the inode at the lock file's path (0 = no file) and the last inode made
          op, dop, dForget,           \* the inode each keeper (and D) opened; D is forgetting the host
          kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh,   \* per keeper
          dKeeper, dSsh, dPub,        \* the stored entry's Keeper and Ssh marks, and who published control.json
          kind, gen, own, rec,        \* per pid: "none"|"ssh"|"foreign", generation, owning keeper, mark saved (ghost)
          occ, kills, faults, lastRun,
          cred,                       \* the stored device credential: "none" | "valid" | "dead" (the host refuses it)
          asked, idRead, other,       \* asked: a person asked for this connect; idRead: this dial's Ready saw the expected id; other: the far end is another program
          dst, dFound, dok,           \* Disconnect
          gh                          \* ghost flags

vars == <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

NilM == <<0, 0>>
Holding == {"adopt", "start", "dial", "opened", "through", "check", "pair", "watching", "unpub", "disposeDial", "disposeLive",
            "backoff", "wait"}
PastAdopt == Holding \ {"adopt"}
Faulty == {"retry"} \cup (IF FatalAllowed THEN {"fatal"} ELSE {})

TypeOK ==
    /\ cred \in {"none", "valid", "dead"} /\ asked \in [Keepers -> BOOLEAN] /\ idRead \in [Keepers -> BOOLEAN] /\ other \in BOOLEAN
    /\ lk \in [1..MaxIno -> Keepers \cup {"none", "D"}] /\ path \in 0..MaxIno
    /\ kst \in [Keepers -> Holding \cup {"idle", "opening", "clean", "killed", "refused"}]
    /\ \A k \in Keepers : curm[k] \in (Pids \X (0..MaxOcc)) \cup {NilM}
    /\ res \in [Keepers -> {"none", "stopped", "retry", "fatal", "cred"}]
    /\ kind \in [Pids -> {"none", "ssh", "foreign"}]
    /\ occ \in 0..MaxOcc /\ kills \in 0..MaxKills /\ faults \in 0..MaxFaults
    /\ dPub \in Keepers \cup {"none"}
    /\ dst \in {"idle", "ask", "wait", "settle", "frest", "rel", "direct", "done", "busy"}

\* ---- processes ----
SshUp(m) == m # NilM /\ kind[m[1]] = "ssh" /\ gen[m[1]] = m[2]
\* Alive(mark): pid and start time must both match (RecordedProcesses.Alive); PidOnly drops the start time.
Sig(m) == m # NilM /\ (IF PidOnly THEN kind[m[1]] # "none" ELSE SshUp(m))
EndProc(m) == [kind EXCEPT ![m[1]] = "none"]
\* The ghost flags a Stop(mark) sent by `actor` sets: a foreign process hit, a live keeper's ssh stopped, no lock held.
GhStop(m, actor) ==
    [gh EXCEPT !.foreign = gh.foreign \/ kind[m[1]] = "foreign",
               !.liveOwner = gh.liveOwner \/ (kind[m[1]] = "ssh" /\ own[m[1]] \in Keepers /\ own[m[1]] # actor /\ kst[own[m[1]]] \in Holding),
               !.noLock = gh.noLock \/ lk[IF actor = "D" THEN dop ELSE op[actor]] # actor,
               !.forgetTook = gh.forgetTook]

Init ==
    /\ lk = [i \in 1..MaxIno |-> "none"] /\ path = 1 /\ ino = 1 /\ op = [k \in Keepers |-> 0] /\ dop = 0 /\ dForget = FALSE
    /\ kst = [k \in Keepers |-> "idle"] /\ curm = [k \in Keepers |-> NilM] /\ res = [k \in Keepers |-> "none"]
    /\ ever = [k \in Keepers |-> FALSE] /\ stopReq = [k \in Keepers |-> FALSE] /\ stopSeen = [k \in Keepers |-> FALSE]
    /\ revSeen = [k \in Keepers |-> FALSE] /\ mSsh = [k \in Keepers |-> NilM]
    /\ dKeeper = "none" /\ dSsh = NilM /\ dPub = "none"
    /\ kind = [p \in Pids |-> "none"] /\ gen = [p \in Pids |-> 0] /\ own = [p \in Pids |-> "-"] /\ rec = [p \in Pids |-> FALSE]
    /\ occ = 0 /\ kills = 0 /\ faults = 0 /\ cred \in InitCreds /\ lastRun = "none"
    /\ asked \in [Keepers -> AskedChoices] /\ idRead = [k \in Keepers |-> TRUE] /\ other = FALSE
    /\ dst = "idle" /\ dFound = "none" /\ dok = TRUE
    /\ gh = [foreign |-> FALSE, liveOwner |-> FALSE, noLock |-> FALSE, spawnStop |-> FALSE, spawnRev |-> FALSE, disposeForeign |-> FALSE, loopPair |-> FALSE, revPair |-> FALSE, secret |-> FALSE, forgetTook |-> FALSE]

Set(f, k, v) == [f EXCEPT ![k] = v]

\* Once's finally (_entry.Ssh = null, in memory), Run's decision (TunnelRules.Retries) and, on a clean way out, End() (Keeper = null,
\* Ssh = null, the last Save) and the release of the host lock when Run returns.
Dest(k, r) == IF r # "stopped" /\ ~NoReconnect /\ ever[k] /\ r = "retry" THEN "backoff" ELSE "clean"
Leave(k, r) ==
    /\ kst' = Set(kst, k, Dest(k, r)) /\ mSsh' = Set(mSsh, k, NilM)
    /\ lk' = IF Dest(k, r) = "clean" THEN [lk EXCEPT ![op[k]] = "none"] ELSE lk
    /\ dKeeper' = IF Dest(k, r) = "clean" THEN "none" ELSE dKeeper
    /\ dSsh' = IF Dest(k, r) = "clean" THEN NilM ELSE dSsh

\* ConnectRemoteHostService.cs:30-39: Hold = OpenOrCreate keeper.lock, then the exclusive lock on what was opened (two OS calls: .NET on Unix
\* opens, then flock). A second keeper gets HostBusy. The lock is on the inode, not the path.
StartKeeper(k) ==
    /\ kst[k] = "idle" /\ (k = "B" => kst["A"] # "idle")    \* B never starts before A: the keepers are alike, this halves the states
    /\ kst' = Set(kst, k, "opening")
    /\ IF path # 0 THEN op' = Set(op, k, path) /\ UNCHANGED <<path, ino>>
       ELSE ino < MaxIno /\ ino' = ino + 1 /\ path' = ino + 1 /\ op' = Set(op, k, ino + 1)
    /\ UNCHANGED <<lk, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
LockTry(k) ==
    /\ kst[k] = "opening"
    /\ IF lk[op[k]] = "none" THEN lk' = [lk EXCEPT ![op[k]] = k] /\ kst' = Set(kst, k, "adopt")
       ELSE lk' = lk /\ kst' = Set(kst, k, "refused")

    /\ UNCHANGED <<path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

\* TunnelKeeper.cs Adopt: under the lock, stop the ssh the entry names if its mark is still alive; forget it in memory.
Adopt(k) ==
    /\ kst[k] = "adopt"
    /\ LET e == dSsh IN
       /\ kind' = IF Sig(e) THEN EndProc(e) ELSE kind
       /\ gh' = IF Sig(e) THEN GhStop(e, k) ELSE gh
    /\ mSsh' = Set(mSsh, k, NilM) /\ lastRun' = k /\ kst' = Set(kst, k, "start")
    /\ dPub' = IF AdoptUnpublishes THEN "none" ELSE dPub


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, dKeeper, dSsh, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, dst, dFound, dok>>

\* Run: Report(Connecting) first Save (entry gets Keeper = self).
SaveStart(k) ==
    /\ kst[k] = "start"
    /\ dKeeper' = k /\ dSsh' = mSsh[k] /\ kst' = Set(kst, k, "dial")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

\* HostDialer.Dial: RemotePort (await) ... a stop surfaces here as an OperationCanceledException.
DialStop(k) ==
    /\ kst[k] = "dial" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ Leave(k, "stopped")


    /\ UNCHANGED <<path, op, ino, dop, dForget, curm, ever, stopReq, revSeen, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

DialFail(k) ==
    /\ kst[k] = "dial" /\ faults < MaxFaults
    /\ \E r \in Faulty : res' = Set(res, k, r) /\ Leave(k, r)
    /\ faults' = faults + 1


    /\ UNCHANGED <<path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, dPub, kind, gen, own, rec, occ, kills, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

\* shell.Open: ssh starts. A stop that arrived during the RemotePort await but was not observed does not prevent this (no await between).
DialOpen(k) ==
    /\ kst[k] = "dial" /\ occ < MaxOcc
    /\ \E p \in Pids :
         /\ kind[p] = "none"
         /\ kind' = Set(kind, p, "ssh") /\ gen' = Set(gen, p, gen[p] + 1) /\ own' = Set(own, p, k) /\ rec' = Set(rec, p, FALSE)
         /\ curm' = Set(curm, k, <<p, gen[p] + 1>>)
    /\ occ' = occ + 1 /\ kst' = Set(kst, k, "opened")
    /\ gh' = [gh EXCEPT !.spawnStop = gh.spawnStop \/ stopSeen[k], !.spawnRev = gh.spawnRev \/ revSeen[k]]


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>

\* started(process.Mark): recorded right after Open returns (HostDialer.cs:40, TunnelKeeper.Started). SIGKILL before this step
\* leaves an ssh nobody recorded.
Opened(k) ==
    /\ kst[k] = "opened"
    /\ LET m == curm[k] IN
       /\ mSsh' = Set(mSsh, k, m) /\ dKeeper' = k /\ dSsh' = m
       /\ rec' = IF SshUp(m) THEN Set(rec, m[1], TRUE) ELSE rec
    /\ kst' = Set(kst, k, "through")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, dPub, kind, gen, own, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

TStop(k) ==
    /\ kst[k] = "through" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ kst' = Set(kst, k, "disposeDial")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

TDead(k) ==    \* Ready: tunnel.Process.Exited.IsCompleted
    /\ kst[k] = "through" /\ ~SshUp(curm[k])
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ kst' = Set(kst, k, "disposeDial")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

TFail(k) ==    \* the host does not answer in time, a bad key, ...
    /\ kst[k] = "through" /\ SshUp(curm[k]) /\ faults < MaxFaults
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ faults' = faults + 1 /\ kst' = Set(kst, k, "disposeDial")



    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

\* Ready: the far end's install id must be the one ssh just read (HostDialer.Ready); a mismatch is HostChanged, which never retries.
TReady(k) ==
    /\ kst[k] = "through" /\ SshUp(curm[k])
    /\ idRead' = Set(idRead, k, ~other)
    /\ IF other /\ ~SkipIdCheck THEN res' = Set(res, k, "fatal") /\ kst' = Set(kst, k, "disposeDial")
       ELSE kst' = Set(kst, k, "check") /\ res' = res


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, other, lastRun, dst, dFound, dok, gh>>

\* Through: the stored credential is sent (Check). Lost or refused: pair only when a person asked and this keeper never connected.
MayPair(k) == asked[k] /\ (LoopPairs \/ ~ever[k])
CStop(k) ==
    /\ kst[k] = "check" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
CDead(k) ==
    /\ kst[k] = "check" /\ ~SshUp(curm[k])
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
CFail(k) ==
    /\ kst[k] = "check" /\ SshUp(curm[k]) /\ faults < MaxFaults
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ faults' = faults + 1 /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
COk(k) ==    \* the credential is valid: Watch starts and publishes control.json
    /\ kst[k] = "check" /\ SshUp(curm[k]) /\ cred = "valid"
    /\ ever' = Set(ever, k, TRUE) /\ dPub' = k /\ kst' = Set(kst, k, "watching")
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ ~idRead[k]]
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>
CNeedPair(k) ==
    /\ kst[k] = "check" /\ SshUp(curm[k]) /\ cred # "valid" /\ MayPair(k)
    /\ kst' = Set(kst, k, "pair")
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ ~idRead[k]]
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>
CRevoked(k) ==    \* lost or refused credential and no permission to pair: ends, needs the person
    /\ kst[k] = "check" /\ SshUp(curm[k]) /\ cred # "valid" /\ ~MayPair(k)
    /\ res' = Set(res, k, "cred") /\ revSeen' = Set(revSeen, k, TRUE) /\ kst' = Set(kst, k, "disposeDial")
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ ~idRead[k]]


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>

\* HostDialer.Pair: the code is minted over ssh and sent through the tunnel; awaits.
PStop(k) ==
    /\ kst[k] = "pair" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
PDead(k) ==
    /\ kst[k] = "pair" /\ ~SshUp(curm[k])
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
PFail(k) ==
    /\ kst[k] = "pair" /\ SshUp(curm[k]) /\ faults < MaxFaults
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ faults' = faults + 1 /\ kst' = Set(kst, k, "disposeDial")
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
POk(k) ==
    /\ kst[k] = "pair" /\ SshUp(curm[k])
    /\ cred' = "valid" /\ ever' = Set(ever, k, TRUE) /\ dPub' = k /\ kst' = Set(kst, k, "watching")
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ ~idRead[k],
                        !.loopPair = gh.loopPair \/ ever[k] \/ ~asked[k],
                        !.revPair = gh.revPair \/ revSeen[k]]



    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, kind, gen, own, rec, occ, kills, faults, asked, idRead, other, lastRun, dst, dFound, dok>>

\* HostDialer finally { if (!kept) await process.DisposeAsync() }: SIGTERM that child, wait, kill.
DisposeDial(k) ==
    /\ kst[k] = "disposeDial"
    /\ LET m == curm[k] IN
       /\ kind' = IF SshUp(m) /\ ~(DialerNoDispose /\ res[k] = "stopped") THEN EndProc(m) ELSE kind
       /\ gh' = IF SshUp(m) /\ own[m[1]] # k THEN [gh EXCEPT !.disposeForeign = TRUE] ELSE gh
    /\ Leave(k, res[k])


    /\ UNCHANGED <<path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, dPub, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>

\* TunnelKeeper.Watch: probe loop (awaits).
WStop(k) ==
    /\ kst[k] = "watching" /\ stopReq[k]
    /\ stopSeen' = Set(stopSeen, k, TRUE) /\ res' = Set(res, k, "stopped") /\ kst' = Set(kst, k, "unpub")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

WDead(k) ==    \* SshExitedWithin: the ssh exited
    /\ kst[k] = "watching" /\ ~SshUp(curm[k])
    /\ \E r \in Faulty : res' = Set(res, k, r)
    /\ kst' = Set(kst, k, "unpub")




    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

\* Each probe round reads the install id first (TunnelKeeper.Watch); another program there is HostChanged and ends the keeper.
WMismatch(k) ==
    /\ kst[k] = "watching" /\ SshUp(curm[k]) /\ other /\ ~SkipIdCheck
    /\ res' = Set(res, k, "fatal") /\ kst' = Set(kst, k, "unpub")
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
WRevoked(k) ==    \* Check returns DeviceRevoked: ends at once, no retry, no pairing
    /\ kst[k] = "watching" /\ SshUp(curm[k]) /\ (~other \/ SkipIdCheck) /\ cred # "valid"
    /\ res' = Set(res, k, "cred") /\ revSeen' = Set(revSeen, k, TRUE) /\ kst' = Set(kst, k, "unpub")
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ other]
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>
WProbeFail(k) ==    \* ProbeFailures in a row on a tunnel whose ssh still runs (a slept laptop)
    /\ kst[k] = "watching" /\ SshUp(curm[k]) /\ faults < MaxFaults /\ (~other \/ SkipIdCheck)
    /\ res' = Set(res, k, "retry") /\ faults' = faults + 1 /\ kst' = Set(kst, k, "unpub")
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ other]
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, cred, asked, idRead, other, lastRun, dst, dFound, dok>>
WProbeOk(k) ==
    /\ kst[k] = "watching" /\ SshUp(curm[k]) /\ cred = "valid" /\ (~other \/ SkipIdCheck)
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ other]



    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>

\* Watch finally: Publish(host, null); then `await using` disposes the live ssh.
Unpub(k) ==
    /\ kst[k] = "unpub"
    /\ dPub' = "none" /\ kst' = Set(kst, k, "disposeLive")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

DisposeLive(k) ==
    /\ kst[k] = "disposeLive"
    /\ LET m == curm[k] IN
       /\ kind' = IF SshUp(m) THEN EndProc(m) ELSE kind
       /\ gh' = IF SshUp(m) /\ own[m[1]] # k THEN [gh EXCEPT !.disposeForeign = TRUE] ELSE gh
    /\ Leave(k, res[k])


    /\ UNCHANGED <<path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, dPub, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok>>

Retries(k) == ~NoReconnect /\ ever[k] /\ res[k] = "retry"    \* TunnelRules.Retries

\* Once's finally (_entry.Ssh = null, in memory only), then Run's decision.

\* Report(Reconnecting): Save (Ssh = null now reaches the disk), then the Tell await.
Backoff(k) ==
    /\ kst[k] = "backoff"
    /\ dKeeper' = k /\ dSsh' = mSsh[k] /\ kst' = Set(kst, k, "wait")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

\* Task.Delay(Backoff, cancellationToken)
Wait(k) ==
    /\ kst[k] = "wait"
    /\ \/ /\ ~stopReq[k] /\ kst' = Set(kst, k, "dial") /\ UNCHANGED <<res, stopSeen, lk, dKeeper, dSsh, mSsh>>
       \/ /\ stopReq[k] /\ stopSeen' = Set(stopSeen, k, TRUE)
          /\ IF SwallowStop THEN kst' = Set(kst, k, "dial") /\ UNCHANGED <<res, lk, dKeeper, dSsh, mSsh>>
             ELSE res' = Set(res, k, "stopped") /\ Leave(k, "stopped")
    /\ UNCHANGED <<curm, ever, stopReq, revSeen, dPub, kind, gen, own, rec, occ, kills, faults, lastRun, cred, asked, idRead, other, path, op, ino, dop, dForget, dst, dFound, dok, gh>>

\* End(): Keeper = null, Ssh = null, last Save (CancellationToken.None).

\* Run returns, `using var hold` is disposed.

KeeperNext ==
    \E k \in Keepers :
        \/ StartKeeper(k) \/ LockTry(k) \/ Adopt(k) \/ SaveStart(k) \/ DialStop(k) \/ DialFail(k) \/ DialOpen(k) \/ Opened(k)
        \/ TStop(k) \/ TDead(k) \/ TFail(k) \/ TReady(k) \/ DisposeDial(k)
        \/ CStop(k) \/ CDead(k) \/ CFail(k) \/ COk(k) \/ CNeedPair(k) \/ CRevoked(k)
        \/ PStop(k) \/ PDead(k) \/ PFail(k) \/ POk(k)
        \/ WStop(k) \/ WDead(k) \/ WMismatch(k) \/ WRevoked(k) \/ WProbeFail(k) \/ WProbeOk(k) \/ Unpub(k) \/ DisposeLive(k)
        \/ Backoff(k) \/ Wait(k)

\* ================= the environment =================
EnvKillSsh(p) ==    \* network drop, sleep, the user kills it
    /\ kind[p] = "ssh" /\ faults < MaxFaults
    /\ kind' = Set(kind, p, "none") /\ faults' = faults + 1


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, gen, own, rec, occ, kills, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

PidReuse(p) ==    \* a foreign process gets the pid of a gone one
    /\ ReuseAllowed /\ kind[p] = "none" /\ occ < MaxOcc
    /\ kind' = Set(kind, p, "foreign") /\ gen' = Set(gen, p, gen[p] + 1) /\ own' = Set(own, p, "-") /\ occ' = occ + 1


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, rec, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

ForeignExit(p) ==
    /\ kind[p] = "foreign"
    /\ kind' = Set(kind, p, "none")


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

Revoke ==    \* the host stops accepting the stored credential
    /\ RevokeAllowed /\ cred = "valid" /\ cred' = "dead"
    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, asked, idRead, other, lastRun, dst, dFound, dok, gh>>
OtherFlip ==    \* the far end of the tunnel becomes another program, or goes back
    /\ OtherAllowed /\ faults < MaxFaults /\ other' = ~other /\ faults' = faults + 1


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, cred, asked, idRead, lastRun, dst, dFound, dok, gh>>

StopReq(k) ==    \* Ctrl-C, SIGTERM, stdin closed: the token is cancelled; the keeper sees it at its next await
    /\ StopsAllowed /\ kst[k] \in Holding /\ ~stopReq[k]
    /\ stopReq' = Set(stopReq, k, TRUE)


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

Sigkill(k) ==    \* the OS drops the lock, nothing else runs
    /\ KillsAllowed /\ kills < MaxKills /\ kst[k] \in Holding
    /\ kst' = Set(kst, k, "killed") /\ kills' = kills + 1 /\ lk' = [lk EXCEPT ![op[k]] = "none"]

    /\ UNCHANGED <<path, op, ino, dop, dForget, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, faults, cred, asked, idRead, other, lastRun, dst, dFound, dok, gh>>

EnvNext ==
    \/ \E p \in Pids : EnvKillSsh(p) \/ PidReuse(p) \/ ForeignExit(p)
    \/ Revoke \/ OtherFlip
    \/ \E k \in Keepers : StopReq(k) \/ Sigkill(k)

DStart ==
    /\ DiscAllowed /\ dst = "idle"
    /\ dFound' = dKeeper /\ dst' = IF DiscDirect THEN "direct" ELSE "ask"
    /\ dForget' \in (IF ForgetAllowed THEN BOOLEAN ELSE {FALSE})

    /\ UNCHANGED <<lk, path, op, ino, dop, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dok, gh>>

\* `found.Value.Keeper is { } keeper && Alive(keeper) && Stop(keeper)`: SIGTERM to the keeper, which cancels its token.
DAsk ==
    /\ dst = "ask"
    /\ stopReq' = IF dFound # "none" /\ kst[dFound] \in Holding THEN Set(stopReq, dFound, TRUE) ELSE stopReq
    /\ dst' = "wait"


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dFound, dok, gh>>

\* Hold(): OpenOrCreate and lock (one step here: D is the one who forgets, so the open/lock race matters for the keepers only); gives up with HostBusy.
DWait ==
    /\ dst = "wait"
    /\ dop' = (IF path # 0 THEN path ELSE ino + 1)
    /\ path' = dop'
    /\ ino' = (IF path # 0 THEN ino ELSE ino + 1)
    /\ dop' <= MaxIno
    /\ IF lk[dop'] = "none" THEN lk' = [lk EXCEPT ![dop'] = "D"] /\ dst' = "settle"
       ELSE lk' = lk /\ dst' = "busy"
    /\ UNCHANGED <<kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, op, dForget, dFound, dok, gh>>

\* Settle, under the lock: stop the ssh the entry still names (by mark), unpublish, write the entry. With --forget the files are deleted instead:
\* FileRemoteHostStore.Forget removes every file but keeper.lock and leaves the folder (ForgetMode "keep").
DSettle ==
    /\ dst = "settle"
    /\ kind' = IF Sig(dSsh) THEN EndProc(dSsh) ELSE kind
    /\ dPub' = "none" /\ dSsh' = NilM /\ dKeeper' = "none"
    /\ cred' = IF dForget THEN "none" ELSE cred
    /\ dok' = \A k \in Keepers : kst[k] \notin Holding
    /\ gh' = LET g0 == IF Sig(dSsh) THEN GhStop(dSsh, "D") ELSE gh
             IN [g0 EXCEPT !.forgetTook = g0.forgetTook \/ (dForget /\ \E k \in Keepers : kst[k] \in Holding /\ dKeeper = k)]
    /\ IF dForget /\ ForgetMode # "keep" THEN path' = 0 /\ dst' = (IF ForgetMode = "recursive" THEN "frest" ELSE "rel") ELSE path' = path /\ dst' = "rel"
    /\ UNCHANGED <<lk, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, gen, own, rec, occ, kills, faults, asked, idRead, other, lastRun, dFound>>
\* gap "recursive": the rest of the folder goes after the lock file: a keeper that started in between has its entry and credential deleted.
DForgetRest ==
    /\ dst = "frest"
    /\ gh' = [gh EXCEPT !.forgetTook = gh.forgetTook \/ \E k \in Keepers : kst[k] \in Holding /\ dKeeper = k]
    /\ dKeeper' = "none" /\ dSsh' = NilM /\ dPub' = "none" /\ cred' = "none" /\ dst' = "rel"

    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, kind, gen, own, rec, occ, kills, faults, asked, idRead, other, lastRun, dFound, dok>>

DRel ==
    /\ dst = "rel"
    /\ lk' = [lk EXCEPT ![dop] = "none"] /\ dst' = "done"

    /\ UNCHANGED <<path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, dKeeper, dSsh, dPub, kind, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dFound, dok, gh>>

\* Gap: no ask, no lock: stop the recorded ssh and write the entry.
DDirect ==
    /\ dst = "direct"
    /\ kind' = IF Sig(dSsh) THEN EndProc(dSsh) ELSE kind
    /\ gh' = IF Sig(dSsh) THEN GhStop(dSsh, "D") ELSE gh
    /\ dPub' = "none" /\ dSsh' = NilM /\ dKeeper' = "none"
    /\ dok' = \A k \in Keepers : kst[k] \notin Holding
    /\ dst' = "done"


    /\ UNCHANGED <<lk, path, op, ino, dop, dForget, kst, curm, res, ever, stopReq, stopSeen, revSeen, mSsh, gen, own, rec, occ, kills, faults, cred, asked, idRead, other, lastRun, dFound>>

DNext == DStart \/ DAsk \/ DWait \/ DSettle \/ DForgetRest \/ DRel \/ DDirect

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
    /\ \A k \in Keepers : kst[k] \in Holding => lk[op[k]] = k
    /\ Cardinality({k \in Keepers : kst[k] \in Holding}) <= 1
    /\ ~(dst \in {"settle", "frest", "rel"} /\ \E k \in Keepers : kst[k] \in Holding)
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
    /\ (dPub # "none" /\ kst[dPub] # "killed") => lk[op[dPub]] = dPub
\* Stronger: once the last keeper to run ended cleanly and nobody holds the lock, no control.json is left. Fails after a SIGKILL
\* of a publisher followed by a keeper that ends before it connects (gaps/StalePublish.cfg).
CleanEndLeavesNoPublish ==
    (lastRun # "none" /\ kst[lastRun] = "clean" /\ (\A i \in 1..MaxIno : lk[i] = "none") /\ \A k \in Keepers : kst[k] \notin Holding) => dPub = "none"

\* ---- liveness ----
Up == \E k \in Keepers : kst[k] = "watching" /\ SshUp(curm[k])
Reconnecting == \E k \in Keepers : ever[k] /\ (kst[k] \in {"backoff", "wait", "dial", "opened", "through", "check", "pair"}
                                              \/ (kst[k] \in {"watching", "unpub", "disposeLive"} /\ ~SshUp(curm[k])))
DroppedReconnects == Reconnecting ~> Up

\* ---- pairing and the install id ----
\* No pair step happens in a keeper that has been connected, nor in one nobody asked for.
LoopNeverPairs == ~gh.loopPair
\* A keeper that has observed "revoked" never pairs afterwards (it ends; the loop does not dial again).
RevokedNeverPairsItself == ~gh.revPair
\* No Check or Pair step fires in a dial or probe round whose read of the install id was not the expected one.
SecretOnlyToExpectedHost == ~gh.secret
\* Forget never deletes the entry or credential of a keeper that holds a lock.
ForgetNeverTakesANewKeepersFiles == ~gh.forgetTook
StopTerminates == \A k \in Keepers : stopReq[k] ~> kst[k] \in {"clean", "killed"}
DisconnectTerminates == dst # "idle" ~> dst \in {"done", "busy"}
================================================================================
