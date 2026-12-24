----------------------------- MODULE ReturnRace -----------------------------
(***************************************************************************)
(* The race after a return or a changed network (card M5), one computer.   *)
(*                                                                         *)
(* Models: src/RemoteLink/Aw.RemoteLink.Core/LinkKeeper.Race.cs            *)
(* and LinkKeeper.Reconnect.cs                                             *)
(*   Return        the app is on the screen again: a new round             *)
(*   NetworkChange another network with the app on the screen: a new round *)
(*   Ask           a round moved while a link is watched: it is asked and  *)
(*                 the race begins                                         *)
(*   Patience      1.5 s are over, once per race: a dial starts beside the *)
(*                 old tunnel, never with the app off the screen           *)
(*   NewRound      a later round during the race: the dial is closed and   *)
(*                 another starts                                          *)
(*   OldSays       the old tunnel's answer                                 *)
(*   DialEnds      the dial is up or has failed                            *)
(*   NewWins       the new tunnel is up first: the old one goes first      *)
(*   OldWins       the old one answers: the dial is given up               *)
(*   Closed        the keeper has waited for the given-up dial             *)
(*   OldLost       the old one is gone: a running dial is the first try    *)
(*   Redial        the reconnect dials, one at a time                      *)
(*   Restart       a later round while a reconnect dial runs: it is closed *)
(*                 and another starts                                      *)
(*   Lock          the app locks: Disconnect cancels and awaits everything *)
(*                                                                         *)
(* A round counts returns and network changes. An answer or a new tunnel   *)
(* from before the latest round is not told to the app; it is asked again.  *)
(* The waits between tries, the 2 s between such dials and the host key    *)
(* and install id checks are in the tests, not here.                       *)
(*                                                                         *)
(* CloseLoser = FALSE, DialOffScreen = TRUE and NewRoundDials = FALSE are  *)
(* rules the code rejects (the last is this card's first version); gaps/   *)
(* shows that each breaks a property.                                      *)
(***************************************************************************)
EXTENDS Naturals

CONSTANTS MaxRounds, CloseLoser, DialOffScreen, NewRoundDials

VARIABLES phase, away, watched, dial, old, told, waited, round, asked, dialed, dialedAway

vars == <<phase, away, watched, dial, old, told, waited, round, asked, dialed, dialedAway>>

\* watched: a tunnel the app uses. dial: the tunnel beside it ("opening" may already hold a session).
\* asked: the round the old tunnel was asked in. dialed: the round of the last decision to dial.
TypeOK ==
    /\ phase \in {"watch", "race", "closing", "reconnect", "locking", "locked"}
    /\ away \in BOOLEAN
    /\ watched \in BOOLEAN
    /\ dial \in {"none", "opening", "up", "failed"}
    /\ old \in {"silent", "good", "bad"}
    /\ told \in 0..1
    /\ waited \in BOOLEAN
    /\ round \in 0..MaxRounds
    /\ asked \in 0..MaxRounds
    /\ dialed \in 0..MaxRounds
    /\ dialedAway \in BOOLEAN

Init ==
    /\ phase = "watch"
    /\ away = FALSE
    /\ watched = TRUE
    /\ dial = "none"
    /\ old = "good"
    /\ told = 1
    /\ waited = FALSE
    /\ round = 0
    /\ asked = 0
    /\ dialed = 0
    /\ dialedAway = FALSE

\* The app leaves the screen; iOS may let it run on.
Leave ==
    /\ ~away
    /\ phase # "locked"
    /\ away' = TRUE
    /\ UNCHANGED <<phase, watched, dial, old, told, waited, round, asked, dialed, dialedAway>>

Return ==
    /\ away
    /\ phase \notin {"locking", "locked"}
    /\ round < MaxRounds
    /\ away' = FALSE
    /\ round' = round + 1
    /\ UNCHANGED <<phase, watched, dial, old, told, waited, asked, dialed, dialedAway>>

NetworkChange ==
    /\ ~away
    /\ phase # "locked"
    /\ round < MaxRounds
    /\ round' = round + 1
    /\ UNCHANGED <<phase, away, watched, dial, old, told, waited, asked, dialed, dialedAway>>

Ask ==
    /\ phase = "watch"
    /\ ~away
    /\ asked # round
    /\ phase' = "race"
    /\ old' = "silent"
    /\ told' = 0
    /\ waited' = FALSE
    /\ asked' = round
    /\ dialed' = round
    /\ UNCHANGED <<away, watched, dial, round, dialedAway>>

Patience ==
    /\ phase = "race"
    /\ old = "silent"
    /\ ~waited
    /\ waited' = TRUE
    /\ dialed' = round
    /\ dial' = IF DialOffScreen \/ ~away THEN "opening" ELSE dial
    /\ dialedAway' = (dialedAway \/ (DialOffScreen /\ away))
    /\ UNCHANGED <<phase, away, watched, old, told, round, asked>>

NewRound ==
    /\ NewRoundDials
    /\ phase = "race"
    /\ old = "silent"
    /\ ~away
    /\ waited
    /\ dialed # round
    /\ dialed' = round
    /\ dial' = "opening"
    /\ UNCHANGED <<phase, away, watched, old, told, waited, round, asked, dialedAway>>

OldSays(answer) ==
    /\ phase = "race"
    /\ old = "silent"
    /\ old' = answer
    /\ UNCHANGED <<phase, away, watched, dial, told, waited, round, asked, dialed, dialedAway>>

DialEnds(how) ==
    /\ dial = "opening"
    /\ dial' = how
    /\ UNCHANGED <<phase, away, watched, old, told, waited, round, asked, dialed, dialedAway>>

\* The old one is released in the same step, before the new port is told. A tunnel from an older round is asked again.
NewWins ==
    /\ phase = "race"
    /\ old = "silent"
    /\ dial = "up"
    /\ watched' = TRUE
    /\ dial' = "none"
    /\ told' = IF dialed = round THEN 1 ELSE 0
    /\ asked' = dialed
    /\ phase' = "watch"
    /\ UNCHANGED <<away, old, waited, round, dialed, dialedAway>>

OldWins ==
    /\ phase = "race"
    /\ old = "good"
    /\ told' = IF asked = round THEN 1 ELSE 0
    /\ phase' = "closing"
    /\ UNCHANGED <<away, watched, dial, old, waited, round, asked, dialed, dialedAway>>

Closed ==
    /\ phase = "closing"
    /\ dial # "opening"
    /\ dial' = IF CloseLoser THEN "none" ELSE dial
    /\ phase' = "watch"
    /\ UNCHANGED <<away, watched, old, told, waited, round, asked, dialed, dialedAway>>

OldLost ==
    /\ phase = "race"
    /\ old = "bad"
    /\ watched' = FALSE
    /\ dial' = IF dial = "failed" THEN "none" ELSE dial
    /\ phase' = "reconnect"
    /\ UNCHANGED <<away, old, told, waited, round, asked, dialed, dialedAway>>

\* With the app off the screen the reconnect keeps to the older rule: it dials while the app is not locked.
Redial ==
    /\ phase = "reconnect"
    /\ dial \in {"none", "failed"}
    /\ dial' = "opening"
    /\ dialed' = round
    /\ UNCHANGED <<phase, away, watched, old, told, waited, round, asked, dialedAway>>

Restart ==
    /\ NewRoundDials
    /\ phase = "reconnect"
    /\ ~away
    /\ dialed # round
    /\ dial \in {"opening", "failed"}
    /\ dial' = "opening"
    /\ dialed' = round
    /\ UNCHANGED <<phase, away, watched, old, told, waited, round, asked, dialedAway>>

Reconnected ==
    /\ phase = "reconnect"
    /\ dial = "up"
    /\ watched' = TRUE
    /\ dial' = "none"
    /\ told' = IF dialed = round THEN 1 ELSE 0
    /\ asked' = dialed
    /\ phase' = "watch"
    /\ UNCHANGED <<away, old, waited, round, dialed, dialedAway>>

\* The lock is found out at a return, and closes everything.
Lock ==
    /\ away
    /\ phase \notin {"locking", "locked"}
    /\ phase' = "locking"
    /\ watched' = FALSE
    /\ UNCHANGED <<away, dial, old, told, waited, round, asked, dialed, dialedAway>>

LockDone ==
    /\ phase = "locking"
    /\ dial # "opening"
    /\ dial' = IF CloseLoser THEN "none" ELSE dial
    /\ phase' = "locked"
    /\ UNCHANGED <<away, watched, old, told, waited, round, asked, dialed, dialedAway>>

Unlock ==
    /\ phase = "locked"
    /\ phase' = "reconnect"
    /\ away' = FALSE
    /\ told' = 0
    /\ UNCHANGED <<watched, dial, old, waited, round, asked, dialed, dialedAway>>

Next ==
    \/ Leave \/ Return \/ NetworkChange \/ Ask \/ Patience \/ NewRound \/ NewWins \/ OldWins \/ Closed
    \/ OldLost \/ Redial \/ Restart \/ Reconnected \/ Lock \/ LockDone \/ Unlock
    \/ \E answer \in {"good", "bad"} : OldSays(answer)
    \/ \E how \in {"up", "failed"} : DialEnds(how)

\* The clock and the keeper go on; the old tunnel and a dial need never answer.
Spec == Init /\ [][Next]_vars /\ WF_vars(Patience) /\ WF_vars(NewRound)

\* While a tunnel is watched as the link, nothing else is open or opening.
OneTunnel == phase = "watch" => watched /\ dial = "none"

NothingOpenWhenLocked == phase = "locked" => ~watched /\ dial = "none"

\* No race dial starts with the app off the screen.
NoRaceDialAway == ~dialedAway

HungOnScreen == phase = "race" /\ old = "silent" /\ ~away

\* An old tunnel that says nothing with the app on the screen gets a dial over the network as it is now.
HungLeadsToDial ==
    HungOnScreen ~> \/ ~HungOnScreen
                    \/ dial # "none" /\ dialed = round

=============================================================================
