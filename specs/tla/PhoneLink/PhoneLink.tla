------------------------------ MODULE PhoneLink ------------------------------
(* The in-process ssh link from the phone to one computer's Sindri (ComputerLink, LinkDialer, LinkKeeper). See README.md.
   Drivers: c1 and c2 are the slots of the person's calls (Connect, PairAgain, InstallKey, TrustHostKey, RemoveKeyFromComputer),
   k is the keeper (the link loop); a driver that dials goes open -> status -> fwd -> ready -> sign -> pair -> check, then live.
   The environment drops sessions, changes the host key and the far end, revokes the device, backgrounds the app.
   Server keys are k1 k2; installs are i1 i2 and "x" (another program on the forward's port). *)
EXTENDS Integers, FiniteSets

CONSTANTS MaxDrops, MaxFaults, MaxFlips, MaxAband, MaxTries, MaxKills,
          CallKinds,           \* which calls the person makes: a subset of {"connect","pairAgain","install","trust","remove","trustComputer"}
          BgAllowed, HangAllowed, RevokeAllowed, SshdRejAllowed, DisconnectAllowed, ScriptKillAllowed, SwapAllowed,
          InitCreds, InitPins, InitPaired,
          ReconnPairs,         \* gap: the reconnect loop may pair
          ResumePairs,         \* gap: Resume may pair
          PwBeforeCheck,       \* gap: the password goes out before the host key check
          SignInAfterChange,   \* gap: a changed host key is followed by sign-in
          InlineDispose,       \* gap: a dispose is awaited inline and may hang
          SkipIdCheck,         \* gap: the install id is not compared before a secret is sent
          NoBusy,              \* gap: no busy flag, two calls run at once
          KeepCred,            \* gap: trusting a change keeps the device credential
          RetryRefused,        \* gap: a refused port forward is retried by the loop
          NoDoubt,             \* gap: the link goes on reading Connected while the app sleeps and until the probe after Resume ends
          InPlaceWrite,        \* gap: the remove script writes over authorized_keys in place instead of renaming a finished file over it
          RemoveOneCopy,       \* gap: the remove script takes one copy of the phone's line and not every copy
          LookLate,            \* gap: the reconnect reads which return it has seen only as it starts, after the drop was found
          CheckOutlivesReturn, \* gap: a check that already waits goes on after a return, and the next look waits for it
          RefusalAllowed       \* the computer may refuse the port forward (ForwardingRefused)

Calls == {"c1", "c2"}
Ds == {"c1", "c2", "k"}
DialPcs == {"open", "status", "fwd", "ready", "sign", "pair", "check"}
CancelPcs == DialPcs \cup {"scriptWait"}
Insts == {"i1", "i2"}

VARIABLES skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old,
          st, hkChg, pend, busy, pwHeld, pwN,
          dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown,
          kpc, kick, kicked, kfail, kat, kidr, kcancel,
          dcs, ak, partial, sp, spk, spf, ovl, kills, fnd,
          drops, faults, flips, aband, gh

vars == <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old,
          st, hkChg, pend, busy, pwHeld, pwN,
          dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown,
          kpc, kick, kicked, kfail, kat, kidr, kcancel,
          dcs, ak, partial, sp, spk, spf, ovl, kills, fnd,
          drops, faults, flips, aband, gh>>

KeeperRuns == st \in {"Connected", "Checking", "Reconnecting"}
\* What a proof makes of the state: live only when no Suspend or Resume came since the proof began (LinkStateBox.Prove).
Proven(d) == IF (sus \/ old[d]) /\ ~NoDoubt THEN "Checking" ELSE "Connected"
Set(f, k, v) == [f EXCEPT ![k] = v]
Verdict == IF pin = "none" THEN "ask" ELSE IF pin = skey THEN "same" ELSE "chg"
CancelReq(d) == IF d = "k" THEN kcancel ELSE cancelC[d]

TypeOK ==
    /\ st \in {"Idle", "Reaching", "CheckingHostKey", "InstallingKey", "Connected", "Checking", "Reconnecting", "Failed"}
    /\ cred \in {"none", "valid"} /\ pin \in {"none", "k1", "k2"} /\ paired \in {"none", "i1", "i2"}
    /\ dpc \in [Ds -> {"idle", "open", "status", "fwd", "ready", "sign", "pair", "check", "script", "scriptWait", "end", "stuck", "live"}]
    /\ kpc \in {"none", "wait", "probeRead", "probeCheck", "judgeBad", "backoff", "dial"}
    /\ dcs \in {"idle", "cancel", "wait", "take", "stopK", "done"}
    /\ aband \in 0..MaxAband /\ ak \in 0..2

Init ==
    /\ skey = "k1" /\ pin \in InitPins /\ seen = "k1" /\ cred \in InitCreds /\ credDead = FALSE /\ lost = FALSE /\ lastFail = "none" /\ sshdRej = FALSE
    /\ real = "i1" /\ far = "i1" /\ bg = FALSE /\ sus = FALSE /\ old = [d \in Ds |-> FALSE]
    /\ paired \in InitPaired /\ credInst = (IF cred = "valid" THEN "i1" ELSE "none")
    /\ (cred = "valid" => paired = "i1")
    /\ st = "Idle" /\ hkChg = FALSE /\ pend = "none" /\ busy = FALSE /\ pwHeld = FALSE /\ pwN = 0
    /\ dpc = [d \in Ds |-> "idle"] /\ hasS = [d \in Ds |-> FALSE] /\ dd = [d \in Ds |-> FALSE] /\ kn = [d \in Ds |-> FALSE]
    /\ idr = [d \in Ds |-> FALSE] /\ ins = [d \in Ds |-> "none"] /\ pMay = [d \in Ds |-> FALSE] /\ pForce = [d \in Ds |-> FALSE]
    /\ pAfter = [d \in Ds |-> FALSE] /\ pPw = [d \in Ds |-> FALSE] /\ dkind = [d \in Ds |-> "none"] /\ fl = [d \in Ds |-> "none"]
    /\ cancelC = [d \in Ds |-> FALSE] /\ sown = [d \in Ds |-> 0]
    /\ kpc = "none" /\ kick = FALSE /\ kicked = FALSE /\ kfail = 0 /\ kat = 0 /\ kidr = FALSE /\ kcancel = FALSE
    /\ dcs = "idle" /\ ak = 0 /\ partial = FALSE /\ sp = [i \in 1..2 |-> "none"] /\ spk = [i \in 1..2 |-> "none"] /\ spf = [i \in 1..2 |-> FALSE] /\ ovl = FALSE /\ kills = 0 /\ fnd = [i \in 1..2 |-> FALSE]
    /\ drops = 0 /\ faults = 0 /\ flips = 0 /\ aband = 0
    /\ gh = [secret |-> FALSE, pw |-> FALSE, hk |-> FALSE, pair |-> FALSE, pwTwice |-> FALSE, left |-> FALSE, cred |-> FALSE, retriedRef |-> FALSE, trustBad |-> FALSE, copyLeft |-> FALSE, moved |-> FALSE, owed |-> FALSE, waitedOwed |-> FALSE]

\* ===================== person's calls =====================
\* Operate: one call at a time (the busy flag); NoBusy is the gap.
CanStart(c) == dpc[c] = "idle" /\ (NoBusy \/ ~busy) /\ ~bg /\ ~KeeperRuns /\ dcs \in {"idle", "done"}

StartDial(c, kind, force, pw) ==
    /\ dpc' = Set(dpc, c, "open") /\ dkind' = Set(dkind, c, kind) /\ pMay' = Set(pMay, c, TRUE)
    /\ pForce' = Set(pForce, c, force) /\ pPw' = Set(pPw, c, pw) /\ pAfter' = Set(pAfter, c, FALSE)
    /\ busy' = TRUE /\ st' = "Reaching" /\ old' = Set(old, c, FALSE)

\* Connect / PairAgain: Begin(call) -> DialWithKey.
CallConnect(c) ==
    /\ "connect" \in CallKinds /\ CanStart(c)
    /\ StartDial(c, "connect", FALSE, FALSE) /\ pend' = "connect" /\ pwHeld' = pwHeld

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, hkChg, pwN, hasS, dd, kn, idr, ins, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
CallPairAgain(c) ==
    /\ "pairAgain" \in CallKinds /\ CanStart(c)
    /\ StartDial(c, "pairAgain", TRUE, FALSE) /\ pend' = "pairAgain" /\ pwHeld' = pwHeld

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, hkChg, pwN, hasS, dd, kn, idr, ins, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
\* InstallKey(password): the password lives only in this call.
CallInstall(c) ==
    /\ "install" \in CallKinds /\ CanStart(c)
    /\ StartDial(c, "install", FALSE, TRUE) /\ pend' = "install" /\ pwHeld' = TRUE /\ pwN' = 0

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, hkChg, hasS, dd, kn, idr, ins, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
CallRemove(c) ==
    /\ "remove" \in CallKinds /\ CanStart(c) /\ kpc = "none"
    /\ StartDial(c, "remove", FALSE, FALSE) /\ pend' = "none" /\ pwHeld' = pwHeld


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, hkChg, pwN, hasS, dd, kn, idr, ins, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

\* TrustHostKey: pin the key shown; a changed key forgets the credential and the paired install in the same step.
CallTrust(c) ==
    /\ "trust" \in CallKinds /\ dpc[c] = "idle" /\ (NoBusy \/ ~busy) /\ ~bg /\ st = "CheckingHostKey"
    /\ pin' = seen
    /\ IF hkChg THEN /\ cred' = (IF KeepCred THEN cred ELSE "none") /\ credInst' = (IF KeepCred THEN credInst ELSE "none") /\ paired' = "none" /\ lost' = FALSE
                ELSE UNCHANGED <<cred, credInst, paired, lost>>
    /\ IF pend \in {"connect", "pairAgain"}
          THEN /\ StartDial(c, pend, pend = "pairAgain", FALSE) /\ UNCHANGED pend
          ELSE /\ st' = "Idle" /\ pend' = "none" /\ UNCHANGED <<dpc, dkind, pMay, pForce, pPw, pAfter, busy, old>>


    /\ UNCHANGED <<skey, seen, credDead, lastFail, sshdRej, real, far, bg, sus, hkChg, pwHeld, pwN, hasS, dd, kn, idr, ins, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

\* TrustComputerChange: after Failed(ComputerChanged), accept the other install: the paired install and the credential go in one step.
CallTrustComputer(c) ==
    /\ "trustComputer" \in CallKinds /\ dpc[c] = "idle" /\ (NoBusy \/ ~busy) /\ ~bg /\ st = "Failed" /\ lastFail = "cc"
    /\ paired' = "none" /\ cred' = (IF KeepCred THEN cred ELSE "none") /\ credInst' = (IF KeepCred THEN credInst ELSE "none") /\ lost' = FALSE
    /\ st' = "Idle" /\ lastFail' = "none"


    /\ UNCHANGED <<skey, pin, seen, credDead, sshdRej, real, far, bg, sus, old, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

\* ===================== the dial (one machine per driver) =====================
\* A step that stops the dial: the session and forward are released on the side by DEnd.
Stop(d, f) == dpc' = Set(dpc, d, "end") /\ fl' = Set(fl, d, f)

DCancel(d) ==
    /\ dpc[d] \in CancelPcs /\ CancelReq(d) /\ ~bg
    /\ Stop(d, "cancel")


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

DFault(d) ==    \* the environment makes this step fail: unreachable, timed out, no answer
    /\ dpc[d] \in DialPcs \ {"open"} /\ ~bg /\ faults < MaxFaults /\ hasS[d]
    /\ Stop(d, "retry") /\ faults' = faults + 1


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, flips, aband, gh>>

DOpen(d) ==    \* OpenSession: the pin decides in the library's callback
    /\ dpc[d] = "open" /\ ~bg
    /\ LET v == Verdict
           pwbad == pPw[d] /\ PwBeforeCheck /\ v # "same"
           pwtwice == pPw[d] /\ pwN >= 1
           Opened == /\ hasS' = Set(hasS, d, TRUE) /\ dd' = Set(dd, d, FALSE) /\ kn' = Set(kn, d, FALSE) /\ idr' = Set(idr, d, FALSE)
                     /\ dpc' = Set(dpc, d, IF pPw[d] \/ dkind[d] = "remove" THEN "script" ELSE "status")
                     /\ pwN' = (IF pPw[d] THEN pwN + 1 ELSE pwN) /\ fl' = fl
           NoUI == UNCHANGED <<st, hkChg, seen, pend, busy, pwHeld, cancelC>>
       IN \/ /\ v = "same" /\ ~(sshdRej /\ ~pPw[d]) /\ Opened /\ NoUI
             /\ gh' = [gh EXCEPT !.pwTwice = gh.pwTwice \/ pwtwice, !.pw = gh.pw \/ pwbad]
          \/ /\ v = "same" /\ sshdRej /\ ~pPw[d] /\ Stop(d, "final") /\ NoUI /\ UNCHANGED <<hasS, dd, kn, idr, gh, pwN>>
          \/ /\ v = "chg" /\ SignInAfterChange /\ Opened /\ NoUI
             /\ gh' = [gh EXCEPT !.pwTwice = gh.pwTwice \/ pwtwice, !.pw = gh.pw \/ pwbad, !.hk = TRUE]
          \/ /\ v # "same" /\ ~(v = "chg" /\ SignInAfterChange) /\ pMay[d]
             /\ st' = "CheckingHostKey" /\ hkChg' = (v = "chg") /\ seen' = skey /\ dpc' = Set(dpc, d, "idle") /\ busy' = FALSE
             /\ pwHeld' = FALSE /\ cancelC' = Set(cancelC, d, FALSE)
             /\ gh' = [gh EXCEPT !.pw = gh.pw \/ pwbad]
             /\ UNCHANGED <<hasS, dd, kn, idr, pend, fl, pwN>>
          \/ /\ v # "same" /\ ~(v = "chg" /\ SignInAfterChange) /\ ~pMay[d]    \* a reconnect has nobody to ask
             /\ Stop(d, "hk") /\ NoUI /\ gh' = [gh EXCEPT !.pw = gh.pw \/ pwbad] /\ UNCHANGED <<hasS, dd, kn, idr, pwN>>


    /\ UNCHANGED <<skey, pin, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, pend, ins, pMay, pForce, pAfter, pPw, dkind, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>

DStatus(d) ==    \* CheckSindri: one command over the session; the install id comes from it
    /\ dpc[d] = "status" /\ ~bg /\ ~dd[d]
    /\ IF paired # "none" /\ paired # real THEN Stop(d, "cc") /\ UNCHANGED <<ins>>
       ELSE dpc' = Set(dpc, d, "fwd") /\ ins' = Set(ins, d, real) /\ UNCHANGED fl
    /\ lastFail' = IF paired # "none" /\ paired # real THEN "cc" ELSE lastFail


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

DDead(d) ==    \* the session dropped under a step
    /\ dpc[d] \in DialPcs \ {"open"} /\ ~bg /\ dd[d]
    /\ Stop(d, "retry")


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

DFwd(d) ==
    /\ dpc[d] = "fwd" /\ ~bg /\ ~dd[d]
    /\ \/ dpc' = Set(dpc, d, "ready") /\ UNCHANGED fl
       \/ RefusalAllowed /\ Stop(d, "refused")     \* ForwardingRefused: final for this dial


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

DReady(d) ==    \* Ready: the far end must answer with the install id the status named
    /\ dpc[d] = "ready" /\ ~bg /\ ~dd[d]
    /\ IF far = ins[d] THEN dpc' = Set(dpc, d, "sign") /\ idr' = Set(idr, d, TRUE) /\ UNCHANGED <<fl, lastFail>>
       ELSE IF SkipIdCheck THEN dpc' = Set(dpc, d, "sign") /\ idr' = Set(idr, d, FALSE) /\ UNCHANGED <<fl, lastFail>>
       ELSE Stop(d, "cc") /\ lastFail' = "cc" /\ UNCHANGED idr


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

DSign(d) ==    \* SignInSindri: pair only for a person's tap and only with no credential (or PairAgain)
    /\ dpc[d] = "sign" /\ ~bg
    /\ IF pForce[d] \/ cred = "none" \/ (ReconnPairs /\ d = "k" /\ credDead)
          THEN IF pMay[d] \/ (d = "k" /\ ReconnPairs) THEN dpc' = Set(dpc, d, "pair") /\ UNCHANGED <<fl, lastFail>>
               ELSE Stop(d, "final") /\ lastFail' = "access"
          ELSE dpc' = Set(dpc, d, "check") /\ UNCHANGED <<fl, lastFail>>


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

DPair(d) ==    \* the pair code goes over the forward
    /\ dpc[d] = "pair" /\ ~bg /\ ~dd[d]
    /\ cred' = "valid" /\ credInst' = ins[d] /\ paired' = ins[d] /\ credDead' = FALSE /\ lost' = FALSE
    /\ dpc' = Set(dpc, d, "check")
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ ~idr[d],
                        !.pair = gh.pair \/ d = "k" \/ dkind[d] = "resume" \/ (lost /\ dkind[d] # "pairAgain")]


    /\ UNCHANGED <<skey, pin, seen, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>
\* A live dial: a call hands its session to the keeper (StartKeeper); the keeper's own dial just goes back to watching.
LiveUp(d) ==
    IF d = "k"
       THEN /\ st' = Proven("k") /\ kpc' = "wait" /\ dpc' = Set(dpc, "k", "live") /\ kat' = 0 /\ kfail' = 0 /\ UNCHANGED <<fl, hasS, dd, kn, busy, pend, pwHeld, cancelC>>
       ELSE IF dpc["k"] = "idle" /\ kpc = "none"
            THEN /\ st' = Proven(d) /\ kpc' = "wait" /\ kat' = 0 /\ kfail' = 0
                 /\ hasS' = Set(Set(hasS, "k", TRUE), d, FALSE) /\ dd' = Set(Set(dd, "k", dd[d]), d, FALSE) /\ kn' = Set(Set(kn, "k", kn[d]), d, FALSE)
                 /\ dpc' = Set(Set(dpc, "k", "live"), d, "idle") /\ busy' = FALSE /\ pend' = "none" /\ pwHeld' = FALSE /\ cancelC' = Set(cancelC, d, FALSE)
                 /\ UNCHANGED fl
            ELSE Stop(d, "final") /\ UNCHANGED <<st, kpc, kat, kfail, hasS, dd, kn, busy, pend, pwHeld, cancelC>>


DCheck(d) ==    \* the credential is sent; 401 means the computer forgot this phone
    /\ dpc[d] = "check" /\ ~bg /\ ~dd[d]
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ ~idr[d], !.cred = gh.cred \/ (cred # "none" /\ credInst # ins[d])]
    /\ \/ /\ credDead /\ lost' = TRUE /\ Stop(d, "final") /\ lastFail' = "access" /\ UNCHANGED <<st, kpc, kat, kfail, hasS, dd, kn, busy, pend, pwHeld, cancelC, ins>>
       \/ /\ ~credDead /\ lost' = lost /\ UNCHANGED lastFail /\ LiveUp(d) /\ ins' = (IF d = "k" THEN ins ELSE Set(Set(ins, "k", ins[d]), d, "none"))


    /\ LET over == ~credDead /\ d # "k"    \* the call handed its session over: forget what the dial knew, as DEnd does
       IN /\ idr' = (IF over THEN Set(idr, d, FALSE) ELSE idr) /\ old' = (IF over THEN Set(old, d, FALSE) ELSE old)
          /\ dkind' = (IF over THEN Set(dkind, d, "none") ELSE dkind) /\ pMay' = (IF over THEN Set(pMay, d, FALSE) ELSE pMay)
          /\ pForce' = (IF over THEN Set(pForce, d, FALSE) ELSE pForce) /\ pAfter' = (IF over THEN Set(pAfter, d, FALSE) ELSE pAfter)
          /\ pPw' = (IF over THEN Set(pPw, d, FALSE) ELSE pPw)

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, sshdRej, real, far, bg, sus, hkChg, pwN, sown, kick, kicked, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>

\* DEnd: SideDispose of the forward and the session; a dispose may never return (hang), and then it is abandoned (counted).
DEnd(d, hang) ==
    /\ dpc[d] = "end" /\ ~bg
    /\ hang => (hasS[d] /\ dd[d] /\ HangAllowed /\ aband < MaxAband)
    /\ hasS' = Set(hasS, d, FALSE) /\ aband' = (IF hang THEN aband + 1 ELSE aband)
    /\ IF hang /\ InlineDispose
          THEN dpc' = Set(dpc, d, "stuck") /\ UNCHANGED <<st, busy, pwHeld, pend, kpc, kat, kcancel, cancelC, lastFail, gh>>
          ELSE /\ dpc' = Set(dpc, d, "idle")
               /\ IF d \in Calls
                     THEN /\ st' = (IF fl[d] = "cancel" THEN "Idle" ELSE "Failed") /\ busy' = FALSE /\ pwHeld' = FALSE /\ pend' = "none"
                          /\ cancelC' = Set(cancelC, d, FALSE) /\ lastFail' = (IF fl[d] = "cc" THEN "cc" ELSE IF fl[d] = "cancel" THEN lastFail ELSE IF fl[d] = "retry" THEN "unreach" ELSE "fail")
                          /\ UNCHANGED <<kpc, kat, kcancel, gh>>
                     ELSE IF (fl[d] = "retry" /\ kat < MaxTries) \/ (fl[d] = "refused" /\ RetryRefused)
                             THEN /\ kpc' = "backoff" /\ st' = "Reconnecting" /\ kat' = kat + 1 /\ kcancel' = kcancel
                                  /\ gh' = [gh EXCEPT !.retriedRef = gh.retriedRef \/ fl[d] = "refused", !.moved = gh.moved /\ ~LookLate]
                                  /\ UNCHANGED <<busy, pwHeld, pend, cancelC, lastFail>>
                             ELSE /\ kpc' = "none" /\ kcancel' = FALSE
                                  /\ st' = IF fl[d] = "cancel" THEN st ELSE "Failed"
                                  /\ lastFail' = IF fl[d] = "cc" THEN "cc" ELSE IF fl[d] = "retry" THEN "lost" ELSE IF fl[d] = "cancel" THEN lastFail ELSE "fail"
                                  /\ gh' = [gh EXCEPT !.moved = FALSE, !.owed = FALSE]
                                  /\ UNCHANGED <<busy, pwHeld, pend, cancelC, kat>>


    \* what this dial knew is over: forget it, so that two states that differ only in it are one
    /\ dd' = Set(dd, d, FALSE) /\ kn' = Set(kn, d, FALSE) /\ idr' = Set(idr, d, FALSE) /\ ins' = Set(ins, d, "none") /\ old' = Set(old, d, FALSE)
    /\ fl' = Set(fl, d, "none") /\ dkind' = Set(dkind, d, "none") /\ pMay' = Set(pMay, d, FALSE) /\ pForce' = Set(pForce, d, FALSE)
    /\ pAfter' = Set(pAfter, d, FALSE) /\ pPw' = Set(pPw, d, FALSE) /\ kicked' = (IF d = "k" THEN FALSE ELSE kicked) /\ kidr' = (IF d = "k" THEN FALSE ELSE kidr)
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, sshdRej, real, far, bg, sus, hkChg, pwN, sown, kick, kfail, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips>>

\* ---- the script steps of InstallKey and RemoveKeyFromComputer ----
DScript(d) ==    \* the command is sent over the signed-in session
    /\ dpc[d] = "script" /\ ~bg /\ ~dd[d]
    /\ \E i \in 1..2 :
         /\ sp[i] = "none"
         /\ sp' = Set(sp, i, "a") /\ spk' = Set(spk, i, IF dkind[d] = "remove" THEN "remove" ELSE "install") /\ sown' = Set(sown, d, i)
         /\ ovl' = (ovl \/ (\E j \in 1..2 : sp[j] \in {"a", "b", "c"}))
    /\ dpc' = Set(dpc, d, "scriptWait") /\ st' = "InstallingKey"

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, spf, kills, fnd, drops, faults, flips, aband, gh>>
DScriptDead(d) ==    \* the session dropped before the answer: the call fails; the script may still run on the computer
    /\ dpc[d] = "script" /\ ~bg /\ dd[d]
    /\ Stop(d, "retry")

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
DScriptWaitDead(d) ==
    /\ dpc[d] = "scriptWait" /\ ~bg /\ dd[d]
    /\ Stop(d, "retry")

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
DScriptDone(d) ==
    /\ dpc[d] = "scriptWait" /\ ~bg /\ ~dd[d] /\ sp[sown[d]] = "done" /\ ~spf[sown[d]]
    /\ sp' = Set(sp, sown[d], "none") /\ hasS' = Set(hasS, d, FALSE)
    /\ IF dkind[d] = "remove"
          THEN dpc' = Set(dpc, d, "idle") /\ st' = "Idle" /\ busy' = FALSE /\ pend' = "none" /\ UNCHANGED <<pAfter, pPw, pwHeld, pMay, dkind, old>>
          ELSE dpc' = Set(dpc, d, "open") /\ pAfter' = Set(pAfter, d, TRUE) /\ pPw' = Set(pPw, d, FALSE) /\ pend' = "none" /\ st' = "Reaching" /\ old' = Set(old, d, FALSE) /\ UNCHANGED <<busy, pwHeld, pMay, dkind>>

    /\ spk' = Set(spk, sown[d], "none") /\ fnd' = Set(fnd, sown[d], FALSE) /\ sown' = Set(sown, d, 0)
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, hkChg, pwHeld, pwN, dd, kn, idr, ins, pMay, pForce, dkind, fl, cancelC, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, spf, ovl, kills, drops, faults, flips, aband, gh>>
DScriptFailed(d) ==    \* the script was killed on the computer: no answer, the call fails
    /\ dpc[d] = "scriptWait" /\ ~bg /\ sp[sown[d]] = "done" /\ spf[sown[d]]
    /\ sp' = Set(sp, sown[d], "none") /\ spf' = Set(spf, sown[d], FALSE) /\ Stop(d, "retry")


    /\ spk' = Set(spk, sown[d], "none") /\ fnd' = Set(fnd, sown[d], FALSE) /\ sown' = Set(sown, d, 0)
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, ovl, kills, drops, faults, flips, aband, gh>>

\* the host side: the two scripts of AuthorizedKeysCommands, step by step.
\* install: a = grep -qF, b = printf >> (one small write). remove: a = mktemp + grep -v of every line of ours, b = mv over the target, one step (InPlaceWrite: b = truncate, c = the write ends).
HostStep(i) ==
    /\ sp[i] \in {"a", "b", "c"}
    /\ IF spk[i] = "install"
          THEN IF sp[i] = "a" THEN sp' = Set(sp, i, "b") /\ fnd' = Set(fnd, i, ak >= 1) /\ UNCHANGED <<ak, gh>>
               ELSE sp' = Set(sp, i, "done") /\ ak' = (IF fnd[i] THEN ak ELSE ak + 1) /\ UNCHANGED <<fnd, gh>>
          ELSE /\ UNCHANGED fnd
               /\ IF sp[i] = "a" \/ (sp[i] = "b" /\ InPlaceWrite) THEN sp' = Set(sp, i, IF sp[i] = "a" THEN "b" ELSE "c") /\ UNCHANGED <<ak, gh>>
                  ELSE sp' = Set(sp, i, "done") /\ LET left == IF RemoveOneCopy /\ ak > 0 THEN ak - 1 ELSE 0
                                                   IN ak' = left /\ gh' = [gh EXCEPT !.copyLeft = gh.copyLeft \/ left # 0]

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, partial, spk, spf, ovl, kills, drops, faults, flips, aband>>
HostKill(i) ==    \* the script process dies (host reboot, OOM): no answer reaches the phone
    /\ ScriptKillAllowed /\ kills < MaxKills /\ sp[i] \in {"a", "b", "c"}
    /\ sp' = Set(sp, i, "done") /\ spf' = Set(spf, i, TRUE) /\ kills' = kills + 1
    /\ partial' = (partial \/ (spk[i] = "remove" /\ sp[i] = "c"))

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, spk, ovl, fnd, drops, faults, flips, aband, gh>>
HostReap(i) ==
    /\ sp[i] = "done" /\ \A d \in Ds : ~(dpc[d] = "scriptWait" /\ sown[d] = i)
    /\ sp' = Set(sp, i, "none") /\ spf' = Set(spf, i, FALSE)


    /\ spk' = Set(spk, i, "none") /\ fnd' = Set(fnd, i, FALSE)
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, ovl, kills, drops, faults, flips, aband, gh>>

\* ===================== the keeper (LinkKeeper) =====================
\* Watch: wait for Dropped, the 15 s tick or a kick (Resume), then probe.
KWaitDropped ==
    /\ kpc = "wait" /\ ~bg /\ dpc["k"] = "live" /\ kn["k"] /\ ~kcancel
    /\ dpc' = Set(dpc, "k", "end") /\ fl' = Set(fl, "k", "retry")

    /\ gh' = [gh EXCEPT !.moved = (st = "Checking"), !.owed = (st = "Checking")]
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>
KWaitTick ==
    /\ kpc = "wait" /\ ~bg /\ dpc["k"] = "live" /\ ~kn["k"] /\ ~kcancel /\ ~(sus /\ ~NoDoubt)
    /\ kpc' = "probeRead" /\ kicked' = (st = "Checking") /\ old' = Set(old, "k", FALSE)

    /\ gh' = [gh EXCEPT !.moved = FALSE, !.owed = FALSE]
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kick, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>
KWaitKick ==
    /\ kpc = "wait" /\ ~bg /\ dpc["k"] = "live" /\ ~kn["k"] /\ ~kcancel /\ kick
    /\ kpc' = "probeRead" /\ kicked' = TRUE /\ kick' = FALSE /\ old' = Set(old, "k", FALSE)

    /\ gh' = [gh EXCEPT !.moved = FALSE, !.owed = FALSE]
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>
KStop ==    \* StopKeeper: cancel is seen at the next await
    /\ kpc \in {"wait", "probeRead", "probeCheck"} /\ ~bg /\ dpc["k"] = "live" /\ kcancel
    /\ dpc' = Set(dpc, "k", "end") /\ fl' = Set(fl, "k", "cancel")

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
KProbeRead ==    \* Reached: who answers on the local port must still be the install this link was made for
    /\ kpc = "probeRead" /\ ~bg /\ dpc["k"] = "live" /\ ~kcancel
    /\ IF dd["k"] THEN kpc' = "judgeBad" /\ UNCHANGED <<dpc, fl, lastFail, kidr>>
       ELSE IF far # ins["k"] /\ ~SkipIdCheck THEN dpc' = Set(dpc, "k", "end") /\ fl' = Set(fl, "k", "cc") /\ lastFail' = "cc" /\ UNCHANGED <<kpc, kidr>>
       ELSE kpc' = "probeCheck" /\ kidr' = (far = ins["k"]) /\ UNCHANGED <<dpc, fl, lastFail>>

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kick, kicked, kfail, kat, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
KProbeCheck ==
    /\ kpc = "probeCheck" /\ ~bg /\ dpc["k"] = "live" /\ ~kcancel
    /\ gh' = [gh EXCEPT !.secret = gh.secret \/ ~kidr, !.cred = gh.cred \/ (cred # "none" /\ credInst # ins["k"])]
    /\ IF dd["k"] THEN kpc' = "judgeBad" /\ UNCHANGED <<dpc, fl, lastFail, lost, kat, kfail, st>>
       ELSE IF credDead THEN dpc' = Set(dpc, "k", "end") /\ fl' = Set(fl, "k", "final") /\ lastFail' = "access" /\ lost' = TRUE /\ UNCHANGED <<kpc, kat, kfail, st>>
       ELSE kpc' = "wait" /\ kfail' = 0 /\ kat' = 0 /\ st' = Proven("k") /\ UNCHANGED <<dpc, fl, lastFail, lost>>

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, sshdRej, real, far, bg, sus, old, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kick, kicked, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>
KJudgeBad ==    \* a probe that found nothing ends the link on the second miss, or at once after a kick
    /\ kpc = "judgeBad" /\ ~bg /\ dpc["k"] = "live"
    /\ IF kicked \/ kfail + 1 >= 2 THEN dpc' = Set(dpc, "k", "end") /\ fl' = Set(fl, "k", "retry") /\ UNCHANGED <<kfail, kpc>>
       ELSE kfail' = kfail + 1 /\ kpc' = "wait" /\ UNCHANGED <<dpc, fl>>

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, cancelC, sown, kick, kicked, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
\* Reconnect: the wait, then a dial with the key that never pairs (ReconnPairs is the gap).
KBackoff ==
    /\ kpc = "backoff" /\ ~bg /\ dpc["k"] = "idle"
    /\ IF kcancel THEN kpc' = "none" /\ kcancel' = FALSE /\ UNCHANGED <<dpc, dkind, pMay, pForce, pPw, pAfter, st, old>>
       ELSE /\ kpc' = "dial" /\ dpc' = Set(dpc, "k", "open") /\ dkind' = Set(dkind, "k", "keeper") /\ pMay' = Set(pMay, "k", ReconnPairs)
            /\ pForce' = Set(pForce, "k", FALSE) /\ pPw' = Set(pPw, "k", FALSE) /\ pAfter' = Set(pAfter, "k", FALSE) /\ old' = Set(old, "k", FALSE) /\ UNCHANGED <<kcancel, st>>


    /\ gh' = [gh EXCEPT !.waitedOwed = gh.waitedOwed \/ (~kcancel /\ gh.owed /\ ~gh.moved), !.moved = FALSE, !.owed = FALSE]
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, hkChg, pend, busy, pwHeld, pwN, hasS, dd, kn, idr, ins, fl, cancelC, sown, kick, kicked, kfail, kat, kidr, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>

\* ===================== the app: Background, Return, Resume =====================
Suspend ==    \* ComputerLink.Suspend, called when the app leaves the screen: a live link is no longer shown as live
    /\ BgAllowed /\ ~bg /\ ~sus /\ sus' = TRUE
    /\ st' = IF st = "Connected" /\ ~NoDoubt THEN "Checking" ELSE st

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, old, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
Background(die) ==    \* iOS freezes the app, after Suspend: no step runs; sockets may die silently
    /\ sus /\ ~bg /\ bg' = TRUE
    /\ dd' = IF die THEN [d \in Ds |-> dd[d] \/ hasS[d]] ELSE dd

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
Return ==
    /\ bg /\ bg' = FALSE

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
\* ComputerLink.Resume: what was proven before this moment is old; it wakes the keeper of a link, or dials in the background with the stored
\* credential from Idle, after ConnectionLost and after Unreachable (RedialNow: one call, no pairing, no password).
ResumeCall ==
    /\ sus /\ ~bg /\ sus' = FALSE
    /\ old' = [d \in Ds |-> old[d] \/ dpc[d] \in DialPcs \/ (d = "k" /\ kpc \in {"probeRead", "probeCheck", "judgeBad"})]
    /\ IF kpc # "none" /\ st \in {"Connected", "Checking"} THEN kick' = TRUE /\ UNCHANGED <<st, dpc, dkind, pMay, pForce, pPw, pAfter, busy>>
       ELSE IF (st = "Idle" \/ (st = "Failed" /\ lastFail \in {"lost", "unreach"}) \/ (ResumePairs /\ st = "Failed")) /\ ~busy /\ (cred = "valid" \/ ResumePairs)
               /\ kpc = "none" /\ dpc["k"] = "idle" /\ dpc["c1"] = "idle" /\ dcs \in {"idle", "done"}
            THEN /\ dpc' = Set(dpc, "c1", "open") /\ dkind' = Set(dkind, "c1", "resume") /\ pMay' = Set(pMay, "c1", ResumePairs)
                 /\ pForce' = Set(pForce, "c1", FALSE) /\ pPw' = Set(pPw, "c1", FALSE) /\ pAfter' = Set(pAfter, "c1", FALSE)
                 /\ busy' = TRUE /\ st' = "Reaching" /\ kick' = kick
            ELSE UNCHANGED <<kick, st, dpc, dkind, pMay, pForce, pPw, pAfter, busy>>

    \* A check that waits for its answer is given up (LinkKeeper.ProbeUnlessMoved): the kick starts a new one.
    /\ kpc' = IF kpc \in {"probeRead", "probeCheck"} /\ ~CheckOutlivesReturn THEN "wait" ELSE kpc
    /\ gh' = [gh EXCEPT !.moved = gh.moved \/ kpc # "none", !.owed = gh.owed \/ kpc # "none"]
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, hkChg, pend, pwHeld, pwN, hasS, dd, kn, idr, ins, fl, cancelC, sown, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>


\* ComputerLink.NetworkChanged with no keeper and the app on the screen: a link that failed as unreachable, or whose tries ran out ("lost"; here
\* only a step that fails as unreachable or times out leads there), dials as after a return.
NetworkCall ==
    /\ ~sus /\ ~bg /\ st = "Failed" /\ lastFail \in {"unreach", "lost"} /\ ~busy /\ cred = "valid"
    /\ kpc = "none" /\ dpc["k"] = "idle" /\ dpc["c1"] = "idle" /\ dcs \in {"idle", "done"}
    /\ dpc' = Set(dpc, "c1", "open") /\ dkind' = Set(dkind, "c1", "resume") /\ pMay' = Set(pMay, "c1", FALSE)
    /\ pForce' = Set(pForce, "c1", FALSE) /\ pPw' = Set(pPw, "c1", FALSE) /\ pAfter' = Set(pAfter, "c1", FALSE)
    /\ busy' = TRUE /\ st' = "Reaching"
    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, hkChg, pend, pwHeld, pwN, hasS, dd, kn, idr, ins, fl, cancelC, sown, kpc, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh, sus, old, kick>>

\* ===================== Disconnect =====================
DisStart == /\ DisconnectAllowed /\ ~bg /\ dcs = "idle" /\ dcs' = "cancel"
 /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
DisCancel ==
    /\ dcs = "cancel" /\ ~bg
    /\ cancelC' = [c \in Ds |-> IF c \in Calls THEN dpc[c] # "idle" ELSE FALSE] /\ dcs' = "wait"

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
DisWait == /\ dcs = "wait" /\ ~bg /\ \A c \in Calls : dpc[c] = "idle" /\ dcs' = "take"
 /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
DisTake ==    \* Operate(Close): a busy link means another call got in: cancel again
    /\ dcs = "take" /\ ~bg
    /\ IF busy /\ ~NoBusy THEN dcs' = "cancel" /\ UNCHANGED busy ELSE dcs' = "stopK" /\ busy' = TRUE

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
DisStop ==    \* StopKeeper: cancel it and wait for it to end
    /\ dcs = "stopK" /\ ~bg /\ (kpc # "none" \/ dpc["k"] # "idle") /\ ~kcancel /\ kcancel' = TRUE
 /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
DisClose ==
    /\ dcs = "stopK" /\ ~bg /\ kpc = "none" /\ dpc["k"] = "idle"
    /\ st' = "Idle" /\ pend' = "none" /\ busy' = FALSE /\ dcs' = "done" /\ kcancel' = FALSE
    /\ gh' = [gh EXCEPT !.left = gh.left \/ (\E d \in Ds : hasS[d])]


    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, hkChg, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband>>

\* ===================== the environment =====================
Drop(d) ==    \* the ssh session drops; in the foreground the library says so at once
    /\ hasS[d] /\ ~dd[d] /\ ~bg /\ drops < MaxDrops
    /\ dd' = Set(dd, d, TRUE) /\ kn' = Set(kn, d, TRUE) /\ drops' = drops + 1

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, faults, flips, aband, gh>>
KeyFlip == /\ flips < MaxFlips /\ skey' = (IF skey = "k1" THEN "k2" ELSE "k1") /\ flips' = flips + 1
 /\ UNCHANGED <<pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, aband, gh>>
FarSet(v) ==    \* what answers on the forward: this computer's Sindri, or another program
    /\ flips < MaxFlips /\ v \in {real, "x"} /\ far # v /\ far' = v /\ flips' = flips + 1

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, real, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, aband, gh>>
Swap ==    \* the computer is replaced: another install, behind the same name (and, often, a new host key)
    /\ SwapAllowed /\ flips < MaxFlips /\ real' = (IF real = "i1" THEN "i2" ELSE "i1") /\ far' = real' /\ flips' = flips + 1

    /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, sshdRej, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, aband, gh>>
Revoke == /\ RevokeAllowed /\ cred = "valid" /\ ~credDead /\ credDead' = TRUE
 /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, lost, lastFail, sshdRej, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>
SshdReject == /\ SshdRejAllowed /\ ~sshdRej /\ sshdRej' = TRUE

 /\ UNCHANGED <<skey, pin, seen, cred, credInst, paired, credDead, lost, lastFail, real, far, bg, sus, old, st, hkChg, pend, busy, pwHeld, pwN, dpc, hasS, dd, kn, idr, ins, pMay, pForce, pAfter, pPw, dkind, fl, cancelC, sown, kpc, kick, kicked, kfail, kat, kidr, kcancel, dcs, ak, partial, sp, spk, spf, ovl, kills, fnd, drops, faults, flips, aband, gh>>

DriverNext == \E d \in Ds : DCancel(d) \/ DFault(d) \/ DOpen(d) \/ DStatus(d) \/ DDead(d) \/ DFwd(d) \/ DReady(d) \/ DSign(d) \/ DPair(d) \/ DCheck(d)
                \/ DEnd(d, FALSE) \/ DEnd(d, TRUE) \/ DScript(d) \/ DScriptDead(d) \/ DScriptWaitDead(d) \/ DScriptDone(d) \/ DScriptFailed(d)
CallNext == \E c \in Calls : CallConnect(c) \/ CallPairAgain(c) \/ CallInstall(c) \/ CallRemove(c) \/ CallTrust(c) \/ CallTrustComputer(c)
KeeperNext == KWaitDropped \/ KWaitTick \/ KWaitKick \/ KStop \/ KProbeRead \/ KProbeCheck \/ KJudgeBad \/ KBackoff
HostNext == \E i \in 1..2 : HostStep(i) \/ HostKill(i) \/ HostReap(i)
AppNext == Suspend \/ Background(TRUE) \/ Background(FALSE) \/ Return \/ ResumeCall \/ NetworkCall
DisNext == DisStart \/ DisCancel \/ DisWait \/ DisTake \/ DisStop \/ DisClose
EnvNext == (\E d \in Ds : Drop(d)) \/ KeyFlip \/ (\E v \in {"i1", "i2", "x"} : FarSet(v)) \/ Swap \/ Revoke \/ SshdReject

Done == /\ dpc = [d \in Ds |-> "idle"] /\ kpc = "none" /\ dcs \in {"idle", "done"} /\ UNCHANGED vars

Stuck == /\ \E d \in Ds : dpc[d] = "stuck"   \* an awaited dispose that never returns: the driver waits forever
         /\ UNCHANGED vars

Next == DriverNext \/ CallNext \/ KeeperNext \/ HostNext \/ AppNext \/ DisNext \/ EnvNext \/ Done \/ Stuck

Fair == WF_vars(DriverNext) /\ WF_vars(KeeperNext) /\ WF_vars(DisNext) /\ WF_vars(HostNext) /\ WF_vars(Return) /\ WF_vars(ResumeCall)
Spec == Init /\ [][Next]_vars /\ Fair

\* ===================== properties =====================
\* The credential or a pair code goes out only in a round whose id read showed the install this link was made for.
SecretOnlyToExpectedHost == ~gh.secret
\* The password goes out only on a session whose presented key equals the pin (so only after the person trusted it).
PasswordOnlyAfterTrustedHostKey == ~gh.pw
\* After a session presents a key other than the pin nothing is sent on it; the state waits in CheckingHostKey until TrustHostKey.
HostKeyGate == ~gh.hk /\ (st = "CheckingHostKey" => hkChg = (pin # "none" /\ pin # seen))
PersonOnlyPairs == ~gh.pair
PasswordOnce == ~gh.pwTwice /\ ((\A c \in Calls : dpc[c] = "idle") => ~pwHeld)
\* Connected over a dead session is shown at most until the loop's next step, in the foreground.
NoStaleLive == (st \in {"Connected", "Checking"} /\ dpc["k"] = "live" /\ kn["k"] /\ ~bg) => kpc \in {"wait", "probeRead", "probeCheck", "judgeBad"}
\* A session that died while the app slept is never shown as live: Suspend takes the live state away, and only a probe begun after Resume gives it back.
NeverLiveUnproven == ~(st = "Connected" /\ dpc["k"] = "live" /\ dd["k"] /\ ~kn["k"])
NothingLeftOpen == ~gh.left /\ aband <= MaxAband
OneDialAtATime == Cardinality({d \in Ds : dpc[d] \in DialPcs}) <= 1
OneCallAtATime == Cardinality({c \in Calls : dpc[c] # "idle"}) <= 1
OldCredentialNeverToNewComputer == ~gh.cred
RefusedForwardNeverRetried == ~gh.retriedRef
\* A return after the keeper's last look at the link: the reconnect's next try has no wait.
NoReturnWaitedOut == ~gh.waitedOwed
\* After a return no look waits for a 15 s check that began before it. The check of a return's own race is not modelled here.
NoReturnBehindOldCheck == ~(kpc \in {"probeRead", "probeCheck"} /\ old["k"])
\* One InstallKey at a time leaves one line; two overlapping runs on the computer can leave two (gaps/InstallTwoRuns.cfg).
KeyLineOnceWhenSequential == ~ovl => ak <= 1
KeyLineAtMostOnce == ak <= 1
NoPartialFile == ~partial
\* After a remove script that finished, none of the phone's lines is left, also when two overlapping installs wrote two.
RemoveTakesEveryCopy == ~gh.copyLeft

Dropped == dpc["k"] = "live" /\ dd["k"]
Up == st = "Connected" /\ dpc["k"] = "live" /\ ~dd["k"]
DropEndsConnectedOrFailed == Dropped ~> (Up \/ st \in {"Failed", "Idle"})
DisconnectReachesIdle == dcs # "idle" ~> dcs = "done"
================================================================================
