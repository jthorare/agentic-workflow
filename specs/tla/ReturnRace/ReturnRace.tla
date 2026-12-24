----------------------------- MODULE ReturnRace -----------------------------
(***************************************************************************)
(* The race after a return or a changed network (card M5), one computer.   *)
(*                                                                         *)
(* Models: src/RemoteLink/Aw.RemoteLink.Core/LinkKeeper.Race.cs            *)
(*   Return     the link is in doubt, the old tunnel is asked              *)
(*   Patience   it has not answered within 1.5 s: a dial starts beside it, *)
(*              never with the app off the screen                          *)
(*   OldSays    the old tunnel's answer                                    *)
(*   DialEnds   the dial is up or has failed, also after it was given up   *)
(*   NewWins    the new tunnel is up first: the old one goes first         *)
(*   OldWins    the old one answers: the dial is given up                  *)
(*   Closed     the keeper has waited for the given-up dial and released   *)
(*              what it opened                                             *)
(*   OldLost    the old one is gone: the dial is the reconnect's first try *)
(*   Lock       the app locks: Disconnect cancels and awaits everything    *)
(*                                                                         *)
(* The host key and install id checks are in the dial itself and in the    *)
(* tests; here a dial that fails one is a failed dial.                     *)
(* CloseLoser = FALSE and DialOffScreen = TRUE are the rules the code      *)
(* rejects; gaps/ shows that each breaks an invariant.                     *)
(***************************************************************************)
EXTENDS Naturals

CONSTANTS MaxReturns, CloseLoser, DialOffScreen

VARIABLES phase, away, watched, dial, old, told, returns, dialedAway

vars == <<phase, away, watched, dial, old, told, returns, dialedAway>>

\* watched: a tunnel the app uses. dial: the tunnel beside it ("opening" may already hold a session).
TypeOK ==
    /\ phase \in {"watch", "race", "closing", "reconnect", "locking", "locked"}
    /\ away \in BOOLEAN
    /\ watched \in BOOLEAN
    /\ dial \in {"none", "opening", "up", "failed"}
    /\ old \in {"silent", "good", "bad"}
    /\ told \in 0..2
    /\ returns \in 0..MaxReturns
    /\ dialedAway \in BOOLEAN

Init ==
    /\ phase = "watch"
    /\ away = FALSE
    /\ watched = TRUE
    /\ dial = "none"
    /\ old = "silent"
    /\ told = 0
    /\ returns = 0
    /\ dialedAway = FALSE

\* The app leaves the screen; iOS may let it run on.
Leave ==
    /\ ~away
    /\ phase # "locked"
    /\ away' = TRUE
    /\ UNCHANGED <<phase, watched, dial, old, told, returns, dialedAway>>

ComeBack ==
    /\ away
    /\ phase \notin {"locking", "locked"}
    /\ away' = FALSE
    /\ UNCHANGED <<phase, watched, dial, old, told, returns, dialedAway>>

Return ==
    /\ phase = "watch"
    /\ ~away
    /\ returns < MaxReturns
    /\ phase' = "race"
    /\ returns' = returns + 1
    /\ old' = "silent"
    /\ told' = 0
    /\ UNCHANGED <<away, watched, dial, dialedAway>>

Patience ==
    /\ phase = "race"
    /\ old = "silent"
    /\ dial = "none"
    /\ DialOffScreen \/ ~away
    /\ dial' = "opening"
    /\ dialedAway' = (dialedAway \/ away)
    /\ UNCHANGED <<phase, away, watched, old, told, returns>>

OldSays(answer) ==
    /\ phase = "race"
    /\ old = "silent"
    /\ old' = answer
    /\ UNCHANGED <<phase, away, watched, dial, told, returns, dialedAway>>

DialEnds(how) ==
    /\ dial = "opening"
    /\ dial' = how
    /\ UNCHANGED <<phase, away, watched, old, told, returns, dialedAway>>

NewWins ==
    /\ phase = "race"
    /\ old = "silent"
    /\ dial = "up"
    /\ watched' = TRUE          \* the old one is released in the same step, before the new port is told
    /\ dial' = "none"
    /\ told' = told + 1
    /\ phase' = "watch"
    /\ UNCHANGED <<away, old, returns, dialedAway>>

OldWins ==
    /\ phase = "race"
    /\ old = "good"
    /\ told' = told + 1
    /\ phase' = "closing"
    /\ UNCHANGED <<away, watched, dial, old, returns, dialedAway>>

Closed ==
    /\ phase = "closing"
    /\ dial # "opening"
    /\ dial' = IF CloseLoser THEN "none" ELSE dial
    /\ phase' = "watch"
    /\ UNCHANGED <<away, watched, old, told, returns, dialedAway>>

OldLost ==
    /\ phase = "race"
    /\ old = "bad"
    /\ watched' = FALSE
    /\ phase' = "reconnect"
    /\ UNCHANGED <<away, dial, old, told, returns, dialedAway>>

\* The reconnect dials one at a time. With the app off the screen it keeps to the older rule (it dials while the app is not locked).
Redial ==
    /\ phase = "reconnect"
    /\ dial \in {"none", "failed"}
    /\ dial' = "opening"
    /\ UNCHANGED <<phase, away, watched, old, told, returns, dialedAway>>

Reconnected ==
    /\ phase = "reconnect"
    /\ dial = "up"
    /\ watched' = TRUE
    /\ dial' = "none"
    /\ told' = IF told < 2 THEN told + 1 ELSE told
    /\ phase' = "watch"
    /\ UNCHANGED <<away, old, returns, dialedAway>>

\* The lock is found out at a return, and closes everything.
Lock ==
    /\ away
    /\ phase \notin {"locking", "locked"}
    /\ phase' = "locking"
    /\ watched' = FALSE
    /\ UNCHANGED <<away, dial, old, told, returns, dialedAway>>

LockDone ==
    /\ phase = "locking"
    /\ dial # "opening"
    /\ dial' = IF CloseLoser THEN "none" ELSE dial
    /\ phase' = "locked"
    /\ UNCHANGED <<away, watched, old, told, returns, dialedAway>>

Unlock ==
    /\ phase = "locked"
    /\ phase' = "reconnect"
    /\ away' = FALSE
    /\ told' = 0
    /\ UNCHANGED <<watched, dial, old, returns, dialedAway>>

Next ==
    \/ Leave \/ ComeBack \/ Return \/ Patience \/ NewWins \/ OldWins \/ Closed \/ OldLost
    \/ Redial \/ Reconnected \/ Lock \/ LockDone \/ Unlock
    \/ \E answer \in {"good", "bad"} : OldSays(answer)
    \/ \E how \in {"up", "failed"} : DialEnds(how)

Spec == Init /\ [][Next]_vars

\* While a tunnel is watched as the link, nothing else is open or opening.
OneTunnel == phase = "watch" => watched /\ dial = "none"

NothingOpenWhenLocked == phase = "locked" => ~watched /\ dial = "none"

\* No race dial starts with the app off the screen.
NoRaceDialAway == ~dialedAway

\* One return, one "connected": a tap that waits is answered once.
AnsweredOnce == told <= 1

=============================================================================
